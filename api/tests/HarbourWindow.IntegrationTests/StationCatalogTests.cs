using HarbourWindow.Infrastructure.Persistence;

namespace HarbourWindow.IntegrationTests;

public sealed class StationCatalogTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Cyyt_is_active_by_default_and_carries_nav_canadas_notice()
    {
        var stations = await LoadAsync(new StationOptions());

        Assert.Equal(["holyrood-buoy-2", "st-johns-buoy", "st-johns-west-climate", "st-johns-international"], stations.Keys);
        var cyyt = stations["st-johns-international"];
        Assert.Equal("Observational data provided by NAV CANADA. All rights reserved.", cyyt.Notice);
        Assert.EndsWith(NavCanada.Notice, cyyt.Attribution, StringComparison.Ordinal);
        Assert.All(stations.Values.Where(s => s.Code != cyyt.Code), s => Assert.Null(s.Notice));
    }

    [Fact]
    public async Task The_switch_drops_cyyt_and_nothing_else()
    {
        var stations = await LoadAsync(new StationOptions { IncludeNavCanadaStations = false });

        Assert.Equal(["holyrood-buoy-2", "st-johns-buoy", "st-johns-west-climate"], stations.Keys);
    }

    [Fact]
    public async Task Each_station_carries_its_sources_direction_conventions()
    {
        var stations = await LoadAsync(new StationOptions());

        string? Convention(string station, string variable) =>
            stations[station].Variables.Single(v => v.Code == variable).DirectionConvention;

        // As SmartAtlantic labels them, unflipped: Holyrood's waves "to", St. John's "from".
        Assert.Equal(DirectionConventions.To, Convention("holyrood-buoy-2", "wave_direction"));
        Assert.Equal(DirectionConventions.From, Convention("st-johns-buoy", "wave_direction"));
        Assert.Equal(DirectionConventions.To, Convention("holyrood-buoy-2", "current_direction_surface"));
        Assert.All(stations.Values, s => Assert.Equal(DirectionConventions.From, s.Variables.Single(v => v.Code == "wind_direction").DirectionConvention));
        // Only direction variables have a convention.
        Assert.All(
            stations.Values.SelectMany(s => s.Variables).Where(v => v.Unit != "deg"),
            v => Assert.Null(v.DirectionConvention));
        Assert.All(
            stations.Values.SelectMany(s => s.Variables).Where(v => v.Unit == "deg"),
            v => Assert.NotNull(v.DirectionConvention));
    }

    [Fact]
    public async Task Descriptors_for_the_adapters_keep_every_mapping()
    {
        var stations = await LoadAsync(new StationOptions());

        var holyrood = stations["holyrood-buoy-2"].ToDescriptor();

        Assert.Equal("smartatlantic-erddap", holyrood.SourceCode);
        Assert.Equal("SMA_Holyrood_Buoy2", holyrood.ExternalId);
        Assert.Equal(12, holyrood.Fields.Count);
        Assert.Contains(holyrood.Fields, f => f.SourceField == "curr_spd_avg" && f.SourceUnit == "mm s-1");
    }

    private async Task<Dictionary<string, CatalogStation>> LoadAsync(StationOptions options)
    {
        await using var db = PostgresFixture.CreateContext(await postgres.CreateMigratedDatabaseAsync(Ct));
        return (await StationCatalog.LoadAsync(db, options, Ct)).ToDictionary(s => s.Code);
    }
}
