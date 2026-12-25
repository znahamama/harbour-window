using HarbourWindow.Api.Cache;
using HarbourWindow.Core.Observations;
using HarbourWindow.Core.Units;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HarbourWindow.Api.Ingestion;

/// <summary>What happened to one station in one tick.</summary>
public sealed record StationOutcome(
    int StationId,
    string StationCode,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    DateTimeOffset WindowFrom,
    int? RowsReceived,
    int? RowsNull,
    int? RowsFuture,
    string? Error,
    IReadOnlyList<Reading> Accepted);

public enum WriteResult
{
    /// <summary>Everything pending was committed.</summary>
    Written,

    /// <summary>Another worker held the advisory lock; this one's data stays pending for the next tick.</summary>
    SkippedLockHeld,

    /// <summary>The database was unreachable or the write failed; the data stays pending.</summary>
    Failed,
}

public sealed record TickReport(IReadOnlyList<StationOutcome> Stations, WriteResult Write);

/// <summary>
/// One ingestion cycle: fetch every station with no database connection open, publish the new values to
/// the cache, then write everything not yet persisted in one short transaction on Neon's direct endpoint.
///
/// Readings and runs that could not be written (Neon down, lock held by another task) stay in a pending
/// buffer and go out with the next successful write, so an outage of any length loses nothing that is still
/// inside the 31-day window. Ticks never overlap: a gate serialises warm-up and ticks.
/// </summary>
public sealed partial class IngestionEngine(
    IServiceScopeFactory scopes,
    StationCache cache,
    IOptions<IngestionOptions> ingestionOptions,
    IOptions<StationOptions> stationOptions,
    TimeProvider time,
    ILogger<IngestionEngine> logger) : IDisposable
{
    /// <summary>Key for <c>pg_try_advisory_xact_lock</c>: only one task writes per cycle.</summary>
    public const long AdvisoryLockKey = 0x4857_494E_4745_5354; // "HWINGEST"

    private const int MaxErrorLength = 1000;
    private const int MaxPendingRunsPerStation = 3000; // 31 days at 15-minute ticks

    private readonly IngestionOptions _options = ingestionOptions.Value;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<int, PendingStation> _pending = [];
    private IReadOnlyList<CatalogStation>? _catalog;
    private CatalogReference _reference = CatalogReference.FromSeed();
    private DateOnly? _lastPurge;

    /// <summary>Test hook: runs inside the write transaction right after the advisory lock is taken.</summary>
    internal Func<CancellationToken, Task>? AfterLockAcquired { get; set; }

    /// <summary>Where the cache came from at startup: <c>database</c> or <c>sources</c>.</summary>
    public string? WarmedFrom { get; private set; }

    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// Startup: warm the cache from Postgres (one read). If Neon is unreachable within
    /// <see cref="IngestionOptions.StartupDatabaseTimeout"/>, use the compiled station list and warm the cache
    /// straight from the sources with a full backfill; the database catches up on the next successful write.
    /// </summary>
    public async Task WarmAsync(CancellationToken cancellationToken)
    {
        bool fromDatabase;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            fromDatabase = await TryWarmFromDatabaseAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        if (!fromDatabase)
        {
            await RunTickAsync(cancellationToken).ConfigureAwait(false);
            WarmedFrom = "sources";
        }
    }

    /// <summary>
    /// One tick. Station failures are recorded as runs, never thrown. Throws only if the caller cancels
    /// during the fetch, or if <see cref="WarmAsync"/> has not run.
    /// </summary>
    public async Task<TickReport> RunTickAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var catalog = _catalog ?? throw new InvalidOperationException("WarmAsync must run before the first tick.");
            var now = time.GetUtcNow();

            // 1. Fetch everything. No database connection is open during this phase.
            var known = cache.Current;
            IReadOnlyList<StationOutcome> outcomes;
            await using (var scope = scopes.CreateAsyncScope())
            {
                var sources = scope.ServiceProvider.GetServices<IObservationSource>().ToDictionary(s => s.SourceCode);
                outcomes = await Task.WhenAll(catalog.Select(station => FetchStationAsync(
                    station,
                    sources,
                    known?.Stations.GetValueOrDefault(station.Code)?.LastObservationAt ?? station.LastObservationAt,
                    now,
                    cancellationToken))).ConfigureAwait(false);
            }

            LogSourcePolls(catalog, outcomes);

            // 2. Publish to the cache, so reads see new data even if the write below fails.
            Publish(catalog, outcomes, now);

            // 3. Persist everything not yet written, in one transaction.
            AddToPending(outcomes, now);
            var write = await WriteAsync(now).ConfigureAwait(false);

            logger.LogInformation(
                "Ingestion tick: {Statuses}; write {Write}",
                string.Join(", ", outcomes.Select(o => $"{o.StationCode}={o.Status}({o.Accepted.Count})")),
                write);

            // The "no successful ingestion in 60 minutes" alarm counts these (infra/modules/observability):
            // at least one source answered, and what it sent is in the database.
            var answered = outcomes.Count(o => o.Status is PollStatuses.Ok or PollStatuses.NoNewData);
            if (write == WriteResult.Written && answered > 0)
            {
                LogIngestionSucceeded(logger, answered, outcomes.Count);
            }

            return new TickReport(outcomes, write);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// One line per source per tick, whatever the write does later: the per-source failure alarms
    /// (infra/modules/observability) average <c>FailedPercent</c> over an hour.
    /// </summary>
    private void LogSourcePolls(IReadOnlyList<CatalogStation> catalog, IReadOnlyList<StationOutcome> outcomes)
    {
        var sourceOf = catalog.ToDictionary(s => s.Id, s => s.SourceCode);
        foreach (var source in outcomes.GroupBy(o => sourceOf[o.StationId]))
        {
            var stations = source.Count();
            var failed = source.Count(o => o.Status is PollStatuses.SourceError or PollStatuses.ParseError);
            LogSourcePolled(logger, source.Key, failed, stations, 100.0 * failed / stations);
        }
    }

    private async Task<bool> TryWarmFromDatabaseAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.StartupDatabaseTimeout);
        var now = time.GetUtcNow();
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HarbourWindowDbContext>();
            var ct = timeout.Token;

            var catalog = await StationCatalog.LoadAsync(db, stationOptions.Value, ct).ConfigureAwait(false);
            var reference = await CatalogReference.LoadAsync(db, ct).ConfigureAwait(false);
            var polls = await db.Stations.AsNoTracking()
                .Where(s => s.LastPollAt != null)
                .Select(s => new { s.Code, s.LastPollAt, s.LastPollStatus, s.LastPollError })
                .ToListAsync(ct).ConfigureAwait(false);
            var windowStart = now - CacheSnapshot.Window;
            var window = await db.Observations.AsNoTracking()
                .Where(o => o.ObservedAt >= windowStart)
                .Select(o => new { o.StationId, o.VariableId, o.ObservedAt, o.Value })
                .ToListAsync(ct).ConfigureAwait(false);
            // The newest value of every variable, even one that stopped before the window (uses the primary key).
            var latest = await db.Database.SqlQuery<LatestRow>($"""
                select distinct on (station_id, variable_id) station_id, variable_id, observed_at, value
                from observations
                order by station_id, variable_id, observed_at desc
                """).ToListAsync(ct).ConfigureAwait(false);

            var readings = window.Select(o => (o.StationId, Reading: new Reading(o.VariableId, o.ObservedAt, o.Value)))
                .Concat(latest.Select(o => (o.StationId, Reading: new Reading(o.VariableId, o.ObservedAt, o.Value))))
                .ToLookup(x => x.StationId, x => x.Reading);

            var snapshot = CacheSnapshot.Empty(catalog, reference, now);
            foreach (var station in catalog)
            {
                snapshot = snapshot.WithReadings(station.Code, readings[station.Id], now);
            }

            foreach (var poll in polls.Where(p => snapshot.Stations.ContainsKey(p.Code)))
            {
                snapshot = snapshot.WithPoll(poll.Code, new PollState(poll.LastPollAt!.Value, poll.LastPollStatus ?? "", poll.LastPollError), now);
            }

            cache.Replace(snapshot);
            _catalog = catalog;
            _reference = reference;
            WarmedFrom = "database";
            logger.LogInformation(
                "Cache warmed from the database: {Stations} stations, {Values} values", catalog.Count, window.Count);
            return true;
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(e, "Database unreachable at startup; warming the cache from the sources instead");
            _catalog = StationCatalog.FromSeed(stationOptions.Value);
            return false;
        }
    }

    private async Task<StationOutcome> FetchStationAsync(
        CatalogStation station,
        IReadOnlyDictionary<string, IObservationSource> sources,
        DateTimeOffset? previousLast,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var started = time.GetUtcNow();
        var since = previousLast is { } last ? last - _options.Overlap : now - _options.Backfill;
        StationOutcome Outcome(string status, int? received, int? nulls, int? future, string? error, IReadOnlyList<Reading> accepted)
            => new(station.Id, station.Code, status, started, time.GetUtcNow(), since, received, nulls, future, Truncate(error), accepted);

        try
        {
            if (!sources.TryGetValue(station.SourceCode, out var source))
            {
                return Outcome(PollStatuses.SourceError, null, null, null, $"No adapter for source '{station.SourceCode}'.", []);
            }

            var result = await source.FetchSinceAsync(station.ToDescriptor(), since, cancellationToken).ConfigureAwait(false);
            var received = result.Observations.Count + result.NullsSkipped;
            if (result.Status is PollStatuses.SourceError or PollStatuses.ParseError)
            {
                return Outcome(result.Status, received, null, null, result.Error, []);
            }

            // Convert to canonical units. A pair missing from the table fails the batch rather than storing a wrong number.
            var variables = station.Variables.ToDictionary(v => v.Id);
            var readings = new List<Reading>(result.Observations.Count);
            foreach (var observation in result.Observations)
            {
                var variable = variables[observation.VariableId];
                if (!UnitConversions.TryConvert(variable.SourceUnit, variable.Unit, observation.Value, out var value))
                {
                    return Outcome(PollStatuses.ParseError, received, null, null,
                        $"No conversion from '{variable.SourceUnit}' to '{variable.Unit}' for {variable.Code}.", []);
                }

                readings.Add(new Reading(observation.VariableId, observation.ObservedAt, value));
            }

            var batch = ObservationRules.Accept(readings, previousLast, now);
            var advanced = batch.LastObservationAt is { } newest && (previousLast is null || newest > previousLast);
            return Outcome(
                advanced ? PollStatuses.Ok : PollStatuses.NoNewData,
                received,
                result.NullsSkipped,
                batch.RejectedFuture,
                null,
                batch.Accepted);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            // A bug or an unexpected failure in one adapter must not stop the other stations, or the host.
            logger.LogError(e, "Fetching {Station} failed", station.Code);
            return Outcome(PollStatuses.SourceError, null, null, null, $"{e.GetType().Name}: {e.Message}", []);
        }
    }

    private void Publish(IReadOnlyList<CatalogStation> catalog, IReadOnlyList<StationOutcome> outcomes, DateTimeOffset now)
    {
        CacheSnapshot Apply(CacheSnapshot snapshot)
        {
            foreach (var o in outcomes)
            {
                snapshot = snapshot
                    .WithReadings(o.StationCode, o.Accepted, now)
                    .WithPoll(o.StationCode, new PollState(o.StartedAt, o.Status, o.Error), now);
            }

            return snapshot.Trimmed(now);
        }

        if (cache.Current is null)
        {
            cache.Replace(Apply(CacheSnapshot.Empty(catalog, _reference, now)));
        }
        else
        {
            cache.Update(Apply);
        }
    }

    private void AddToPending(IReadOnlyList<StationOutcome> outcomes, DateTimeOffset now)
    {
        var windowStart = now - CacheSnapshot.Window;
        foreach (var o in outcomes)
        {
            if (!_pending.TryGetValue(o.StationId, out var pending))
            {
                _pending[o.StationId] = pending = new PendingStation();
            }

            foreach (var reading in o.Accepted)
            {
                // One value per key, newest batch wins: the upsert must never see a key twice.
                pending.Readings[(reading.VariableId, reading.ObservedAt)] = reading.Value;
                if (pending.LastObservationAt is null || reading.ObservedAt > pending.LastObservationAt)
                {
                    pending.LastObservationAt = reading.ObservedAt;
                }
            }

            pending.Poll = new PollState(o.StartedAt, o.Status, o.Error);
            pending.Runs.Add(o);

            // Bound memory during a long outage: the same 31 days the cache holds.
            foreach (var key in pending.Readings.Keys.Where(k => k.ObservedAt < windowStart).ToList())
            {
                pending.Readings.Remove(key);
            }

            if (pending.Runs.Count > MaxPendingRunsPerStation)
            {
                pending.Runs.RemoveRange(0, pending.Runs.Count - MaxPendingRunsPerStation);
            }
        }
    }

    private async Task<WriteResult> WriteAsync(DateTimeOffset now)
    {
        using var timeout = new CancellationTokenSource(_options.WriteTimeout, time);
        var purge = _lastPurge != DateOnly.FromDateTime(now.UtcDateTime);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<HarbourWindowDbContext>();
            var result = await db.Database.CreateExecutionStrategy()
                .ExecuteAsync(ct => WriteOnceAsync(db, now, purge, ct), timeout.Token)
                .ConfigureAwait(false);

            if (result == WriteResult.Written)
            {
                _pending.Clear();
                if (purge)
                {
                    _lastPurge = DateOnly.FromDateTime(now.UtcDateTime);
                }
            }
            else
            {
                logger.LogInformation("Another worker holds the ingestion lock; this tick's data stays pending");
            }

            return result;
        }
        catch (Exception e)
        {
            logger.LogError(
                e, "Database write failed; {Stations} stations' data stays pending for the next tick", _pending.Count);
            return WriteResult.Failed;
        }
    }

    private async Task<WriteResult> WriteOnceAsync(HarbourWindowDbContext db, DateTimeOffset now, bool purge, CancellationToken ct)
    {
        // The execution strategy may run this again after a transient failure: start clean every time.
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        var locked = await db.Database
            .SqlQuery<bool>($"""select pg_try_advisory_xact_lock({AdvisoryLockKey}) as "Value" """)
            .SingleAsync(ct).ConfigureAwait(false);
        if (!locked)
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            return WriteResult.SkippedLockHeld;
        }

        if (AfterLockAcquired is { } hook)
        {
            await hook(ct).ConfigureAwait(false);
        }

        foreach (var (stationId, pending) in _pending)
        {
            var rows = pending.Readings.Select(kv => new ObservationRow(kv.Key.VariableId, kv.Key.ObservedAt, kv.Value)).ToList();
            var upserted = await db.UpsertObservationsAsync(stationId, rows, ct).ConfigureAwait(false);

            if (pending.Poll is { } poll)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    update stations
                    set last_observation_at = greatest(last_observation_at, {pending.LastObservationAt}::timestamptz),
                        last_poll_at = {poll.At},
                        last_poll_status = {poll.Status},
                        last_poll_error = {poll.Error}::text
                    where id = {stationId}
                    """, ct).ConfigureAwait(false);
            }

            // The upsert count belongs to the whole pending batch; it is recorded on the newest run.
            for (var i = 0; i < pending.Runs.Count; i++)
            {
                var run = pending.Runs[i];
                db.IngestionRuns.Add(new IngestionRun
                {
                    StationId = run.StationId,
                    StartedAt = run.StartedAt,
                    FinishedAt = run.FinishedAt,
                    Status = run.Status,
                    WindowFrom = run.WindowFrom,
                    RowsReceived = run.RowsReceived,
                    RowsRejected = run.RowsNull + run.RowsFuture,
                    RowsNull = run.RowsNull,
                    RowsFuture = run.RowsFuture,
                    RowsUpserted = i == pending.Runs.Count - 1 ? upserted : null,
                    Error = run.Error,
                });
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        if (purge)
        {
            var cutoff = now - _options.RunRetention;
            var deleted = await db.IngestionRuns.Where(r => r.StartedAt < cutoff).ExecuteDeleteAsync(ct).ConfigureAwait(false);
            logger.LogInformation("Deleted {Count} ingestion_runs rows older than {Cutoff:O}", deleted, cutoff);
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return WriteResult.Written;
    }

    private static string? Truncate(string? text)
        => text is null || text.Length <= MaxErrorLength ? text : string.Concat(text.AsSpan(0, MaxErrorLength), "…");

    private sealed class PendingStation
    {
        public Dictionary<(short VariableId, DateTimeOffset ObservedAt), double> Readings { get; } = [];

        public DateTimeOffset? LastObservationAt { get; set; }

        public PollState? Poll { get; set; }

        public List<StationOutcome> Runs { get; } = [];
    }

    private sealed record LatestRow(int StationId, short VariableId, DateTimeOffset ObservedAt, double Value);

    /// <summary>
    /// EventId of the "ingestion succeeded" log line. CloudWatch matches <c>$.EventId = 2001</c> in the JSON logs
    /// to count successful ticks; change it only together with infra/modules/observability.
    /// </summary>
    public const int IngestionSucceededEventId = 2001;

    [LoggerMessage(
        EventId = IngestionSucceededEventId,
        EventName = "IngestionSucceeded",
        Level = LogLevel.Information,
        Message = "Ingestion succeeded: {Answered} of {Stations} stations answered and the write committed")]
    private static partial void LogIngestionSucceeded(ILogger logger, int answered, int stations);

    /// <summary>
    /// EventId of the per-source poll result. CloudWatch matches <c>$.EventId = 2002</c> and reads
    /// <c>$.State.Source</c> and <c>$.State.FailedPercent</c>; change the id or those names only together with
    /// infra/modules/observability.
    /// </summary>
    public const int SourcePolledEventId = 2002;

    [LoggerMessage(
        EventId = SourcePolledEventId,
        EventName = "SourcePolled",
        Level = LogLevel.Information,
        Message = "Source {Source}: {Failed} of {Stations} stations failed ({FailedPercent}%)")]
    private static partial void LogSourcePolled(ILogger logger, string source, int failed, int stations, double failedPercent);
}
