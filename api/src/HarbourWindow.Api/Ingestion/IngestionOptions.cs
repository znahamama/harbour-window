using HarbourWindow.Api.Cache;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace HarbourWindow.Api.Ingestion;

/// <summary>Configuration section <c>Ingestion</c>.</summary>
public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    /// <summary>Off only in tests that host the API without wanting it to poll real sources.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Ticks fall on multiples of this since midnight UTC: :00, :15, :30, :45.</summary>
    public TimeSpan TickInterval { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Each fetch starts this long before the newest known observation, to pick up late uploads.</summary>
    public TimeSpan Overlap { get; set; } = TimeSpan.FromHours(2);

    /// <summary>How far back a station with no observations at all is fetched.</summary>
    public TimeSpan Backfill { get; set; } = TimeSpan.FromDays(30);

    /// <summary><c>ingestion_runs</c> rows older than this are deleted, once a day.</summary>
    public TimeSpan RunRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// The most one write may take, retries included. Not tied to the stopping token: a write in progress
    /// at shutdown finishes (the host waits up to 90 seconds; ECS's stopTimeout is 120).
    /// </summary>
    public TimeSpan WriteTimeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How long startup waits for Neon before warming the cache from the sources instead.</summary>
    public TimeSpan StartupDatabaseTimeout { get; set; } = TimeSpan.FromSeconds(30);
}

/// <summary>When the next tick falls.</summary>
public static class IngestionSchedule
{
    /// <summary>The first multiple of <paramref name="interval"/> (counted from midnight UTC) strictly after <paramref name="now"/>.</summary>
    public static DateTimeOffset NextTick(DateTimeOffset now, TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero || TimeSpan.FromDays(1).Ticks % interval.Ticks != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(interval), interval, "The interval must divide a day evenly.");
        }

        var utc = now.UtcTicks;
        var next = ((utc / interval.Ticks) + 1) * interval.Ticks;
        return new DateTimeOffset(next, TimeSpan.Zero);
    }
}

public static class IngestionRegistration
{
    /// <summary>The cache, the engine and the hosted worker. The worker starts with the host.</summary>
    public static IServiceCollection AddIngestion(this IServiceCollection services)
    {
        services.AddOptions<IngestionOptions>().BindConfiguration(IngestionOptions.SectionName);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<StationCache>();
        services.TryAddSingleton<IngestionEngine>();
        services.AddHostedService<IngestionWorker>();
        return services;
    }
}
