using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using HarbourWindow.Api.V1;
using HarbourWindow.Core.Observations;
using HarbourWindow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HarbourWindow.IntegrationTests.V1;

public sealed class EndpointTests : IDisposable
{
    private const string Holyrood = "/v1/stations/holyrood-buoy-2";
    private const string Cyyt = "/v1/stations/st-johns-international";

    private readonly ApiFactory _factory = new();

    public EndpointTests() => _factory.Seed();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Stations_lists_every_active_station_with_freshness()
    {
        var (response, json) = await GetAsync("/v1/stations");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertCacheControl(response, 60);
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["holyrood-buoy-2", "st-johns-buoy", "st-johns-west-climate", "st-johns-international"],
            items.Select(i => i.GetProperty("code").GetString()));

        var holyrood = items[0];
        Assert.Equal("America/St_Johns", holyrood.GetProperty("timeZone").GetString());
        Assert.Equal("smartatlantic-erddap", holyrood.GetProperty("source").GetString());
        var freshness = holyrood.GetProperty("freshness");
        Assert.Equal("live", freshness.GetProperty("status").GetString());
        Assert.Equal("2026-12-09T11:26:40Z", freshness.GetProperty("lastObservationAt").GetString());
        Assert.Equal(3800, freshness.GetProperty("ageSeconds").GetInt64());
        Assert.Equal(7200, freshness.GetProperty("staleAfterSeconds").GetInt64());
        Assert.Equal("2026-12-09T12:15:00Z", freshness.GetProperty("lastPollAt").GetString());
        Assert.Equal("ok", freshness.GetProperty("lastPollStatus").GetString());

        var buoy = items[1].GetProperty("freshness");
        Assert.Equal("unknown", buoy.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, buoy.GetProperty("ageSeconds").ValueKind);
        Assert.Equal(NavCanada.Notice, items[3].GetProperty("notice").GetString());
        Assert.Equal(JsonValueKind.Null, holyrood.GetProperty("notice").ValueKind);
    }

    [Fact]
    public async Task A_station_lists_its_variables_with_direction_only_on_direction_variables()
    {
        var (response, json) = await GetAsync(Holyrood);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3600, json.GetProperty("expectedIntervalSeconds").GetInt64());
        var variables = json.GetProperty("variables").EnumerateArray().ToDictionary(v => v.GetProperty("code").GetString()!);
        Assert.Equal(12, variables.Count);
        Assert.Equal("from", variables["wave_direction"].GetProperty("direction").GetString());
        Assert.Equal("from", variables["wind_direction"].GetProperty("direction").GetString());
        Assert.Equal("to", variables["current_direction_surface"].GetProperty("direction").GetString());
        Assert.False(variables["wave_height_significant"].TryGetProperty("direction", out _));
        Assert.Equal("m", variables["wave_height_significant"].GetProperty("unit").GetString());

        var (_, buoy) = await GetAsync("/v1/stations/st-johns-buoy");
        Assert.Equal("from", buoy.GetProperty("variables").EnumerateArray().Single(v => v.GetProperty("code").GetString() == "wave_direction").GetProperty("direction").GetString());
    }

    [Fact]
    public async Task Latest_gives_each_variable_its_own_time_and_the_source_object()
    {
        var (response, json) = await GetAsync($"{Holyrood}/latest");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertCacheControl(response, 60);
        var values = json.GetProperty("values").EnumerateArray().ToDictionary(v => v.GetProperty("variable").GetString()!);
        Assert.Equal(["wind_speed_avg", "wave_height_significant", "wave_direction"], values.Keys);
        Assert.Equal("2026-12-06T12:26:40Z", values["wind_speed_avg"].GetProperty("observedAt").GetString());
        Assert.Equal("2026-12-09T11:26:40Z", values["wave_height_significant"].GetProperty("observedAt").GetString());
        Assert.Equal(1.01, values["wave_height_significant"].GetProperty("value").GetDouble());
        Assert.Equal("from", values["wave_direction"].GetProperty("direction").GetString());
        Assert.False(values["wind_speed_avg"].TryGetProperty("direction", out _));

        var source = json.GetProperty("source");
        Assert.Equal("CC BY 4.0", source.GetProperty("licence").GetString());
        Assert.StartsWith("https://", source.GetProperty("licenceUrl").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Null, source.GetProperty("notice").ValueKind);
    }

    [Fact]
    public async Task Cyyt_carries_the_nav_canada_notice_wherever_its_data_appears()
    {
        var (_, station) = await GetAsync(Cyyt);
        var (_, latest) = await GetAsync($"{Cyyt}/latest");
        var (_, observations) = await GetAsync($"{Cyyt}/observations?variable=air_temperature");
        var (_, sources) = await GetAsync("/v1/sources");

        Assert.Equal(NavCanada.Notice, station.GetProperty("notice").GetString());
        Assert.Equal(NavCanada.Notice, latest.GetProperty("source").GetProperty("notice").GetString());
        Assert.Contains(NavCanada.Notice, latest.GetProperty("source").GetProperty("attribution").GetString(), StringComparison.Ordinal);
        Assert.Equal(NavCanada.Notice, observations.GetProperty("source").GetProperty("notice").GetString());
        var notices = sources.GetProperty("stationNotices").EnumerateArray().ToList();
        Assert.Equal("st-johns-international", Assert.Single(notices).GetProperty("station").GetString());
        Assert.Equal(NavCanada.Notice, notices[0].GetProperty("notice").GetString());
    }

    [Fact]
    public async Task Observations_return_the_range_oldest_first_with_its_bounds()
    {
        var (response, json) = await GetAsync($"{Holyrood}/observations?variable=wave_height_significant&from=2026-12-09T00:00:00Z&to=2026-12-09T06:00:00Z");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("2026-12-09T00:00:00Z", json.GetProperty("from").GetString());
        Assert.Equal("2026-12-09T06:00:00Z", json.GetProperty("to").GetString());
        Assert.Equal("m", json.GetProperty("variable").GetProperty("unit").GetString());
        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(
            ["2026-12-09T00:26:40Z", "2026-12-09T01:26:40Z", "2026-12-09T02:26:40Z", "2026-12-09T03:26:40Z", "2026-12-09T04:26:40Z", "2026-12-09T05:26:40Z"],
            items.Select(i => i.GetProperty("t").GetString()));
        Assert.Equal(JsonValueKind.Null, json.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Observations_cache_for_a_day_only_once_the_range_has_settled()
    {
        // Ends 3.5 hours before now: can no longer change.
        var (settled, _) = await GetAsync($"{Holyrood}/observations?variable=wave_height_significant&from=2026-12-08T00:00:00Z&to=2026-12-09T09:00:00Z");
        // Ends 2.5 hours before now: still inside the 2-hour overlap plus margin.
        var (recent, _) = await GetAsync($"{Holyrood}/observations?variable=wave_height_significant&from=2026-12-08T00:00:00Z&to=2026-12-09T10:00:00Z");
        var (defaults, _) = await GetAsync($"{Holyrood}/observations?variable=wave_height_significant");

        AssertCacheControl(settled, 86400);
        AssertCacheControl(recent, 60);
        AssertCacheControl(defaults, 60);
    }

    [Fact]
    public async Task Paging_returns_every_row_once_even_when_rows_arrive_between_pages()
    {
        const string Query = "variable=wave_height_significant&from=2026-12-08T00:00:00Z&to=2026-12-09T13:00:00Z&limit=10";
        var seen = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var (response, json) = await GetAsync($"{Holyrood}/observations?{Query}" + (cursor is null ? "" : $"&cursor={Uri.EscapeDataString(cursor)}"));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            seen.AddRange(json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("t").GetString()!));
            cursor = json.GetProperty("nextCursor").GetString();

            if (++pages == 2)
            {
                // The worker swaps in a new hour (12:26:40) and corrects an hour already paged past.
                _factory.Cache.Update(s => s.WithReadings("holyrood-buoy-2",
                    [new Reading(SeedData.WaveHeightSignificant, ApiFactory.At(0), 5), new Reading(SeedData.WaveHeightSignificant, ApiFactory.At(-30), 9)],
                    _factory.Clock.Now));
            }
        }
        while (cursor is not null);

        // 00:26:40 on Dec 8 through 12:26:40 on Dec 9: 37 hours, each exactly once, the new one included.
        Assert.Equal(37, seen.Count);
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Equal("2026-12-09T12:26:40Z", seen[^1]);
        Assert.Equal(seen.Order(StringComparer.Ordinal), seen);
    }

    [Fact]
    public async Task Bad_requests_are_problem_details_with_a_trace_id_and_errors()
    {
        var (response, json) = await GetAsync($"{Holyrood}/observations?variable=wave_height_significant&from=2026-10-01T00:00:00Z");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("/docs#v1/description/invalid-range", json.GetProperty("type").GetString());
        Assert.Equal("Invalid time range", json.GetProperty("title").GetString());
        Assert.Equal(400, json.GetProperty("status").GetInt32());
        Assert.Equal(
            "from 2026-10-01T00:00:00Z is more than 31 days ago; raw data is available from 2026-11-08T13:00:00Z.",
            json.GetProperty("detail").GetString());
        Assert.Equal($"{Holyrood}/observations", json.GetProperty("instance").GetString());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("traceId").GetString()));
        Assert.Equal("Must be within the last 31 days.", json.GetProperty("errors").GetProperty("from")[0].GetString());
        Assert.False(response.Headers.CacheControl?.Public ?? false);
    }

    [Theory]
    [InlineData("variable=nope", "variable")]
    [InlineData("variable=wave_height_significant&cursor=forged.cursor", "cursor")]
    [InlineData("variable=wave_height_significant&from=2026-12-09T10:30:00Z", "from")]
    [InlineData("variable=wave_height_significant&limit=0", "limit")]
    public async Task Each_kind_of_bad_parameter_is_400(string query, string field)
    {
        var (response, json) = await GetAsync($"{Holyrood}/observations?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(json.GetProperty("errors").TryGetProperty(field, out _));
        Assert.True(json.TryGetProperty("traceId", out _));
    }

    [Theory]
    [InlineData("/v1/stations/nowhere")]
    [InlineData("/v1/stations/nowhere/latest")]
    [InlineData("/v1/stations/nowhere/observations?variable=wave_height_significant")]
    [InlineData("/v1/stations/HOLYROOD-BUOY-2")]
    public async Task Unknown_stations_are_404_problems(string path)
    {
        var (response, json) = await GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("/docs#v1/description/unknown-station", json.GetProperty("type").GetString());
        Assert.True(json.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task An_unknown_route_is_a_404_problem_too()
    {
        var (response, json) = await GetAsync("/v1/nothing-here");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.True(json.TryGetProperty("traceId", out _));
    }

    [Theory]
    [InlineData("/v1/stations")]
    [InlineData("/v1/stations/nowhere")]
    [InlineData("/v1/stations/holyrood-buoy-2/observations?variable=nope")]
    [InlineData("/v1/sources")]
    public async Task Every_v1_response_links_to_the_licences(string path)
    {
        var (response, _) = await GetAsync(path);

        Assert.Equal("</v1/sources>; rel=\"license\"", Assert.Single(response.Headers.GetValues("Link")));
    }

    [Fact]
    public async Task The_403_for_a_missing_origin_header_also_links_to_the_licences()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/v1/stations", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Single(response.Headers.GetValues("Link"));
    }

    [Fact]
    public async Task Variables_lists_every_canonical_variable_with_a_description()
    {
        var (_, json) = await GetAsync("/v1/variables");

        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(14, items.Count);
        Assert.All(items, i => Assert.False(string.IsNullOrWhiteSpace(i.GetProperty("description").GetString())));
        Assert.Contains(items, i => i.GetProperty("code").GetString() == "relative_humidity" && i.GetProperty("unit").GetString() == "%");
    }

    [Fact]
    public async Task Sources_lists_each_licence_and_attribution()
    {
        var (_, json) = await GetAsync("/v1/sources");

        var items = json.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["smartatlantic-erddap", "eccc-swob"], items.Select(i => i.GetProperty("code").GetString()));
        Assert.All(items, i =>
        {
            Assert.False(string.IsNullOrWhiteSpace(i.GetProperty("attribution").GetString()));
            Assert.StartsWith("https://", i.GetProperty("licenceUrl").GetString(), StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData("/docs")] // redirects to /docs/
    [InlineData("/docs/scalar.js")]
    [InlineData("/docs/scalar.aspnetcore.js")]
    [InlineData("/docs/favicon.svg")]
    [InlineData("/openapi/v1.json")]
    public async Task The_docs_page_and_everything_it_loads_cache_for_five_minutes(string path)
    {
        using var client = _factory.CreateVerifiedClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertCacheControl(response, 300);
    }

    [Theory]
    [InlineData("/docs/")]
    [InlineData("/docs/scalar.js")]
    [InlineData("/openapi/v1.json")]
    public async Task The_docs_need_the_origin_header_too(string path)
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.CacheControl?.Public ?? false);
    }

    [Fact]
    public async Task The_openapi_document_carries_the_not_for_navigation_notice_and_scalar_serves_docs()
    {
        using var client = _factory.CreateVerifiedClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);
        using var docs = await client.GetAsync(new Uri("/docs", UriKind.Relative), Ct);

        Assert.Contains("Not for navigation or safety-of-life decisions", document.GetProperty("info").GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Equal("/", Assert.Single(document.GetProperty("servers").EnumerateArray()).GetProperty("url").GetString());
        var paths = document.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(
            ["/v1/stations", "/v1/stations/{code}", "/v1/stations/{code}/latest", "/v1/stations/{code}/observations", "/v1/variables", "/v1/sources"],
            paths);
        Assert.Equal(HttpStatusCode.OK, docs.StatusCode);
        Assert.Equal("text/html", docs.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Every_problem_type_is_a_relative_link_to_its_heading_in_the_docs()
    {
        using var client = _factory.CreateVerifiedClient();
        var document = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json", Ct);
        var description = document.GetProperty("info").GetProperty("description").GetString()!;

        Assert.Equal(5, ProblemTypes.All.Count);
        foreach (var type in ProblemTypes.All)
        {
            // Relative with the full path (RFC 9457 3.1.1): no host, so it resolves against whatever site served the error.
            Assert.StartsWith("/docs#v1/description/", type, StringComparison.Ordinal);
            var heading = type["/docs#v1/description/".Length..];
            Assert.Contains($"\n### {heading}\n", description, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_committed_contract_matches_the_served_document_and_types_numbers_strictly()
    {
        using var client = _factory.CreateVerifiedClient();
        var served = JsonNode.Parse(await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct));
        var committed = JsonNode.Parse(await File.ReadAllTextAsync(CommittedContractPath(), Ct));

        // A Debug build rewrites contracts/openapi.v1.json; if this fails, rebuild, commit the contract and
        // regenerate the web client (npm run generate:api in web/).
        Assert.True(JsonNode.DeepEquals(served, committed), "contracts/openapi.v1.json is out of date.");
        var value = served!["components"]!["schemas"]!["LatestValue"]!["properties"]!["value"]!;
        Assert.Equal("number", value["type"]!.GetValue<string>());
    }

    private static string CommittedContractPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "contracts", "openapi.v1.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("contracts/openapi.v1.json not found above the test output directory.");
    }

    [Fact]
    public async Task Health_is_503_until_the_cache_warms_then_200()
    {
        using var cold = new ApiFactory();
        using var client = cold.CreateClient();

        using (var warming = await client.GetAsync(new Uri("/health", UriKind.Relative), Ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, warming.StatusCode);
        }

        using (var v1 = await cold.CreateVerifiedClient().GetAsync(new Uri("/v1/stations", UriKind.Relative), Ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, v1.StatusCode);
            Assert.Equal("application/problem+json", v1.Content.Headers.ContentType?.MediaType);
        }

        cold.Seed();
        using var ok = await client.GetAsync(new Uri("/health", UriKind.Relative), Ct);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    private async Task<(HttpResponseMessage Response, JsonElement Json)> GetAsync(string path)
    {
        using var client = _factory.CreateVerifiedClient();
        var response = await client.GetAsync(new Uri(path, UriKind.Relative), Ct);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (response, json);
    }

    private static void AssertCacheControl(HttpResponseMessage response, int maxAge)
    {
        Assert.True(response.Headers.CacheControl?.Public);
        Assert.Equal(TimeSpan.FromSeconds(maxAge), response.Headers.CacheControl?.MaxAge);
    }
}

public sealed class ZeroDatabaseConnectionTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Every_v1_and_health_request_opens_zero_database_connections()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new ApiFactory(await postgres.CreateMigratedDatabaseAsync(ct));
        factory.Seed();

        // Control: the counter does see a connection when the app's own context opens one.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HarbourWindowDbContext>();
            Assert.Equal(4, await db.Stations.CountAsync(ct));
        }

        Assert.True(factory.Connections.Opened >= 1);
        factory.Connections.Reset();

        using var client = factory.CreateVerifiedClient();
        string[] paths =
        [
            "/health",
            "/v1/stations",
            "/v1/stations/holyrood-buoy-2",
            "/v1/stations/st-johns-international",
            "/v1/stations/holyrood-buoy-2/latest",
            "/v1/stations/holyrood-buoy-2/observations?variable=wave_height_significant",
            "/v1/stations/holyrood-buoy-2/observations?variable=wave_height_significant&from=2026-12-01T00:00:00Z&to=2026-12-09T00:00:00Z&limit=5",
            "/v1/stations/holyrood-buoy-2/observations?variable=nope",
            "/v1/stations/nowhere",
            "/v1/variables",
            "/v1/sources",
        ];
        foreach (var path in paths)
        {
            using var response = await client.GetAsync(new Uri(path, UriKind.Relative), ct);
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.NotFound, $"{path}: {response.StatusCode}");
        }

        Assert.Equal(0, factory.Connections.Opened);
    }
}
