using HarbourWindow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HarbourWindow.IntegrationTests;

/// <summary>
/// The plan's raw unnest upsert, run against the schema the EF migrations generate. If the EF model
/// and the SQL ever disagree on a table or column name, these fail.
/// </summary>
public sealed class ObservationUpsertTests(PostgresFixture postgres)
{
    private const int Station = 1;          // Holyrood Buoy 2, from the seed migration
    private const short WaveHeight = 7;     // wave_height_significant
    private const short WindSpeed = 1;      // wind_speed_avg

    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 0, 26, 40, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upsert_inserts_a_batch_into_the_ef_generated_schema()
    {
        await using var db = await MigratedContextAsync();
        var batch = Hourly(WaveHeight, from: 0, count: 3, value: h => 1.0 + h);

        var written = await db.UpsertObservationsAsync(Station, batch, Ct);

        Assert.Equal(3, written);
        var stored = await db.Observations.OrderBy(o => o.ObservedAt).ToListAsync(Ct);
        Assert.Equal(batch.Select(r => (r.VariableId, r.ObservedAt, r.Value)),
                     stored.Select(o => (o.VariableId, o.ObservedAt, o.Value)));
        Assert.All(stored, o => Assert.Equal(Station, o.StationId));
        Assert.All(stored, o => Assert.Equal(TimeSpan.Zero, o.ObservedAt.Offset));
    }

    [Fact]
    public async Task Upserting_the_same_batch_twice_writes_nothing_the_second_time()
    {
        await using var db = await MigratedContextAsync();
        var batch = Hourly(WaveHeight, from: 0, count: 6, value: h => 0.5 + (h / 10.0))
            .Concat(Hourly(WindSpeed, from: 0, count: 6, value: h => 7.0 + h))
            .ToList();

        Assert.Equal(12, await db.UpsertObservationsAsync(Station, batch, Ct));
        var before = await RowVersionsAsync(db);

        var second = await db.UpsertObservationsAsync(Station, batch, Ct);

        Assert.Equal(0, second);
        // No new row versions at all: xmin and ingested_at are untouched, so Postgres wrote nothing.
        Assert.Equal(before, await RowVersionsAsync(db));
    }

    [Fact]
    public async Task A_changed_value_is_updated_and_restamped()
    {
        await using var db = await MigratedContextAsync();
        await db.UpsertObservationsAsync(Station, Hourly(WaveHeight, from: 0, count: 3, value: _ => 1.0), Ct);
        var before = await RowVersionsAsync(db);

        var written = await db.UpsertObservationsAsync(
            Station, [new ObservationRow(WaveHeight, T0.AddHours(1), 1.25)], Ct);

        Assert.Equal(1, written);
        var after = await RowVersionsAsync(db);
        var changedKey = (WaveHeight, T0.AddHours(1));
        Assert.NotEqual(before[changedKey], after[changedKey]);
        Assert.Equal(1.25, (await db.Observations.SingleAsync(o => o.ObservedAt == T0.AddHours(1), Ct)).Value);
        // The other two rows were not touched.
        Assert.Equal(before.Where(kv => kv.Key != changedKey), after.Where(kv => kv.Key != changedKey));
    }

    [Fact]
    public async Task Overlapping_and_out_of_order_batches_end_with_one_row_per_key()
    {
        await using var db = await MigratedContextAsync();

        // First poll: hours 0–5. Second poll overlaps it by 3 hours, arrives newest first, and
        // carries one corrected value (hour 4). A late upload then fills hours -3 to -1, shuffled.
        var first = Hourly(WaveHeight, from: 0, count: 6, value: h => h)
            .Concat(Hourly(WindSpeed, from: 0, count: 6, value: h => 10 + h));
        var second = Hourly(WaveHeight, from: 3, count: 6, value: h => h == 4 ? 40 : h)
            .Concat(Hourly(WindSpeed, from: 3, count: 6, value: h => 10 + h))
            .Reverse();
        var late = new[] { -1, -3, -2 }.Select(h => new ObservationRow(WaveHeight, T0.AddHours(h), h));

        await db.UpsertObservationsAsync(Station, first.ToList(), Ct);
        await db.UpsertObservationsAsync(Station, second.ToList(), Ct);
        await db.UpsertObservationsAsync(Station, late.ToList(), Ct);

        var rows = await db.Observations.ToListAsync(Ct);
        var keys = rows.Select(o => (o.VariableId, o.ObservedAt)).ToList();

        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Equal(12, rows.Count(o => o.VariableId == WaveHeight));  // hours -3..8
        Assert.Equal(9, rows.Count(o => o.VariableId == WindSpeed));    // hours 0..8
        Assert.Equal(
            Enumerable.Range(-3, 12).Select(h => T0.AddHours(h)),
            rows.Where(o => o.VariableId == WaveHeight).Select(o => o.ObservedAt).Order());
        Assert.Equal(40, rows.Single(o => o.VariableId == WaveHeight && o.ObservedAt == T0.AddHours(4)).Value);
        Assert.Equal(3, rows.Single(o => o.VariableId == WaveHeight && o.ObservedAt == T0.AddHours(3)).Value);
    }

    [Fact]
    public async Task Upsert_runs_inside_the_callers_transaction()
    {
        await using var db = await MigratedContextAsync();

        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            await db.UpsertObservationsAsync(Station, Hourly(WaveHeight, from: 0, count: 2, value: _ => 1), Ct);
            await transaction.RollbackAsync(Ct);
        });

        Assert.Equal(0, await db.Observations.CountAsync(Ct));
    }

    [Fact]
    public async Task Rejects_non_utc_times()
    {
        await using var db = await MigratedContextAsync();
        var newfoundland = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.FromHours(-3.5));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            db.UpsertObservationsAsync(Station, [new ObservationRow(WaveHeight, newfoundland, 1)], Ct));
    }

    private async Task<HarbourWindowDbContext> MigratedContextAsync()
        => PostgresFixture.CreateContext(await postgres.CreateMigratedDatabaseAsync(Ct));

    private static List<ObservationRow> Hourly(short variableId, int from, int count, Func<int, double> value)
        => Enumerable.Range(from, count).Select(h => new ObservationRow(variableId, T0.AddHours(h), value(h))).ToList();

    /// <summary>Each row's physical version (xmin) and ingested_at, by key.</summary>
    private static async Task<Dictionary<(short, DateTimeOffset), (string Xmin, DateTimeOffset IngestedAt)>> RowVersionsAsync(
        HarbourWindowDbContext db)
    {
        var rows = await db.Database
            .SqlQuery<RowVersion>($"""
                select variable_id, observed_at, xmin::text as xmin, ingested_at
                from observations
                """)
            .ToListAsync(Ct);
        return rows.ToDictionary(r => (r.VariableId, r.ObservedAt), r => (r.Xmin, r.IngestedAt));
    }

    private sealed record RowVersion(short VariableId, DateTimeOffset ObservedAt, string Xmin, DateTimeOffset IngestedAt);
}
