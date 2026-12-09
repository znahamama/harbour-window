using HarbourWindow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HarbourWindow.IntegrationTests;

public sealed class MigrationTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_migrations_apply_to_an_empty_database()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Ct);
        await using var db = PostgresFixture.CreateContext(connectionString);

        Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync(Ct));

        await db.Database.MigrateAsync(Ct);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(Ct));
        // The model and the last migration agree: nobody changed an entity without generating a migration.
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Runs_on_the_same_postgres_version_as_neon()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Ct);
        await using var db = PostgresFixture.CreateContext(connectionString);

        var version = await db.Database.SqlQuery<string>($"""select current_setting('server_version') as "Value" """)
            .SingleAsync(Ct);

        Assert.StartsWith("18.7", version, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tables_and_columns_are_snake_case()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresFixture.CreateContext(connectionString);

        var columns = await db.Database
            .SqlQuery<string>($"""
                select column_name as "Value" from information_schema.columns
                where table_schema = 'public' and table_name = 'observations'
                order by ordinal_position
                """)
            .ToListAsync(Ct);

        Assert.Equal(["station_id", "variable_id", "observed_at", "value", "ingested_at"], columns);
    }

    [Fact]
    public async Task Seed_has_two_sources_four_stations_and_their_mappings()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresFixture.CreateContext(connectionString);

        var sources = await db.Sources.OrderBy(s => s.Id).ToListAsync(Ct);
        Assert.Equal(["smartatlantic-erddap", "eccc-swob"], sources.Select(s => s.Code));
        Assert.Equal("https://www.smartatlantic.ca/erddap", sources[0].BaseUrl);

        var stations = await db.Stations.OrderBy(s => s.Id).ToDictionaryAsync(s => s.ExternalId, Ct);
        Assert.Equal(["SMA_Holyrood_Buoy2", "SMA_st_johns", "CAJW", "CYYT"], stations.Keys);

        Assert.Equal((TimeSpan.FromHours(1), TimeSpan.FromHours(2)), Cadence(stations["SMA_Holyrood_Buoy2"]));
        Assert.Equal((TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60)), Cadence(stations["SMA_st_johns"]));
        Assert.Equal((TimeSpan.FromHours(1), TimeSpan.FromHours(2)), Cadence(stations["CAJW"]));
        Assert.Equal((TimeSpan.FromHours(1), TimeSpan.FromHours(2)), Cadence(stations["CYYT"]));
        Assert.All(stations.Values, s => Assert.Equal(TimeSpan.FromDays(3), s.OfflineAfter));

        Assert.Contains(
            "Observational data provided by NAV CANADA. All rights reserved.",
            stations["CYYT"].Attribution,
            StringComparison.Ordinal);
        Assert.Null(stations["CAJW"].Attribution);

        Assert.Equal(14, await db.Variables.CountAsync(Ct));

        var perStation = await db.StationVariables
            .GroupBy(sv => sv.StationId)
            .Select(g => new { StationId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.StationId, g => g.Count, Ct);
        Assert.Equal(12, perStation[stations["SMA_Holyrood_Buoy2"].Id]);
        Assert.Equal(12, perStation[stations["SMA_st_johns"].Id]);
        Assert.Equal(6, perStation[stations["CAJW"].Id]);
        Assert.Equal(6, perStation[stations["CYYT"].Id]);

        // Units are stored exactly as the sources state them, not as canonical units.
        var currentSpeed = await db.StationVariables.SingleAsync(
            sv => sv.StationId == stations["SMA_Holyrood_Buoy2"].Id && sv.SourceField == "curr_spd_avg", Ct);
        Assert.Equal("mm s-1", currentSpeed.SourceUnit);
        var ecccWind = await db.StationVariables.SingleAsync(
            sv => sv.StationId == stations["CYYT"].Id && sv.SourceField == "avg_wnd_spd_10m_pst10mts", Ct);
        Assert.Equal("km/h", ecccWind.SourceUnit);
    }

    [Fact]
    public async Task Station_kind_is_constrained()
    {
        var connectionString = await postgres.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresFixture.CreateContext(connectionString);

        var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(
            "update stations set kind = 'ship' where id = 1", Ct));

        Assert.Equal("ck_stations_kind", error.ConstraintName);
    }

    private static (TimeSpan Expected, TimeSpan Stale) Cadence(Station s) => (s.ExpectedInterval, s.StaleAfter);
}
