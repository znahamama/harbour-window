using System.Security.Cryptography;
using HarbourWindow.Api.Cache;
using HarbourWindow.Api.V1;
using HarbourWindow.Core.Observations;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.UnitTests.Cache;

namespace HarbourWindow.UnitTests.V1;

public sealed class ObservationQueryTests
{
    private const string Holyrood = "holyrood-buoy-2";
    private const string WaveHeight = "wave_height_significant";

    // 12:30 UTC: 31 days back is 2026-11-08T12:30Z, so the earliest whole hour allowed is 13:00.
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 30, 0, TimeSpan.Zero);
    private static readonly CursorSigner Signer = new(RandomNumberGenerator.GetBytes(32));

    // Hourly values at :26:40 for the last 10 days.
    private static readonly StationSnapshot Station = CacheSnapshot.Empty(Catalog.All(), CatalogReference.FromSeed(), Now)
        .WithReadings(
            Holyrood,
            Enumerable.Range(0, 240).Select(h => new Reading(SeedData.WaveHeightSignificant, At(-h), h)),
            Now)
        .Stations[Holyrood];

    [Fact]
    public void Defaults_are_the_last_7_days_and_2000_rows()
    {
        var query = Valid(new ObservationParameters(WaveHeight, null, null, null, null));

        Assert.Equal(Now, query.To);
        Assert.Equal(Now.AddDays(-7), query.From);
        Assert.Equal(2000, query.Limit);
        Assert.Null(query.After);
    }

    [Theory]
    [InlineData("2026-12-09T10:00:00Z", "2026-12-09T09:00:00Z", "from")] // from after to
    [InlineData("2026-12-09T10:00:00Z", "2026-12-09T10:00:00Z", "from")] // empty range
    [InlineData("2026-12-09T10:30:00Z", null, "from")] // not a whole hour
    [InlineData(null, "2026-12-09T10:00:01Z", "to")]
    [InlineData("2026-12-09T10:00:00-03:30", null, "from")] // 13:30 UTC: a whole local hour is not a whole UTC hour
    [InlineData("2026-12-09T10:00:00", null, "from")] // no zone
    [InlineData("2026-12-09 10:00:00Z", null, "from")]
    [InlineData("yesterday", null, "from")]
    [InlineData("2026-11-08T12:00:00Z", null, "from")] // older than 31 days
    [InlineData(null, "2026-11-08T12:00:00Z", "to")]
    public void Bad_ranges_are_rejected_as_invalid_range(string? from, string? to, string field)
    {
        var errors = Invalid(new ObservationParameters(WaveHeight, from, to, null, null));

        Assert.Equal(ProblemTypes.InvalidRange, errors.Type);
        Assert.Contains(field, errors.Errors.Keys);
    }

    [Fact]
    public void The_31_day_message_says_where_the_data_starts()
    {
        var errors = Invalid(new ObservationParameters(WaveHeight, "2026-10-01T00:00:00Z", null, null, null));

        Assert.Equal(
            "from 2026-10-01T00:00:00Z is more than 31 days ago; raw data is available from 2026-11-08T13:00:00Z.",
            errors.Detail);
        Assert.Equal(["Must be within the last 31 days."], errors.Errors["from"]);
    }

    [Fact]
    public void The_earliest_whole_hour_inside_the_window_is_accepted()
        => Assert.Equal(
            new DateTimeOffset(2026, 11, 8, 13, 0, 0, TimeSpan.Zero),
            Valid(new ObservationParameters(WaveHeight, "2026-11-08T13:00:00Z", null, null, null)).From);

    [Fact]
    public void A_zone_offset_that_lands_on_a_whole_utc_hour_is_accepted()
        => Assert.Equal(
            new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero),
            Valid(new ObservationParameters(WaveHeight, "2026-12-09T06:30:00-03:30", null, null, null)).From);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative_humidity")] // an ECCC variable Holyrood does not report
    [InlineData("WAVE_HEIGHT_SIGNIFICANT")]
    public void A_variable_the_station_does_not_report_is_rejected(string? variable)
    {
        var errors = Invalid(new ObservationParameters(variable, null, null, null, null));

        Assert.Equal(ProblemTypes.InvalidParameter, errors.Type);
        Assert.Contains("variable", errors.Errors.Keys);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("5001")]
    [InlineData("-1")]
    [InlineData("ten")]
    [InlineData("1.5")]
    public void Limits_outside_1_to_5000_are_rejected(string limit)
        => Assert.Contains("limit", Invalid(new ObservationParameters(WaveHeight, null, null, limit, null)).Errors.Keys);

    [Fact]
    public void A_signed_cursor_round_trips()
    {
        var payload = new CursorPayload(Holyrood, WaveHeight, 1, 2, 3);

        Assert.True(Signer.TryVerify(Signer.Sign(payload), out var read));
        Assert.Equal(payload, read);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-cursor")]
    [InlineData("a.b.c")]
    [InlineData(".")]
    public void Malformed_cursors_are_rejected(string cursor)
        => Assert.False(Signer.TryVerify(cursor, out _));

    [Fact]
    public void An_edited_cursor_is_rejected()
    {
        var cursor = Signer.Sign(new CursorPayload(Holyrood, WaveHeight, 1, 2, 3));
        // Re-encode the body with another timestamp, keeping the old signature.
        var forged = Signer.Sign(new CursorPayload(Holyrood, WaveHeight, 1, 2, 4)).Split('.')[0] + "." + cursor.Split('.')[1];

        Assert.False(Signer.TryVerify(forged, out _));
        var errors = Invalid(new ObservationParameters(WaveHeight, null, null, null, forged));
        Assert.Equal(ProblemTypes.InvalidCursor, errors.Type);
    }

    [Fact]
    public void A_cursor_signed_with_another_key_is_rejected()
    {
        var other = new CursorSigner(RandomNumberGenerator.GetBytes(32));
        Assert.False(Signer.TryVerify(other.Sign(new CursorPayload(Holyrood, WaveHeight, 1, 2, 3)), out _));
    }

    [Fact]
    public void Keys_derived_from_the_same_origin_secret_agree_so_cursors_survive_a_deploy()
    {
        static CursorSigner FromSecret(string secret) => CursorSigner.Create(null, secret);

        var cursor = FromSecret("s3cret").Sign(new CursorPayload(Holyrood, WaveHeight, 1, 2, 3));

        Assert.True(FromSecret("s3cret").TryVerify(cursor, out _));
        Assert.False(FromSecret("other").TryVerify(cursor, out _));
    }

    [Fact]
    public void Pages_return_every_row_once_and_the_last_page_has_no_cursor()
    {
        var first = Valid(new ObservationParameters(WaveHeight, "2026-12-08T00:00:00Z", "2026-12-09T00:00:00Z", "10", null));
        var all = new List<Point>();
        var (items, next) = ObservationQueryRules.Page(first, Holyrood, Signer);
        all.AddRange(items);
        var pages = 1;
        while (next is not null)
        {
            // The next request repeats the parameters and adds the cursor.
            var query = Valid(new ObservationParameters(WaveHeight, "2026-12-08T00:00:00Z", "2026-12-09T00:00:00Z", "10", next));
            (items, next) = ObservationQueryRules.Page(query, Holyrood, Signer);
            all.AddRange(items);
            pages++;
        }

        Assert.Equal(24, all.Count); // :26:40 of each hour from 00 to 23
        Assert.Equal(all.Count, all.Select(p => p.T).Distinct().Count());
        Assert.Equal(3, pages);
        Assert.Equal(Station.Variables[WaveHeight].Range(first.From, first.To).ToArray(), all);
    }

    [Fact]
    public void A_cursor_carries_its_range_when_from_and_to_are_omitted()
    {
        // With defaults, "to" is now, which moves; the cursor pins the range of the first page.
        var first = Valid(new ObservationParameters(WaveHeight, null, null, "5", null));
        var (_, next) = ObservationQueryRules.Page(first, Holyrood, Signer);

        var later = Now.AddMinutes(20);
        Assert.True(ObservationQueryRules.TryValidate(Station, new ObservationParameters(WaveHeight, null, null, "5", next), later, Signer, out var query, out _));
        Assert.Equal((first.From, first.To), (query!.From, query.To));
    }

    [Theory]
    [InlineData("wave_direction", null, null)] // another variable
    [InlineData(WaveHeight, "2026-12-08T01:00:00Z", null)] // another range
    [InlineData(WaveHeight, null, "2026-12-09T01:00:00Z")]
    public void A_cursor_reused_with_another_variable_or_range_is_rejected(string variable, string? from, string? to)
    {
        var first = Valid(new ObservationParameters(WaveHeight, "2026-12-08T00:00:00Z", "2026-12-09T00:00:00Z", "10", null));
        var (_, next) = ObservationQueryRules.Page(first, Holyrood, Signer);

        var errors = Invalid(new ObservationParameters(
            variable, from ?? "2026-12-08T00:00:00Z", to ?? "2026-12-09T00:00:00Z", "10", next));

        Assert.Equal(ProblemTypes.InvalidCursor, errors.Type);
    }

    [Fact]
    public void A_cursor_reused_with_another_station_is_rejected()
    {
        var cursor = Signer.Sign(new CursorPayload("st-johns-buoy", WaveHeight, Now.AddDays(-7).UtcTicks, Now.UtcTicks, Now.AddDays(-1).UtcTicks));
        Assert.Equal(ProblemTypes.InvalidCursor, Invalid(new ObservationParameters(WaveHeight, null, null, null, cursor)).Type);
    }

    private static DateTimeOffset At(int hours) => new DateTimeOffset(2026, 12, 9, 11, 26, 40, TimeSpan.Zero).AddHours(hours);

    private static ObservationQuery Valid(ObservationParameters parameters)
    {
        Assert.True(ObservationQueryRules.TryValidate(Station, parameters, Now, Signer, out var query, out var errors), errors?.Detail);
        return query!;
    }

    private static QueryErrors Invalid(ObservationParameters parameters)
    {
        Assert.False(ObservationQueryRules.TryValidate(Station, parameters, Now, Signer, out _, out var errors));
        return errors!;
    }
}
