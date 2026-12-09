using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>One accepted value for the upsert. <see cref="ObservedAt"/> must be UTC (offset 0).</summary>
public readonly record struct ObservationRow(short VariableId, DateTimeOffset ObservedAt, double Value);

/// <summary>
/// The bulk upsert from the plan: one statement per station, three parallel arrays unnested
/// into rows. EF Core has no native upsert, so this is the one raw SQL statement on the write
/// path; it relies on the snake_case names the EF model generates.
/// </summary>
public static class ObservationUpsert
{
    /// <summary>
    /// The <c>where</c> clause makes re-ingesting identical data write nothing, so the worker's
    /// overlap window is free. A batch must not hold the same key twice: Postgres rejects an
    /// <c>on conflict do update</c> that touches one row twice in a single statement.
    /// </summary>
    public const string Sql = """
        insert into observations (station_id, variable_id, observed_at, value)
        select @station_id, v, t, x
        from unnest(@variable_ids, @observed_ats, @values) as u(v, t, x)
        on conflict (station_id, variable_id, observed_at)
        do update set value = excluded.value, ingested_at = now()
        where observations.value is distinct from excluded.value
        """;

    /// <summary>
    /// Runs the upsert on the context's connection, inside its current transaction if there is one.
    /// Returns the number of rows inserted or changed; unchanged rows are not counted.
    /// </summary>
    public static Task<int> UpsertObservationsAsync(
        this HarbourWindowDbContext db,
        int stationId,
        IReadOnlyCollection<ObservationRow> rows,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(rows);

        if (rows.Count == 0)
        {
            return Task.FromResult(0);
        }

        var variableIds = new short[rows.Count];
        var observedAts = new DateTimeOffset[rows.Count];
        var values = new double[rows.Count];
        var i = 0;
        foreach (var row in rows)
        {
            if (row.ObservedAt.Offset != TimeSpan.Zero)
            {
                throw new ArgumentException("Observation times must be UTC (offset 0).", nameof(rows));
            }

            variableIds[i] = row.VariableId;
            observedAts[i] = row.ObservedAt;
            values[i] = row.Value;
            i++;
        }

        return db.Database.ExecuteSqlRawAsync(
            Sql,
            [
                new NpgsqlParameter<int>("station_id", NpgsqlDbType.Integer) { TypedValue = stationId },
                new NpgsqlParameter<short[]>("variable_ids", NpgsqlDbType.Array | NpgsqlDbType.Smallint) { TypedValue = variableIds },
                new NpgsqlParameter<DateTimeOffset[]>("observed_ats", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz) { TypedValue = observedAts },
                new NpgsqlParameter<double[]>("values", NpgsqlDbType.Array | NpgsqlDbType.Double) { TypedValue = values },
            ],
            cancellationToken);
    }
}
