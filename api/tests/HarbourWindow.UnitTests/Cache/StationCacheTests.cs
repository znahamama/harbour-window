using HarbourWindow.Api.Cache;
using HarbourWindow.Core;
using HarbourWindow.Core.Observations;
using HarbourWindow.Infrastructure.Persistence;

namespace HarbourWindow.UnitTests.Cache;

public sealed class StationCacheTests
{
    private const string Holyrood = "holyrood-buoy-2";
    private const string WaveHeight = "wave_height_significant";

    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Is_not_warm_until_a_snapshot_is_published()
    {
        var cache = new StationCache();

        Assert.False(cache.IsWarm);
        Assert.Null(cache.Current);
        Assert.Throws<InvalidOperationException>(() => cache.Update(s => s));

        cache.Replace(CacheSnapshot.Empty(Catalog.All(), Now));

        Assert.True(cache.IsWarm);
        Assert.Equal(4, cache.Current!.Stations.Count);
    }

    [Fact]
    public void The_empty_snapshot_has_every_variable_with_its_metadata_and_notice()
    {
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now);

        Assert.Equal(12, snapshot.Stations[Holyrood].Variables.Count);
        Assert.Equal(DirectionConventions.To, snapshot.Stations[Holyrood].Variables["wave_direction"].Variable.DirectionConvention);
        Assert.Equal(NavCanada.Notice, snapshot.Stations["st-johns-international"].Station.Notice);
        Assert.All(snapshot.Stations.Values.SelectMany(s => s.Variables.Values), v => Assert.Empty(v.Points));
    }

    [Fact]
    public void Readings_merge_sorted_with_one_value_per_time_whatever_the_arrival_order()
    {
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, [Wave(-1, 1.0), Wave(-3, 3.0), Wave(-2, 2.0)], Now)
            // Overlaps two hours, corrects hour -2, adds hour 0, and arrives newest first.
            .WithReadings(Holyrood, [Wave(0, 0.5), Wave(-2, 2.5), Wave(-1, 1.0)], Now);

        var series = snapshot.Stations[Holyrood].Variables[WaveHeight];
        Assert.Equal(
            [new Point(Now.AddHours(-3), 3.0), new Point(Now.AddHours(-2), 2.5), new Point(Now.AddHours(-1), 1.0), new Point(Now, 0.5)],
            series.Points);
        Assert.Equal(new Point(Now, 0.5), series.Latest);
        Assert.Equal(Now, snapshot.Stations[Holyrood].LastObservationAt);
    }

    [Fact]
    public void An_older_batch_does_not_change_the_latest_value_or_last_observation_at()
    {
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, [Wave(-1, 1.0)], Now)
            .WithReadings(Holyrood, [Wave(-5, 5.0)], Now);

        var station = snapshot.Stations[Holyrood];
        Assert.Equal(new Point(Now.AddHours(-1), 1.0), station.Variables[WaveHeight].Latest);
        Assert.Equal(Now.AddHours(-1), station.LastObservationAt);
        Assert.Equal(2, station.Variables[WaveHeight].Points.Length);
    }

    [Fact]
    public void Values_older_than_31_days_leave_the_series_but_the_latest_value_stays()
    {
        var old = Now.AddDays(-31).AddMinutes(-1);
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, [new Reading(SeedData.WaveHeightSignificant, old, 9.0)], Now);

        var series = snapshot.Stations[Holyrood].Variables[WaveHeight];
        Assert.Empty(series.Points);
        Assert.Equal(new Point(old, 9.0), series.Latest);
    }

    [Fact]
    public void The_window_slides_as_time_passes()
    {
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, [Wave(-24 * 31, 1.0), Wave(-24 * 30, 2.0)], Now);
        Assert.Equal(2, snapshot.Stations[Holyrood].Variables[WaveHeight].Points.Length);

        // A day later, with nothing new from the station: the 31-day-old value is gone.
        var later = snapshot.Trimmed(Now.AddDays(1));
        Assert.Equal([new Point(Now.AddDays(-30), 2.0)], later.Stations[Holyrood].Variables[WaveHeight].Points);

        // Merging into a station trims too.
        var merged = snapshot.WithReadings(Holyrood, [Wave(1, 3.0)], Now.AddDays(1));
        Assert.Equal(2, merged.Stations[Holyrood].Variables[WaveHeight].Points.Length);
    }

    [Fact]
    public void Readings_for_variables_the_station_does_not_report_are_ignored()
    {
        // Relative humidity is an ECCC variable; Holyrood does not map it.
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, [new Reading(SeedData.RelativeHumidity, Now, 80)], Now);

        Assert.DoesNotContain(snapshot.Stations[Holyrood].Variables.Values, v => v.Points.Length > 0);
        Assert.Null(snapshot.Stations[Holyrood].LastObservationAt);
    }

    [Fact]
    public void A_snapshot_never_changes_after_it_is_published()
    {
        var cache = new StationCache();
        cache.Replace(CacheSnapshot.Empty(Catalog.All(), Now).WithReadings(Holyrood, [Wave(-1, 1.0)], Now));
        var held = cache.Current!;

        cache.Update(s => s.WithReadings(Holyrood, [Wave(0, 2.0), Wave(-1, 9.0)], Now));
        cache.Update(s => s.WithPoll(Holyrood, new PollState(Now, PollStatuses.Ok, null), Now));

        Assert.Equal([new Point(Now.AddHours(-1), 1.0)], held.Stations[Holyrood].Variables[WaveHeight].Points);
        Assert.Null(held.Stations[Holyrood].LastPoll);
        Assert.NotSame(held, cache.Current);
        Assert.Equal(2, cache.Current!.Stations[Holyrood].Variables[WaveHeight].Points.Length);
        Assert.Equal(PollStatuses.Ok, cache.Current.Stations[Holyrood].LastPoll!.Status);
    }

    [Fact]
    public async Task Concurrent_updates_are_never_lost()
    {
        var cache = new StationCache();
        cache.Replace(CacheSnapshot.Empty(Catalog.All(), Now));
        const int Writers = 8;
        const int PerWriter = 50;

        // Each writer adds its own distinct hours; a lost swap would drop some of them.
        var writers = Enumerable.Range(0, Writers).Select(w => Task.Run(() =>
        {
            for (var i = 0; i < PerWriter; i++)
            {
                var hour = -((w * PerWriter) + i);
                cache.Update(s => s.WithReadings(Holyrood, [Wave(hour, w)], Now));
            }
        }, TestContext.Current.CancellationToken));

        // Readers meanwhile only ever see complete, sorted snapshots that never shrink.
        var reader = Task.Run(() =>
        {
            var seen = 0;
            for (var i = 0; i < 2000; i++)
            {
                var points = cache.Current!.Stations[Holyrood].Variables[WaveHeight].Points;
                Assert.True(points.Length >= seen);
                Assert.True(points.Select(p => p.T).SequenceEqual(points.Select(p => p.T).Order()));
                seen = points.Length;
            }
        }, TestContext.Current.CancellationToken);

        await Task.WhenAll([.. writers, reader]);

        var final = cache.Current!.Stations[Holyrood].Variables[WaveHeight].Points;
        Assert.Equal(Writers * PerWriter, final.Length);
        Assert.Equal(final.Length, final.Select(p => p.T).Distinct().Count());
    }

    [Fact]
    public void Range_returns_from_inclusive_to_exclusive_oldest_first()
    {
        var series = SeriesWithHours(-10, -9, -8, -7, -6);

        var range = series.Range(Now.AddHours(-9), Now.AddHours(-7)).ToArray();

        Assert.Equal([Now.AddHours(-9), Now.AddHours(-8)], range.Select(p => p.T));
        Assert.Empty(series.Range(Now.AddHours(-3), Now).ToArray());
        Assert.Empty(series.Range(Now.AddHours(-7), Now.AddHours(-9)).ToArray());
    }

    [Fact]
    public void Pages_start_strictly_after_the_cursor_and_return_every_point_once()
    {
        var series = SeriesWithHours(-10, -9, -8, -7, -6, -5, -4);
        var from = Now.AddHours(-10);
        var to = Now;

        var collected = new List<Point>();
        var page = series.Range(from, to)[..3].ToArray();
        collected.AddRange(page);
        while (page.Length > 0)
        {
            page = series.PageAfter(page[^1].T, to, 3).ToArray();
            collected.AddRange(page);
        }

        Assert.Equal(series.Points, collected);
    }

    [Fact]
    public void Freshness_is_evaluated_when_read()
    {
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now).WithReadings(Holyrood, [Wave(-1, 1.0)], Now);
        var station = snapshot.Stations[Holyrood];

        Assert.Equal(FreshnessStatus.Live, station.Freshness(Now).Status);
        // The same snapshot, read later: Holyrood's stale_after is 2 hours.
        Assert.Equal(FreshnessStatus.Stale, station.Freshness(Now.AddHours(1).AddSeconds(1)).Status);
        Assert.Equal(FreshnessStatus.Unknown, snapshot.Stations["st-johns-buoy"].Freshness(Now).Status);
    }

    [Fact]
    public void A_full_month_at_every_station_stays_small_and_fast()
    {
        // 31 days at each station's own cadence, every variable: the plan's ~36,000 values.
        var snapshot = CacheSnapshot.Empty(Catalog.All(), Now);
        foreach (var station in Catalog.All())
        {
            var steps = (int)(CacheSnapshot.Window / station.ExpectedInterval);
            var readings = Enumerable.Range(0, steps).SelectMany(i => station.Variables.Select(v =>
                new Reading(v.Id, Now - (station.ExpectedInterval * i), i)));
            snapshot = snapshot.WithReadings(station.Code, readings, Now);
        }

        var total = snapshot.Stations.Values.Sum(s => s.Variables.Values.Sum(v => v.Points.Length));
        Assert.InRange(total, 35_000, 37_000);
    }

    private static Reading Wave(int hours, double value)
        => new(SeedData.WaveHeightSignificant, Now.AddHours(hours), value);

    private static VariableSeries SeriesWithHours(params int[] hours)
        => CacheSnapshot.Empty(Catalog.All(), Now)
            .WithReadings(Holyrood, hours.Select(h => Wave(h, h)), Now)
            .Stations[Holyrood].Variables[WaveHeight];
}

/// <summary>The seeded stations as <see cref="StationCatalog"/> would load them, without a database.</summary>
internal static class Catalog
{
    public static IReadOnlyList<CatalogStation> All()
    {
        var sources = SeedData.Sources.ToDictionary(s => s.Id);
        var variables = SeedData.Variables.ToDictionary(v => v.Id);
        return SeedData.Stations.Select(s =>
        {
            var source = sources[s.SourceId];
            return new CatalogStation(
                s.Id, s.Code, s.ExternalId, s.Name, s.Kind, s.Latitude, s.Longitude, s.TimeZone,
                s.ExpectedInterval, s.StaleAfter, s.OfflineAfter,
                source.Code, source.LicenceName, source.LicenceUrl, s.Attribution ?? source.Attribution,
                StationCatalog.NoticeFor(s.Code), null,
                SeedData.StationVariables.Where(m => m.StationId == s.Id).OrderBy(m => m.VariableId).Select(m =>
                {
                    var v = variables[m.VariableId];
                    return new CatalogVariable(v.Id, v.Code, v.Name, v.Unit, m.SourceField, m.SourceUnit, m.DirectionConvention);
                }).ToList());
        }).ToList();
    }
}
