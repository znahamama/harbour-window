using System.Text.Json.Nodes;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;

namespace HarbourWindow.UnitTests.Sources;

public sealed class EcccSwobSourceTests
{
    /// <summary>
    /// CYYT, Dec 7 07:00–13:00 UTC: 12 reports for 9 observation times. 07:00, 08:00 and 12:00 each come
    /// as an original and a correction (CCA, listed before its original); 11:33 and 12:26 are specials.
    /// </summary>
    private const string CyytWindow = "eccc-swob-CYYT-2026-12-07T07-13.json";

    private static readonly DateTimeOffset Since = new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Duplicate_and_corrected_reports_collapse_to_one_row_per_variable_and_time()
    {
        var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read(CyytWindow)));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        var keys = result.Observations.Select(o => (o.VariableId, o.ObservedAt)).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(9, result.Observations.Select(o => o.ObservedAt).Distinct().Count());
        // All six mapped fields are present in every CYYT report (wind is the 2-minute average).
        Assert.Equal(9 * 6, result.Observations.Count);
        Assert.Equal(0, result.NullsSkipped);
        Assert.Contains(new SourceObservation(SeedData.WindSpeedAvg, new(2026, 12, 7, 7, 0, 0, TimeSpan.Zero), 46.4), result.Observations);
        Assert.Contains(new SourceObservation(SeedData.AirTemperature, new(2026, 12, 7, 11, 33, 0, TimeSpan.Zero), -3.1), result.Observations);
    }

    [Theory]
    [InlineData("orig")] // the stale original disagrees: the correction must still win
    [InlineData("CCA")]  // the correction changes the value: its value must be the one kept
    public async Task The_latest_correction_wins_whichever_report_is_edited(string editedReport)
    {
        // The recorded corrections only change fields we do not keep, so this edits one report's air
        // temperature at 12:00 to tell the two apart. Processing times are untouched (CCA is later).
        var document = JsonNode.Parse(Fixtures.Read(CyytWindow))!;
        var report = document["features"]!.AsArray()
            .Select(f => f!["properties"]!)
            .Single(p => p["date_tm-value"]!.GetValue<string>() == "2026-12-07T12:00:00.000Z"
                      && p["cor-value"]!.GetValue<string>() == editedReport);
        report["air_temp"] = 99.5;
        var (source, _) = Create(_ => StubHandler.Json(document.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        var kept = result.Observations.Single(o =>
            o.VariableId == SeedData.AirTemperature && o.ObservedAt == new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));
        Assert.Equal(editedReport == "CCA" ? 99.5 : -2.9, kept.Value);
    }

    [Fact]
    public async Task Both_day_one_fixtures_match_the_seed_mappings()
    {
        foreach (var (station, fixture) in new[] { ("CYYT", "eccc-swob-CYYT-latest.json"), ("CAJW", "eccc-swob-CAJW-latest.json") })
        {
            var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read(fixture)));

            var result = await source.FetchSinceAsync(SeedStations.ByExternalId(station), Since, Ct);

            Assert.Equal(PollStatuses.Ok, result.Status);
            Assert.Equal(6, result.Observations.Count);
        }
    }

    [Fact]
    public async Task Values_stay_in_source_units()
    {
        var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read("eccc-swob-CYYT-latest.json")));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        var at = new DateTimeOffset(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
        Assert.Contains(new SourceObservation(SeedData.WindSpeedAvg, at, 10.1), result.Observations); // km/h
        Assert.Contains(new SourceObservation(SeedData.AirTemperature, at, -1.5), result.Observations);
        Assert.Contains(new SourceObservation(SeedData.AirPressure, at, 1013.2), result.Observations);
    }

    [Fact]
    public async Task A_uom_mismatch_fails_the_whole_batch_as_parse_error()
    {
        var document = JsonNode.Parse(Fixtures.Read(CyytWindow))!;
        document["features"]![5]!["properties"]!["air_temp-uom"] = "°F";
        var (source, _) = Create(_ => StubHandler.Json(document.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
        Assert.Empty(result.Observations);
        Assert.Contains("air_temp", result.Error, StringComparison.Ordinal);
        Assert.Contains("°F", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_uom_is_a_parse_error()
    {
        var document = JsonNode.Parse(Fixtures.Read(CyytWindow))!;
        document["features"]![0]!["properties"]!.AsObject().Remove("mslp-uom");
        var (source, _) = Create(_ => StubHandler.Json(document.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
    }

    [Fact]
    public async Task A_mapped_field_missing_from_every_report_is_a_parse_error()
    {
        var document = JsonNode.Parse(Fixtures.Read(CyytWindow))!;
        foreach (var feature in document["features"]!.AsArray())
        {
            feature!["properties"]!.AsObject().Remove("rel_hum");
            feature["properties"]!.AsObject().Remove("rel_hum-uom");
        }

        var (source, _) = Create(_ => StubHandler.Json(document.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
        Assert.Contains("rel_hum", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_null_value_is_skipped_and_counted()
    {
        var document = JsonNode.Parse(Fixtures.Read("eccc-swob-CAJW-latest.json"))!;
        document["features"]![0]!["properties"]!["dwpt_temp"] = null;
        var (source, _) = Create(_ => StubHandler.Json(document.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CAJW"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Equal(5, result.Observations.Count);
        Assert.Equal(1, result.NullsSkipped);
    }

    [Fact]
    public async Task A_report_from_another_station_is_a_parse_error()
    {
        // The CAJW fixture answered as if it were CYYT's.
        var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read("eccc-swob-CAJW-latest.json")));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
    }

    [Fact]
    public async Task No_features_is_no_new_data()
    {
        var empty = """{"type":"FeatureCollection","features":[],"numberMatched":0,"numberReturned":0,"links":[]}""";
        var (source, _) = Create(_ => StubHandler.Json(empty));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.NoNewData, result.Status);
    }

    [Fact]
    public async Task Builds_the_swob_query_and_stops_after_a_short_page()
    {
        var (source, stub) = Create(_ => StubHandler.Json(Fixtures.Read(CyytWindow)));

        await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(
            "/collections/swob-realtime/items?f=json&url=CYYT&datetime=2026-12-07T07:00:00Z/..&sortby=date_tm-value&limit=500&offset=0",
            Assert.Single(stub.PathsAndQueries));
    }

    [Fact]
    public async Task A_full_page_fetches_the_next_offset()
    {
        // Pretend the first page was full by repeating the recorded features up to the page size.
        var document = JsonNode.Parse(Fixtures.Read(CyytWindow))!;
        var features = document["features"]!.AsArray();
        var recorded = features.Select(f => f!.DeepClone()).ToList();
        while (features.Count < EcccSwobSource.PageSize)
        {
            features.Add(recorded[features.Count % recorded.Count].DeepClone());
        }

        var fullPage = document.ToJsonString();
        var (source, stub) = Create(request => StubHandler.Json(
            request.RequestUri!.Query.EndsWith("offset=0", StringComparison.Ordinal) ? fullPage : Fixtures.Read(CyytWindow)));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Equal(["offset=0", "offset=500"], stub.PathsAndQueries.Select(q => q[q.LastIndexOf("offset=", StringComparison.Ordinal)..]));
        Assert.Equal(9 * 6, result.Observations.Count);
    }

    private static (EcccSwobSource Source, StubHandler Stub) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var stub = new StubHandler(respond);
#pragma warning disable CA2000 // The HttpClient lives as long as the test.
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://api.weather.gc.ca/") };
#pragma warning restore CA2000
        return (new EcccSwobSource(http), stub);
    }
}
