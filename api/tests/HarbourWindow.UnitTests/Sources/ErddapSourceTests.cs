using System.Net;
using System.Text.Json.Nodes;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;

namespace HarbourWindow.UnitTests.Sources;

public sealed class ErddapSourceTests
{
    private const string HolyroodWindow = "erddap-SMA_Holyrood_Buoy2-2026-12-08T00-06.json";
    private const string StJohnsWindow = "erddap-SMA_st_johns-2026-12-08T00-06.json";

    private static readonly DateTimeOffset Since = new(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 6, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Parses_all_twelve_holyrood_fields_from_the_recorded_response()
    {
        var (source, stub) = Create(_ => StubHandler.Json(Fixtures.Read(HolyroodWindow)));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Null(result.Error);
        // 6 hourly rows; sea surface temperature and both current fields were null in all of them.
        Assert.Equal(6 * 9, result.Observations.Count);
        Assert.Equal(6 * 3, result.NullsSkipped);
        Assert.Single(stub.Requests);

        var first = new DateTimeOffset(2026, 12, 8, 0, 26, 40, TimeSpan.Zero);
        Assert.Contains(new SourceObservation(SeedData.WindSpeedAvg, first, 5.8), result.Observations);
        Assert.Contains(new SourceObservation(SeedData.AirPressure, first, 1014.3), result.Observations);
        // Holyrood's wave direction is kept exactly as the source gives it, never flipped (ADR 0006).
        Assert.Contains(new SourceObservation(SeedData.WaveDirection, first, 351), result.Observations);
        Assert.DoesNotContain(result.Observations, o => o.VariableId == SeedData.SeaSurfaceTemperature);
        Assert.All(result.Observations, o => Assert.Equal(TimeSpan.Zero, o.ObservedAt.Offset));
    }

    [Fact]
    public async Task Parses_the_st_johns_buoy_at_its_30_minute_cadence()
    {
        var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read(StJohnsWindow)));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_st_johns"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Equal(12 * 12, result.Observations.Count);
        Assert.Equal(0, result.NullsSkipped);
        var times = result.Observations.Select(o => o.ObservedAt).Distinct().Order().ToList();
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.Equal(TimeSpan.FromMinutes(30), pair.Second - pair.First));
        // Values stay in source units: current speed is still mm/s.
        Assert.Contains(new SourceObservation(SeedData.CurrentSpeedSurface, times[0], 469), result.Observations);
    }

    [Fact]
    public async Task The_day_one_fixture_matches_the_seed_mappings()
    {
        var (source, _) = Create(_ => StubHandler.Json(Fixtures.Read("erddap-st-johns-latest.json")));
        var station = SeedStations.ByExternalId("SMA_st_johns").OnlyFields("wave_ht_sig", "wind_spd_avg", "surface_temp_avg");

        var result = await source.FetchSinceAsync(station, Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Equal(3, result.Observations.Count);
        Assert.Contains(new SourceObservation(SeedData.WaveHeightSignificant, new(2026, 12, 8, 3, 30, 1, TimeSpan.Zero), 2.4), result.Observations);
    }

    [Fact]
    public async Task Builds_the_tabledap_query_with_every_mapped_field()
    {
        var (source, stub) = Create(_ => StubHandler.Json(Fixtures.Read(HolyroodWindow)));

        await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(
            "/erddap/tabledap/SMA_Holyrood_Buoy2.json?time,wind_spd_avg,wind_spd_max,wind_dir_avg,air_temp_avg,"
            + "air_pressure_avg,surface_temp_avg,wave_ht_sig,wave_ht_max,wave_period_max,wave_dir_avg,curr_spd_avg,curr_dir_avg"
            + "&time%3E=2026-12-08T00:00:00Z&orderBy(%22time%22)",
            Assert.Single(stub.PathsAndQueries));
    }

    [Fact]
    public async Task The_no_matching_results_404_is_no_new_data()
    {
        var (source, stub) = Create(_ => Fixtures.ReadHttp("erddap-holyrood-empty-result.http.txt"));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.NoNewData, result.Status);
        Assert.Empty(result.Observations);
        Assert.Null(result.Error);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task Any_other_404_is_a_source_error()
    {
        var (source, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("Error {\n    code=404;\n    message=\"Not Found: Currently unknown datasetID=SMA_Holyrood_Buoy2\";\n}\n"),
        });

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
        Assert.Contains("404", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_5xx_is_a_source_error()
    {
        var (source, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
    }

    [Fact]
    public async Task A_unit_mismatch_fails_the_whole_batch_as_parse_error()
    {
        // The recorded response, edited so current speed claims to be in cm/s.
        var edited = Fixtures.Read(StJohnsWindow).Replace("\"mm s-1\"", "\"cm s-1\"", StringComparison.Ordinal);
        var (source, _) = Create(_ => StubHandler.Json(edited));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_st_johns"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
        Assert.Empty(result.Observations);
        Assert.Contains("curr_spd_avg", result.Error, StringComparison.Ordinal);
        Assert.Contains("cm s-1", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sea Surface Wave To Direction", "sea_surface_wave_to_direction")]
    [InlineData("Sea Surface Wave From Direction", "sea_surface_wave_from_direction")]
    public async Task Wave_direction_labels_never_affect_a_poll(string longName, string standardName)
    {
        // SmartAtlantic may correct Holyrood's "to" label at any time (ADR 0006). The adapter requests only the
        // data, never the info page that holds the labels, and ignores them even if a response carried them.
        var body = JsonNode.Parse(Fixtures.Read(HolyroodWindow))!;
        body["table"]!["attributes"] = new JsonObject
        {
            ["wave_dir_avg"] = new JsonObject { ["long_name"] = longName, ["standard_name"] = standardName },
        };
        var (source, stub) = Create(_ => StubHandler.Json(body.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Contains(
            new SourceObservation(SeedData.WaveDirection, new(2026, 12, 8, 0, 26, 40, TimeSpan.Zero), 351), result.Observations);
        Assert.StartsWith("/erddap/tabledap/", Assert.Single(stub.PathsAndQueries), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_column_is_a_parse_error()
    {
        var table = JsonNode.Parse(Fixtures.Read(StJohnsWindow))!["table"]!;
        var index = table["columnNames"]!.AsArray().Select(n => n!.GetValue<string>()).ToList().IndexOf("wave_ht_max");
        foreach (var key in new[] { "columnNames", "columnTypes", "columnUnits" })
        {
            table[key]!.AsArray().RemoveAt(index);
        }

        foreach (var row in table["rows"]!.AsArray())
        {
            row!.AsArray().RemoveAt(index);
        }

        var (source, _) = Create(_ => StubHandler.Json(table.Root.ToJsonString()));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_st_johns"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
        Assert.Contains("wave_ht_max", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_response_that_is_not_json_is_a_parse_error()
    {
        var (source, _) = Create(_ => StubHandler.Json("<html>maintenance</html>"));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_st_johns"), Since, Ct);

        Assert.Equal(PollStatuses.ParseError, result.Status);
    }

    [Fact]
    public async Task Long_windows_are_fetched_in_contiguous_seven_day_pages()
    {
        // A 30-day backfill: pages 1–4 are bounded, the last one is open-ended. Empty pages answer with
        // ERDDAP's no-match 404 and do not stop the fetch.
        var since = Now.AddDays(-30);
        var (source, stub) = Create(request => request.RequestUri!.Query.Contains("time%3C", StringComparison.Ordinal)
            ? Fixtures.ReadHttp("erddap-holyrood-empty-result.http.txt")
            : StubHandler.Json(Fixtures.Read(HolyroodWindow)));

        var result = await source.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        var bounds = stub.PathsAndQueries.Select(q => (
            From: Between(q, "time%3E=", "&"),
            To: q.Contains("time%3C", StringComparison.Ordinal) ? Between(q, "time%3C", "&") : null)).ToList();
        Assert.Equal(5, bounds.Count);
        Assert.Equal("2026-11-08T06:00:00Z", bounds[0].From);
        Assert.All(bounds.Zip(bounds.Skip(1)), pair => Assert.Equal(pair.First.To, pair.Second.From));
        Assert.Null(bounds[^1].To);
        Assert.All(bounds.SkipLast(1), b => Assert.NotNull(b.To));
    }

    [Fact]
    public async Task Refuses_a_station_from_another_source()
    {
        var (source, _) = Create(_ => throw new InvalidOperationException("no request expected"));

        await Assert.ThrowsAsync<ArgumentException>(
            () => source.FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct));
    }

    private static (ErddapSource Source, StubHandler Stub) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var stub = new StubHandler(respond);
#pragma warning disable CA2000 // The HttpClient lives as long as the test.
        var http = new HttpClient(stub) { BaseAddress = new Uri("https://www.smartatlantic.ca/erddap/") };
#pragma warning restore CA2000
        return (new ErddapSource(http, new FixedTime(Now)), stub);
    }

    private static string Between(string text, string start, string end)
    {
        var from = text.IndexOf(start, StringComparison.Ordinal) + start.Length;
        var to = text.IndexOf(end, from, StringComparison.Ordinal);
        return text[from..to];
    }
}
