using HarbourWindow.Api.Ingestion;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;
using static HarbourWindow.IntegrationTests.Ingestion.IngestionHarness;

namespace HarbourWindow.IntegrationTests.Ingestion;

public sealed class IngestionEngineTests(PostgresFixture postgres)
{
    private const string Holyrood = "holyrood-buoy-2";
    private const int Stations = 4;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_tick_fetches_every_station_publishes_to_the_cache_and_persists()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var harness = Create(cs, Hours(2, 1, 0));

        await harness.Engine.WarmAsync(Ct);
        Assert.Equal("database", harness.Engine.WarmedFrom);
        var report = await harness.Engine.RunTickAsync(Ct);

        Assert.Equal(WriteResult.Written, report.Write);
        Assert.All(report.Stations, s => Assert.Equal(PollStatuses.Ok, s.Status));
        // Every station had no observations yet, so every one backfilled 30 days.
        Assert.All(harness.Erddap.Calls.Concat(harness.Eccc.Calls), c => Assert.True(c.Since < ThisHour.AddDays(-29)));
        Assert.Equal(ThisHour, harness.Cache.Current!.Stations[Holyrood].LastObservationAt);

        await using var db = PostgresFixture.CreateContext(cs);
        var stations = await db.Stations.OrderBy(s => s.Id).ToListAsync(Ct);
        Assert.All(stations, s => Assert.Equal(ThisHour, s.LastObservationAt));
        Assert.All(stations, s => Assert.Equal(PollStatuses.Ok, s.LastPollStatus));
        Assert.Equal(Stations, await db.IngestionRuns.CountAsync(Ct));
        Assert.Equal(3 * await db.StationVariables.CountAsync(Ct), await db.Observations.CountAsync(Ct));
    }

    [Fact]
    public async Task Runs_record_null_and_future_rejections_separately()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var harness = Create(cs, Hours(1));
        // Holyrood: one valid value, one an hour in the future, and five nulls the adapter skipped.
        harness.Erddap.Handler = (station, _) => station.Code != Holyrood ? null : SourceFetchResult.Ok(
            [
                new SourceObservation(SeedData.WaveHeightSignificant, ThisHour, 1.0),
                new SourceObservation(SeedData.WaveHeightSignificant, DateTimeOffset.UtcNow.AddHours(1), 2.0),
            ],
            nullsSkipped: 5);

        await harness.Engine.WarmAsync(Ct);
        await harness.Engine.RunTickAsync(Ct);

        await using var db = PostgresFixture.CreateContext(cs);
        var run = await db.IngestionRuns.SingleAsync(r => r.StationId == SeedData.HolyroodBuoy2, Ct);
        Assert.Equal(7, run.RowsReceived);
        Assert.Equal(5, run.RowsNull);
        Assert.Equal(1, run.RowsFuture);
        Assert.Equal(6, run.RowsRejected);
        Assert.Equal(1, run.RowsUpserted);
        // A station with nothing rejected records zeros, not nulls.
        var other = await db.IngestionRuns.SingleAsync(r => r.StationId == SeedData.StJohnsBuoy, Ct);
        Assert.Equal((0, 0, 0), (other.RowsNull, other.RowsFuture, other.RowsRejected));
    }

    [Fact]
    public async Task Runs_older_than_30_days_are_deleted_once_a_day()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            foreach (var days in new[] { 31, 29 })
            {
                db.IngestionRuns.Add(new IngestionRun { StationId = 1, StartedAt = DateTimeOffset.UtcNow.AddDays(-days), Status = PollStatuses.Ok });
            }

            await db.SaveChangesAsync(Ct);
        }

        await using var harness = Create(cs, Hours(1));
        await harness.Engine.WarmAsync(Ct);
        // Warming from the sources instead would add a tick, and its runs, to the counts below.
        Assert.Equal("database", harness.Engine.WarmedFrom);
        await harness.Engine.RunTickAsync(Ct);

        await using var check = PostgresFixture.CreateContext(cs);
        var oldest = await check.IngestionRuns.MinAsync(r => r.StartedAt, Ct);
        Assert.InRange(oldest, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow.AddDays(-28));
        Assert.Equal(1 + Stations, await check.IngestionRuns.CountAsync(Ct));

        // Once a day: a second old row added now survives the next tick of the same day.
        check.IngestionRuns.Add(new IngestionRun { StationId = 1, StartedAt = DateTimeOffset.UtcNow.AddDays(-31), Status = PollStatuses.Ok });
        await check.SaveChangesAsync(Ct);
        await harness.Engine.RunTickAsync(Ct);
        // The 29-day-old row, the new 31-day-old one, and two ticks of runs.
        Assert.Equal(2 + (2 * Stations), await check.IngestionRuns.CountAsync(Ct));
    }

    [Fact]
    public async Task A_restarted_engine_warms_from_the_database_and_fetches_from_the_overlap_window()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using (var first = Create(cs, Hours(40 * 24, 1, 0)))
        {
            await first.Engine.WarmAsync(Ct);
            await first.Engine.RunTickAsync(Ct);
        }

        await using var second = Create(cs, Hours(0));
        await second.Engine.WarmAsync(Ct);

        var holyrood = second.Cache.Current!.Stations[Holyrood];
        Assert.Equal("database", second.Engine.WarmedFrom);
        Assert.Equal(ThisHour, holyrood.LastObservationAt);
        Assert.Equal(PollStatuses.Ok, holyrood.LastPoll!.Status);
        // The 40-day-old value was never fetched (the first backfill reaches back 30 days): hours 1 and 0 remain.
        Assert.Equal(2, holyrood.Variables["wave_height_significant"].Points.Length);

        await second.Engine.RunTickAsync(Ct);
        Assert.All(second.Erddap.Calls, c => Assert.Equal(ThisHour.AddHours(-2), c.Since));
    }

    [Fact]
    public async Task Postgres_stopped_mid_run_the_cache_still_updates_and_the_next_tick_after_restart_persists()
    {
        // A dedicated container on a fixed port, so the connection string survives the restart.
        var port = FreePort();
        await using var container = new PostgreSqlBuilder(PostgresFixture.Image).WithPortBinding(port, 5432).Build();
        await container.StartAsync(Ct);
        var cs = container.GetConnectionString();
        await using (var db = PostgresFixture.CreateContext(cs))
        {
            await db.Database.MigrateAsync(Ct);
        }

        await using var harness = Create(cs, Hours(2, 1));
        await harness.Engine.WarmAsync(Ct);
        Assert.Equal(WriteResult.Written, (await harness.Engine.RunTickAsync(Ct)).Write);

        await container.StopAsync(Ct);
        harness.Erddap.Times = harness.Eccc.Times = Hours(2, 1, 0);
        TickReport outage;
        using (harness.ExpectDeadDatabase())
        {
            outage = await harness.Engine.RunTickAsync(Ct);
        }

        Assert.Equal(WriteResult.Failed, outage.Write);
        Assert.Equal(ThisHour, harness.Cache.Current!.Stations[Holyrood].LastObservationAt);
        Assert.Equal(FakeSource.Value(ThisHour), harness.Cache.Current.Stations[Holyrood].Variables["wave_height_significant"].Latest!.Value.V);

        await container.StartAsync(Ct);
        // The sources have nothing new now: what reaches the database must come from the engine's pending buffer.
        harness.Erddap.Handler = harness.Eccc.Handler = (_, _) => SourceFetchResult.NoNewData();
        var recovered = await harness.Engine.RunTickAsync(Ct);

        Assert.Equal(WriteResult.Written, recovered.Write);
        await using var check = PostgresFixture.CreateContext(cs);
        Assert.Equal(Stations, await check.Stations.CountAsync(s => s.LastObservationAt == ThisHour, Ct));
        Assert.Equal(Stations, await check.Stations.CountAsync(s => s.LastPollStatus == PollStatuses.NoNewData, Ct));
        Assert.Equal(await check.StationVariables.CountAsync(Ct), await check.Observations.CountAsync(o => o.ObservedAt == ThisHour, Ct));
        // Three ticks of runs, the outage's included.
        Assert.Equal(3 * Stations, await check.IngestionRuns.CountAsync(Ct));
    }

    [Fact]
    public async Task Cold_start_with_no_database_warms_the_cache_from_the_sources()
    {
        var cs = $"Host=127.0.0.1;Port={FreePort()};Database=none;Username=none;Password=none;Timeout=2";
        await using var harness = Create(cs, Hours(24 * 29, 1, 0));
        using var dead = harness.ExpectDeadDatabase();

        await harness.Engine.WarmAsync(Ct);

        Assert.Equal("sources", harness.Engine.WarmedFrom);
        Assert.True(harness.Cache.IsWarm);
        var snapshot = harness.Cache.Current!;
        Assert.Equal(Stations, snapshot.Stations.Count);
        Assert.All(snapshot.Stations.Values, s => Assert.Equal(ThisHour, s.LastObservationAt));
        Assert.Equal(3, snapshot.Stations[Holyrood].Variables["wave_height_significant"].Points.Length);
        Assert.Equal(NavCanada.Notice, snapshot.Stations["st-johns-international"].Station.Notice);
        // With nothing known, every station backfilled the full 30 days.
        Assert.Equal(Stations, harness.Erddap.Calls.Count + harness.Eccc.Calls.Count);
        Assert.All(harness.Erddap.Calls.Concat(harness.Eccc.Calls), c => Assert.True(c.Since < ThisHour.AddDays(-29)));

        // Later ticks keep working without the database, fetching from the overlap window.
        var tick = await harness.Engine.RunTickAsync(Ct);
        Assert.Equal(WriteResult.Failed, tick.Write);
        Assert.Contains((Holyrood, ThisHour.AddHours(-2)), harness.Erddap.Calls);
    }

    [Fact]
    public async Task Terminating_every_connection_does_not_stop_the_next_tick()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var harness = Create(cs, Hours(1));
        await harness.Engine.WarmAsync(Ct);
        Assert.Equal(WriteResult.Written, (await harness.Engine.RunTickAsync(Ct)).Write);

        // Kill every backend of this database: the engine's pooled connections are now dead.
        await using (var admin = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(cs) { Pooling = false }.ConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var kill = new NpgsqlCommand(
                "select count(pg_terminate_backend(pid)) from pg_stat_activity where datname = current_database() and pid <> pg_backend_pid()",
                admin);
            Assert.True((long)(await kill.ExecuteScalarAsync(Ct))! >= 1);
        }

        harness.Erddap.Times = harness.Eccc.Times = Hours(1, 0);
        var tick = await harness.Engine.RunTickAsync(Ct);

        Assert.Equal(WriteResult.Written, tick.Write);
        await using var db = PostgresFixture.CreateContext(cs);
        Assert.Equal(Stations, await db.Stations.CountAsync(s => s.LastObservationAt == ThisHour, Ct));
    }

    [Fact]
    public async Task A_throwing_adapter_fails_only_its_station_and_the_host_stays_up()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        var erddap = new FakeSource("smartatlantic-erddap")
        {
            Times = Hours(1),
            Handler = (station, _) => station.Code == Holyrood ? throw new InvalidOperationException("adapter bug") : null,
        };
        var eccc = new FakeSource("eccc-swob") { Times = Hours(1) };
        using var host = CreateHost(cs, TimeSpan.FromSeconds(1), erddap, eccc);

        await host.StartAsync(Ct);
        try
        {
            // Wait for at least three ticks: each throws for Holyrood.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            while (erddap.Calls.Count(c => c.Station == Holyrood) < 3)
            {
                await Task.Delay(100, deadline.Token);
            }

            var worker = host.Services.GetServices<IHostedService>().OfType<BackgroundService>().Single();
            Assert.False(worker.ExecuteTask!.IsCompleted);
            Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
        }
        finally
        {
            await host.StopAsync(Ct);
        }

        await using var db = PostgresFixture.CreateContext(cs);
        var runs = await db.IngestionRuns.Join(db.Stations, r => r.StationId, s => s.Id, (r, s) => new { s.Code, r.Status, r.Error })
            .ToListAsync(Ct);
        Assert.NotEmpty(runs);
        Assert.All(runs.Where(r => r.Code == Holyrood), r =>
        {
            Assert.Equal(PollStatuses.SourceError, r.Status);
            Assert.Contains("adapter bug", r.Error, StringComparison.Ordinal);
        });
        // The others ingested: their first run is ok, later ones have nothing new.
        Assert.All(
            runs.Where(r => r.Code != Holyrood).GroupBy(r => r.Code),
            g => Assert.Contains(g, r => r.Status == PollStatuses.Ok));
        Assert.Equal(Stations - 1, await db.Stations.CountAsync(s => s.LastObservationAt != null, Ct));
    }

    [Fact]
    public async Task Ingestion_succeeded_is_logged_only_when_a_source_answered_and_the_write_committed()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var harness = Create(cs, Hours(1, 0));
        await harness.Engine.WarmAsync(Ct);
        const int succeeded = IngestionEngine.IngestionSucceededEventId;

        // Every source answers and the write commits.
        await harness.Engine.RunTickAsync(Ct);
        Assert.Equal(1, harness.Logs.Count(succeeded));

        // Nothing new, but the sources answered and the polls were written: still a success.
        harness.Erddap.Handler = harness.Eccc.Handler = (_, _) => SourceFetchResult.NoNewData();
        await harness.Engine.RunTickAsync(Ct);
        Assert.Equal(2, harness.Logs.Count(succeeded));

        // Every source fails: the write commits the failed polls, but nothing was ingested.
        harness.Erddap.Handler = harness.Eccc.Handler = (_, _) => SourceFetchResult.SourceError("down");
        Assert.Equal(WriteResult.Written, (await harness.Engine.RunTickAsync(Ct)).Write);
        Assert.Equal(2, harness.Logs.Count(succeeded));

        // The sources answer, but the database is gone: nothing is persisted.
        harness.Erddap.Handler = harness.Eccc.Handler = null;
        await using (var admin = new NpgsqlConnection(cs))
        {
            await admin.OpenAsync(Ct);
            await using var rename = new NpgsqlCommand("ALTER TABLE observations RENAME TO observations_gone", admin);
            await rename.ExecuteNonQueryAsync(Ct);
        }

        Assert.Equal(WriteResult.Failed, (await harness.Engine.RunTickAsync(Ct)).Write);
        Assert.Equal(2, harness.Logs.Count(succeeded));
    }

    [Fact]
    public async Task Each_source_logs_its_own_failure_percent_every_tick()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var harness = Create(cs, Hours(1, 0));
        await harness.Engine.WarmAsync(Ct);

        async Task<Dictionary<string, double>> TickAsync()
        {
            var before = harness.Logs.Count(IngestionEngine.SourcePolledEventId);
            await harness.Engine.RunTickAsync(Ct);
            // The metric filter reads these exact names: $.State.Source and $.State.FailedPercent.
            return harness.Logs.States(IngestionEngine.SourcePolledEventId).Skip(before)
                .ToDictionary(s => (string)s["Source"]!, s => (double)s["FailedPercent"]!);
        }

        Assert.Equal(new() { ["smartatlantic-erddap"] = 0, ["eccc-swob"] = 0 }, await TickAsync());

        // One ECCC station fails, and no_new_data at the buoys is not a failure.
        harness.Erddap.Handler = (_, _) => SourceFetchResult.NoNewData();
        harness.Eccc.Handler = (station, _) => station.ExternalId == "CYYT"
            ? SourceFetchResult.SourceError("down")
            : SourceFetchResult.NoNewData();
        Assert.Equal(new() { ["smartatlantic-erddap"] = 0, ["eccc-swob"] = 50 }, await TickAsync());

        // Both kinds of error count, and one source's failure never shows on the other.
        harness.Eccc.Handler = (station, _) => station.ExternalId == "CYYT"
            ? SourceFetchResult.SourceError("down")
            : SourceFetchResult.ParseError("format changed");
        Assert.Equal(new() { ["smartatlantic-erddap"] = 0, ["eccc-swob"] = 100 }, await TickAsync());
    }

    [Fact]
    public async Task A_tick_that_fails_as_a_whole_does_not_stop_the_worker()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        // Resolving the adapters throws for the first two ticks, so those ticks fail before any station runs.
        var attempts = 0;
        var erddap = new FakeSource("smartatlantic-erddap") { Times = Hours(1) };
        var eccc = new FakeSource("eccc-swob") { Times = Hours(1) };
        using var host = CreateHost(cs, TimeSpan.FromSeconds(1), services =>
        {
            services.AddSingleton<IObservationSource>(_ =>
                Interlocked.Increment(ref attempts) <= 2 ? throw new InvalidOperationException("broken registration") : erddap);
            services.AddSingleton<IObservationSource>(eccc);
        });

        await host.StartAsync(Ct);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            while (erddap.Calls.IsEmpty)
            {
                await Task.Delay(100, deadline.Token);
            }

            Assert.True(Volatile.Read(ref attempts) >= 3);
            Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
        }
        finally
        {
            await host.StopAsync(Ct);
        }

        await using var db = PostgresFixture.CreateContext(cs);
        Assert.Equal(Stations, await db.Stations.CountAsync(s => s.LastObservationAt == ThisHour.AddHours(-1), Ct));
    }

    [Fact]
    public async Task Two_workers_in_the_same_tick_exactly_one_writes()
    {
        var cs = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var a = Create(cs, Hours(1, 0));
        await using var b = Create(cs, Hours(1, 0));
        await a.Engine.WarmAsync(Ct);
        await b.Engine.WarmAsync(Ct);

        // Whoever takes the lock holds it until the other has tried and given up, so the ticks truly overlap.
        var loserDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<CancellationToken, Task> hold = ct => loserDone.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);
        a.Engine.AfterLockAcquired = hold;
        b.Engine.AfterLockAcquired = hold;

        var ticks = new[] { a.Engine.RunTickAsync(Ct), b.Engine.RunTickAsync(Ct) };
        var first = await Task.WhenAny(ticks);
        loserDone.SetResult();
        var reports = await Task.WhenAll(ticks);

        Assert.Equal(WriteResult.SkippedLockHeld, (await first).Write);
        Assert.Single(reports, r => r.Write == WriteResult.Written);
        await using var db = PostgresFixture.CreateContext(cs);
        Assert.Equal(Stations, await db.IngestionRuns.CountAsync(Ct));

        // The skipped worker's data was kept, and goes out with its next write.
        var loser = ReferenceEquals(first, ticks[0]) ? a : b;
        loser.Engine.AfterLockAcquired = null;
        Assert.Equal(WriteResult.Written, (await loser.Engine.RunTickAsync(Ct)).Write);
        Assert.Equal(3 * Stations, await db.IngestionRuns.CountAsync(Ct));
    }
}
