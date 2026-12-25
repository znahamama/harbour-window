using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using HarbourWindow.Api.Cache;
using HarbourWindow.Api.Ingestion;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HarbourWindow.IntegrationTests.Ingestion;

/// <summary>
/// A source that answers every station with one value per mapped field at each of <see cref="Times"/>
/// (in the source's own unit), unless <see cref="Handler"/> says otherwise. Records every call.
/// </summary>
internal sealed class FakeSource(string sourceCode) : IObservationSource
{
    public string SourceCode => sourceCode;

    public IReadOnlyList<DateTimeOffset> Times { get; set; } = [];

    public Func<StationDescriptor, DateTimeOffset, SourceFetchResult?>? Handler { get; set; }

    public ConcurrentQueue<(string Station, DateTimeOffset Since)> Calls { get; } = new();

    public Task<SourceFetchResult> FetchSinceAsync(StationDescriptor station, DateTimeOffset since, CancellationToken cancellationToken)
    {
        Calls.Enqueue((station.Code, since));
        if (Handler?.Invoke(station, since) is { } handled)
        {
            return Task.FromResult(handled);
        }

        var observations = Times
            .Where(t => t >= since)
            .SelectMany(t => station.Fields.Select(f => new SourceObservation(f.VariableId, t, Value(t))))
            .ToList();
        return Task.FromResult(observations.Count == 0 ? SourceFetchResult.NoNewData() : SourceFetchResult.Ok(observations, 0));
    }

    /// <summary>A value that differs per hour and is valid for every variable (directions, humidity).</summary>
    public static double Value(DateTimeOffset t) => t.Hour + 1;
}

/// <summary>Records the events the ingestion engine logs, so tests can assert on the alarms' log lines.</summary>
internal sealed class CapturedEvents : ILoggerProvider
{
    public ConcurrentQueue<(EventId Id, IReadOnlyDictionary<string, object?> State)> Events { get; } = new();

    public ILogger CreateLogger(string categoryName)
        => categoryName == typeof(IngestionEngine).FullName ? new Recorder(Events) : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    public void Dispose()
    {
    }

    public int Count(int eventId) => Events.Count(e => e.Id.Id == eventId);

    /// <summary>The structured values of every line with this event id, oldest first.</summary>
    public List<IReadOnlyDictionary<string, object?>> States(int eventId)
        => Events.Where(e => e.Id.Id == eventId).Select(e => e.State).ToList();

    private sealed class Recorder(ConcurrentQueue<(EventId, IReadOnlyDictionary<string, object?>)> events) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => events.Enqueue((
                eventId,
                (state as IEnumerable<KeyValuePair<string, object?>> ?? []).ToDictionary(kv => kv.Key, kv => kv.Value)));
    }
}

/// <summary>Builds the ingestion services exactly as <c>Program.cs</c> does, with fake sources.</summary>
internal sealed class IngestionHarness : IAsyncDisposable
{
    private IngestionHarness(ServiceProvider provider, FakeSource erddap, FakeSource eccc, CapturedEvents logs)
    {
        Provider = provider;
        Erddap = erddap;
        Eccc = eccc;
        Logs = logs;
    }

    public CapturedEvents Logs { get; }

    public ServiceProvider Provider { get; }

    public FakeSource Erddap { get; }

    public FakeSource Eccc { get; }

    public IngestionEngine Engine => Provider.GetRequiredService<IngestionEngine>();

    public StationCache Cache => Provider.GetRequiredService<StationCache>();

    /// <summary>
    /// One instant for the whole test run. Reading the real clock more than once would let a test build its
    /// data in one hour (or day) and check it in the next.
    /// </summary>
    public static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    /// <summary>The top of the hour of <see cref="Now"/>: the newest time the fakes report by default.</summary>
    public static DateTimeOffset ThisHour { get; } = new(Now.Year, Now.Month, Now.Day, Now.Hour, 0, 0, TimeSpan.Zero);

    /// <summary>An engine whose clock stands still at <see cref="Now"/>. Its timeouts still run in real time.</summary>
    public static IngestionHarness Create(string connectionString, params IReadOnlyList<DateTimeOffset> times)
    {
        var erddap = new FakeSource("smartatlantic-erddap") { Times = times };
        var eccc = new FakeSource("eccc-swob") { Times = times };
        var logs = new CapturedEvents();
        var services = new ServiceCollection();
        Configure(services, Settings(connectionString), s =>
        {
            s.AddSingleton<IObservationSource>(erddap);
            s.AddSingleton<IObservationSource>(eccc);
            s.AddSingleton<TimeProvider>(new FrozenTime());
        });
        services.AddLogging(logging => logging.AddProvider(logs).AddFilter<CapturedEvents>(typeof(IngestionEngine).FullName, LogLevel.Information));
        return new IngestionHarness(services.BuildServiceProvider(), erddap, eccc, logs);
    }

    /// <summary>A full generic host, hosted worker included, as the container runs it.</summary>
    public static IHost CreateHost(string connectionString, TimeSpan tickInterval, FakeSource erddap, FakeSource eccc)
        => CreateHost(connectionString, tickInterval, services =>
        {
            services.AddSingleton<IObservationSource>(erddap);
            services.AddSingleton<IObservationSource>(eccc);
        });

    /// <summary>A full generic host whose sources are registered by <paramref name="addSources"/>.</summary>
    public static IHost CreateHost(string connectionString, TimeSpan tickInterval, Action<IServiceCollection> addSources)
    {
        var builder = Host.CreateApplicationBuilder();
        var settings = Settings(connectionString);
        settings["Ingestion:TickInterval"] = tickInterval.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        Configure(builder.Services, settings, addSources);
        builder.Configuration.AddInMemoryCollection(settings);
        return builder.Build();
    }

    public static IReadOnlyList<DateTimeOffset> Hours(params int[] hoursAgo)
        => [.. hoursAgo.Select(h => ThisHour.AddHours(-h))];

    /// <summary>A loopback port nothing listens on.</summary>
    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    /// <summary>
    /// Makes the engine give up on the database after 2 seconds instead of a minute, until the result is
    /// disposed. Only for the steps of a test where the database is really down.
    /// </summary>
    public IDisposable ExpectDeadDatabase()
    {
        var options = Provider.GetRequiredService<IOptions<IngestionOptions>>().Value;
        var usual = (options.StartupDatabaseTimeout, options.WriteTimeout);
        options.StartupDatabaseTimeout = options.WriteTimeout = TimeSpan.FromSeconds(2);
        return new Restore(() => (options.StartupDatabaseTimeout, options.WriteTimeout) = usual);
    }

    public ValueTask DisposeAsync() => Provider.DisposeAsync();

    private static Dictionary<string, string?> Settings(string connectionString) => new()
    {
        [$"ConnectionStrings:{HarbourWindowDatabase.ConnectionStringName}"] = connectionString,
        // Generous: a live database on a busy machine must never look like a dead one, or the engine warms from the
        // sources and writes an extra tick. Tests of a dead database shorten these with ExpectDeadDatabase.
        ["Ingestion:StartupDatabaseTimeout"] = "00:01:00",
        ["Ingestion:WriteTimeout"] = "00:01:00",
    };

    private static void Configure(IServiceCollection services, Dictionary<string, string?> settings, Action<IServiceCollection> addSources)
    {
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Warning));
        services.AddHarbourWindowDatabase();
        addSources(services);
        services.AddIngestion();
    }

    private sealed class Restore(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }

    private sealed class FrozenTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
