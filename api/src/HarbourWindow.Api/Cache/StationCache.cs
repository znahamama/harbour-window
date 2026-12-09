using System.Collections.Immutable;
using HarbourWindow.Core;
using HarbourWindow.Core.Observations;
using HarbourWindow.Infrastructure.Persistence;

namespace HarbourWindow.Api.Cache;

/// <summary>One value at one time, in canonical units.</summary>
public readonly record struct Point(DateTimeOffset T, double V);

/// <summary>
/// One variable at one station: its newest value ever seen, and every value inside the window, oldest first.
/// <see cref="Latest"/> survives trimming, so a sensor that stopped 40 days ago still reports its last value.
/// </summary>
public sealed record VariableSeries(CatalogVariable Variable, Point? Latest, ImmutableArray<Point> Points)
{
    /// <summary>Points with <paramref name="from"/> ≤ t &lt; <paramref name="to"/>, oldest first, by binary search.</summary>
    public ReadOnlySpan<Point> Range(DateTimeOffset from, DateTimeOffset to)
    {
        var start = LowerBound(from);
        var end = LowerBound(to);
        return start < end ? Points.AsSpan()[start..end] : [];
    }

    /// <summary>
    /// Up to <paramref name="limit"/> points with <paramref name="after"/> &lt; t &lt; <paramref name="to"/>:
    /// the keyset page that follows a cursor holding the last returned time.
    /// </summary>
    public ReadOnlySpan<Point> PageAfter(DateTimeOffset after, DateTimeOffset to, int limit)
    {
        var start = UpperBound(after);
        var end = Math.Min(LowerBound(to), start + limit);
        return start < end ? Points.AsSpan()[start..end] : [];
    }

    /// <summary>First index whose time is ≥ <paramref name="t"/>.</summary>
    private int LowerBound(DateTimeOffset t)
    {
        int lo = 0, hi = Points.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (Points[mid].T < t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    /// <summary>First index whose time is &gt; <paramref name="t"/>.</summary>
    private int UpperBound(DateTimeOffset t)
    {
        int lo = 0, hi = Points.Length;
        while (lo < hi)
        {
            var mid = (lo + hi) >>> 1;
            if (Points[mid].T <= t)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}

/// <summary>A station's last poll, as the worker recorded it.</summary>
public sealed record PollState(DateTimeOffset At, string Status, string? Error);

/// <summary>One station in a snapshot: catalog metadata, poll state and its variables, keyed by variable code.</summary>
public sealed record StationSnapshot(
    CatalogStation Station,
    DateTimeOffset? LastObservationAt,
    PollState? LastPoll,
    ImmutableDictionary<string, VariableSeries> Variables)
{
    /// <summary>Freshness is computed when read, because age depends on the clock, not on the last update.</summary>
    public FreshnessResult Freshness(DateTimeOffset now)
        => Core.Freshness.Evaluate(LastObservationAt, Station.StaleAfter, Station.OfflineAfter, now);
}

/// <summary>
/// Everything the API serves, frozen: built once, never modified, replaced as a whole. A reader that holds
/// a snapshot keeps a consistent view however many updates happen meanwhile.
/// </summary>
public sealed record CacheSnapshot(
    DateTimeOffset BuiltAt,
    ImmutableDictionary<string, StationSnapshot> Stations,
    CatalogReference Reference)
{
    /// <summary>How far back raw values are held (and served). Older ranges get 400 from the API.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(31);

    /// <summary>A snapshot with every catalog station and variable, and no values yet.</summary>
    public static CacheSnapshot Empty(IEnumerable<CatalogStation> catalog, CatalogReference reference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(reference);
        return new CacheSnapshot(
            now,
            catalog.ToImmutableDictionary(
                s => s.Code,
                s => new StationSnapshot(
                    s,
                    s.LastObservationAt,
                    null,
                    s.Variables.ToImmutableDictionary(v => v.Code, v => new VariableSeries(v, null, [])))),
            reference);
    }

    /// <summary>
    /// A new snapshot with <paramref name="readings"/> merged into one station. One value per time, as in the
    /// database upsert: a reading replaces an existing value at the same time, and arrival order does not matter.
    /// Values older than <see cref="Window"/> before <paramref name="now"/> are trimmed; <c>Latest</c> is kept.
    /// Readings for variables the station does not report are ignored. This snapshot is not changed.
    /// </summary>
    public CacheSnapshot WithReadings(string stationCode, IEnumerable<Reading> readings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(readings);
        var station = Stations[stationCode];
        var byVariableId = station.Variables.Values.ToDictionary(s => s.Variable.Id);
        var windowStart = now - Window;

        var variables = station.Variables;
        foreach (var group in readings.GroupBy(r => r.VariableId))
        {
            if (!byVariableId.TryGetValue(group.Key, out var series))
            {
                continue;
            }

            variables = variables.SetItem(series.Variable.Code, Merge(series, group, windowStart));
        }

        var newest = variables.Values.Select(v => v.Latest?.T).Max();
        var lastObservationAt = Max(station.LastObservationAt, newest);
        return this with
        {
            BuiltAt = now,
            Stations = Stations.SetItem(stationCode, station with { Variables = variables, LastObservationAt = lastObservationAt }),
        };
    }

    /// <summary>A new snapshot with one station's poll state replaced.</summary>
    public CacheSnapshot WithPoll(string stationCode, PollState poll, DateTimeOffset now)
        => this with { BuiltAt = now, Stations = Stations.SetItem(stationCode, Stations[stationCode] with { LastPoll = poll }) };

    /// <summary>Drops values that have left the window, for cycles where a station brings nothing new.</summary>
    public CacheSnapshot Trimmed(DateTimeOffset now)
    {
        var windowStart = now - Window;
        return this with
        {
            BuiltAt = now,
            Stations = Stations.ToImmutableDictionary(
                kv => kv.Key,
                kv => kv.Value with
                {
                    Variables = kv.Value.Variables.ToImmutableDictionary(
                        v => v.Key,
                        v => v.Value with { Points = TrimFront(v.Value.Points, windowStart) }),
                }),
        };
    }

    private static VariableSeries Merge(VariableSeries series, IEnumerable<Reading> incoming, DateTimeOffset windowStart)
    {
        var merged = new Dictionary<DateTimeOffset, double>(series.Points.Length);
        foreach (var point in series.Points)
        {
            if (point.T >= windowStart)
            {
                merged[point.T] = point.V;
            }
        }

        var latest = series.Latest;
        foreach (var reading in incoming)
        {
            if (latest is null || reading.ObservedAt >= latest.Value.T)
            {
                latest = new Point(reading.ObservedAt, reading.Value);
            }

            if (reading.ObservedAt >= windowStart)
            {
                merged[reading.ObservedAt] = reading.Value;
            }
        }

        var points = merged.Select(kv => new Point(kv.Key, kv.Value)).OrderBy(p => p.T).ToImmutableArray();
        return series with { Latest = latest, Points = points };
    }

    private static ImmutableArray<Point> TrimFront(ImmutableArray<Point> points, DateTimeOffset windowStart)
    {
        var drop = 0;
        while (drop < points.Length && points[drop].T < windowStart)
        {
            drop++;
        }

        return drop == 0 ? points : points[drop..];
    }

    private static DateTimeOffset? Max(DateTimeOffset? a, DateTimeOffset? b)
        => a is null ? b : b is null ? a : (a > b ? a : b);
}

/// <summary>
/// The in-memory read path: a singleton holding the current <see cref="CacheSnapshot"/>. Reads take the
/// reference once and never touch Postgres. Writes build a new snapshot and swap it in atomically; a
/// compare-and-swap loop means two writers can never lose each other's update.
/// </summary>
public sealed class StationCache
{
    private CacheSnapshot? _current;

    /// <summary>The current snapshot, or null until the cache has warmed once.</summary>
    public CacheSnapshot? Current => Volatile.Read(ref _current);

    /// <summary>True once any snapshot has been published: what <c>--healthcheck</c> means by "warm".</summary>
    public bool IsWarm => Current is not null;

    /// <summary>Publishes a snapshot built from scratch (startup warm-up).</summary>
    public void Replace(CacheSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Volatile.Write(ref _current, snapshot);
    }

    /// <summary>
    /// Applies <paramref name="change"/> to the current snapshot and publishes the result. If another writer
    /// swapped in between, the change is re-applied to the newer snapshot, so <paramref name="change"/> must be
    /// a pure function of its input. Throws if the cache has not warmed yet.
    /// </summary>
    public CacheSnapshot Update(Func<CacheSnapshot, CacheSnapshot> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        while (true)
        {
            var current = Current ?? throw new InvalidOperationException("The cache has not been warmed yet.");
            var next = change(current);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _current, next, current), current))
            {
                return next;
            }
        }
    }
}
