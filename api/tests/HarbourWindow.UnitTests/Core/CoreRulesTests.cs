using HarbourWindow.Core;
using HarbourWindow.Core.Observations;
using HarbourWindow.Core.Units;
using HarbourWindow.Infrastructure.Persistence;

namespace HarbourWindow.UnitTests.Core;

public sealed class UnitConversionsTests
{
    [Theory]
    [InlineData("km/h", "m/s", 36.0, 10.0)]
    [InlineData("mm s-1", "m/s", 469.0, 0.469)]
    [InlineData("m s-1", "m/s", 5.8, 5.8)]
    [InlineData("mbar", "hPa", 1014.3, 1014.3)]
    [InlineData("°C", "degC", -1.5, -1.5)]
    [InlineData("degree", "deg", 351.0, 351.0)]
    [InlineData("inHg", "hPa", 29.92, 1013.2075)]
    public void Converts_scale_and_identity_pairs(string from, string to, double value, double expected)
        => Assert.Equal(expected, UnitConversions.Convert(from, to, value), precision: 4);

    [Theory]
    [InlineData(32.0, 0.0)]
    [InlineData(212.0, 100.0)]
    [InlineData(-40.0, -40.0)]
    [InlineData(50.0, 10.0)]
    public void Fahrenheit_to_celsius_is_not_a_scale_factor(double fahrenheit, double celsius)
    {
        Assert.Equal(celsius, UnitConversions.Convert("°F", "degC", fahrenheit), precision: 10);
        // A pure multiplier through the origin cannot map 32 → 0 and 212 → 100 at once.
        Assert.NotEqual(0.0, UnitConversions.Convert("°F", "degC", 0.0));
    }

    [Fact]
    public void Kelvin_to_celsius_is_an_offset()
        => Assert.Equal(0.0, UnitConversions.Convert("K", "degC", 273.15), precision: 10);

    [Theory]
    [InlineData("cm", "m/s")]   // incompatible quantities
    [InlineData("km/h", "degC")]
    [InlineData("m s-1", "m s-1")] // the canonical side must be a canonical unit
    [InlineData("KM/H", "m/s")]  // unit strings are exact, as the sources state them
    public void Unknown_pairs_cannot_be_converted(string from, string to)
    {
        Assert.False(UnitConversions.CanConvert(from, to));
        Assert.False(UnitConversions.TryConvert(from, to, 1.0, out _));
        Assert.Throws<ArgumentException>(() => UnitConversions.Convert(from, to, 1.0));
    }

    [Fact]
    public void Every_seeded_mapping_has_a_conversion_to_its_canonical_unit()
    {
        var units = SeedData.Variables.ToDictionary(v => v.Id, v => v.Unit);

        Assert.All(SeedData.StationVariables, sv =>
            Assert.True(
                UnitConversions.CanConvert(sv.SourceUnit, units[sv.VariableId]),
                $"station {sv.StationId}: {sv.SourceField} '{sv.SourceUnit}' → '{units[sv.VariableId]}'"));
    }
}

public sealed class ObservationRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Previous = Now.AddHours(-1);

    [Fact]
    public void A_row_11_minutes_in_the_future_is_rejected_and_does_not_move_last_observation_at()
    {
        var good = new Reading(1, Now.AddMinutes(-5), 3.0);
        var future = new Reading(1, Now.AddMinutes(11), 4.0);

        var batch = ObservationRules.Accept([good, future], Previous, Now);

        Assert.Equal([good], batch.Accepted);
        Assert.Equal(1, batch.RejectedFuture);
        Assert.Equal(good.ObservedAt, batch.LastObservationAt);
    }

    [Fact]
    public void A_batch_of_only_future_rows_keeps_the_previous_last_observation_at()
    {
        var batch = ObservationRules.Accept([new Reading(1, Now.AddMinutes(11), 4.0)], Previous, Now);

        Assert.Empty(batch.Accepted);
        Assert.Equal(1, batch.RejectedFuture);
        Assert.Equal(Previous, batch.LastObservationAt);
    }

    [Fact]
    public void Exactly_10_minutes_ahead_is_accepted_and_one_second_more_is_not()
    {
        var edge = new Reading(1, Now.AddMinutes(10), 1.0);
        var past = new Reading(2, Now.AddMinutes(10).AddSeconds(1), 1.0);

        var batch = ObservationRules.Accept([edge, past], null, Now);

        Assert.Equal([edge], batch.Accepted);
        Assert.Equal(edge.ObservedAt, batch.LastObservationAt);
    }

    [Fact]
    public void An_older_batch_never_moves_last_observation_at_backwards()
    {
        var old = new Reading(1, Previous.AddHours(-3), 1.0);

        var batch = ObservationRules.Accept([old], Previous, Now);

        Assert.Equal([old], batch.Accepted);
        Assert.Equal(Previous, batch.LastObservationAt);
    }

    [Fact]
    public void A_station_never_observed_stays_unobserved_when_everything_is_rejected()
    {
        var batch = ObservationRules.Accept([new Reading(1, Now.AddDays(2), 1.0)], null, Now);

        Assert.Null(batch.LastObservationAt);
    }
}

public sealed class FreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(2);
    private static readonly TimeSpan OfflineAfter = TimeSpan.FromDays(3);

    [Fact]
    public void Never_observed_is_unknown()
    {
        var result = Freshness.Evaluate(null, StaleAfter, OfflineAfter, Now);

        Assert.Equal(FreshnessStatus.Unknown, result.Status);
        Assert.Null(result.Age);
    }

    [Fact]
    public void Exactly_stale_after_is_still_live()
        => Assert.Equal(FreshnessStatus.Live, Evaluate(StaleAfter).Status);

    [Fact]
    public void One_second_past_stale_after_is_stale()
        => Assert.Equal(FreshnessStatus.Stale, Evaluate(StaleAfter + TimeSpan.FromSeconds(1)).Status);

    [Fact]
    public void Exactly_offline_after_is_still_stale()
        => Assert.Equal(FreshnessStatus.Stale, Evaluate(OfflineAfter).Status);

    [Fact]
    public void One_second_past_offline_after_is_offline()
        => Assert.Equal(FreshnessStatus.Offline, Evaluate(OfflineAfter + TimeSpan.FromSeconds(1)).Status);

    [Fact]
    public void A_fresh_reading_is_live_with_its_age()
    {
        var result = Evaluate(TimeSpan.FromMinutes(34));

        Assert.Equal(FreshnessStatus.Live, result.Status);
        Assert.Equal(TimeSpan.FromMinutes(34), result.Age);
    }

    [Fact]
    public void A_reading_slightly_ahead_of_the_clock_is_live_with_age_zero()
    {
        var result = Evaluate(TimeSpan.FromMinutes(-5));

        Assert.Equal(FreshnessStatus.Live, result.Status);
        Assert.Equal(TimeSpan.Zero, result.Age);
    }

    [Fact]
    public void The_st_johns_buoys_60_minute_threshold_works_the_same_way()
    {
        var sixty = TimeSpan.FromMinutes(60);

        Assert.Equal(FreshnessStatus.Live, Freshness.Evaluate(Now - sixty, sixty, OfflineAfter, Now).Status);
        Assert.Equal(FreshnessStatus.Stale, Freshness.Evaluate(Now - sixty - TimeSpan.FromSeconds(1), sixty, OfflineAfter, Now).Status);
    }

    [Fact]
    public void Rejects_thresholds_that_make_no_sense()
        => Assert.Throws<ArgumentException>(() => Freshness.Evaluate(Now, TimeSpan.FromDays(4), OfflineAfter, Now));

    private static FreshnessResult Evaluate(TimeSpan age) => Freshness.Evaluate(Now - age, StaleAfter, OfflineAfter, Now);
}
