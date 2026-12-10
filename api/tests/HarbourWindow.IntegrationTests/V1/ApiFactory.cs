using System.Data.Common;
using HarbourWindow.Api.Cache;
using HarbourWindow.Core.Observations;
using HarbourWindow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace HarbourWindow.IntegrationTests.V1;

/// <summary>A clock tests can set.</summary>
internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Counts every database connection EF Core opens.</summary>
internal sealed class ConnectionCounter : DbConnectionInterceptor
{
    private int _opened;

    public int Opened => Volatile.Read(ref _opened);

    public void Reset() => Interlocked.Exchange(ref _opened, 0);

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Interlocked.Increment(ref _opened);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _opened);
        return ValueTask.FromResult(result);
    }
}

/// <summary>
/// The real app (Production environment, origin-verify on), with the worker off, a fixed clock, and the
/// cache seeded by <see cref="Seed"/>. Requests through <see cref="CreateVerifiedClient"/> carry the header.
/// </summary>
internal sealed class ApiFactory(string? connectionString = null, string? buildVersion = null) : WebApplicationFactory<Program>
{
    public const string Secret = "test-origin-secret";

    /// <summary>12:30 UTC on Dec 9, 2026.</summary>
    public static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 30, 0, TimeSpan.Zero);

    public TestClock Clock { get; } = new(Now);

    public ConnectionCounter Connections { get; } = new();

    public StationCache Cache => Services.GetRequiredService<StationCache>();

    /// <summary>Hour h (negative = past) at :26:40, Holyrood's reporting minute.</summary>
    public static DateTimeOffset At(int hours) => new DateTimeOffset(2026, 12, 9, 12, 26, 40, TimeSpan.Zero).AddHours(hours);

    /// <summary>
    /// Holyrood: wave height and wave direction hourly for 10 days, newest 11:26:40; its wind stopped 3 days ago.
    /// CYYT: air temperature hourly, newest 12:00. St. John's buoy and CAJW: nothing yet.
    /// </summary>
    public CacheSnapshot Seed()
    {
        var snapshot = CacheSnapshot.Empty(StationCatalog.FromSeed(new StationOptions()), CatalogReference.FromSeed(), Now)
            .WithReadings("holyrood-buoy-2",
                Enumerable.Range(1, 240).SelectMany(h => new[]
                {
                    new Reading(SeedData.WaveHeightSignificant, At(-h), 1 + (h / 100.0)),
                    new Reading(SeedData.WaveDirection, At(-h), 180),
                }).Append(new Reading(SeedData.WindSpeedAvg, At(-72), 9.4)),
                Now)
            .WithPoll("holyrood-buoy-2", new PollState(Now.AddMinutes(-15), PollStatuses.Ok, null), Now)
            .WithReadings("st-johns-international",
                Enumerable.Range(0, 48).Select(h => new Reading(SeedData.AirTemperature, Now.AddMinutes(-30).AddHours(-h), -2)),
                Now);
        Cache.Replace(snapshot);
        return snapshot;
    }

    public HttpClient CreateVerifiedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Origin-Verify", Secret);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("OriginVerify:Secret", Secret);
        builder.UseSetting("Ingestion:Enabled", "false");
        if (buildVersion is not null)
        {
            builder.UseSetting(HarbourWindow.Api.BuildVersion.ConfigurationKey, buildVersion);
        }

        if (connectionString is not null)
        {
            builder.UseSetting($"ConnectionStrings:{HarbourWindowDatabase.ConnectionStringName}", connectionString);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.ConfigureDbContext<HarbourWindowDbContext>(options => options.AddInterceptors(Connections));
        });
    }
}
