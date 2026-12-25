namespace HarbourWindow.Infrastructure.Persistence;

// Persistence entities. Table and column names come from UseSnakeCaseNamingConvention(), so
// `StationVariable.SourceUnit` is `station_variables.source_unit`. No navigation properties:
// the API reads from memory, and the worker writes through the raw upsert, so nothing here
// needs object graphs. Foreign keys are configured in Configurations/.

/// <summary>A data provider. Explicit, seeded ids.</summary>
public sealed class Source
{
    public short Id { get; set; }

    /// <summary>Stable public code, e.g. <c>smartatlantic-erddap</c>.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    public required string BaseUrl { get; set; }

    /// <summary>e.g. <c>CC BY 4.0</c>.</summary>
    public required string LicenceName { get; set; }

    public required string LicenceUrl { get; set; }

    /// <summary>Default attribution text for the source's stations; a station can override it.</summary>
    public required string Attribution { get; set; }
}

public static class StationKinds
{
    public const string Buoy = "buoy";
    public const string Land = "land";
    public const string WaterLevel = "water_level";
}

public static class PollStatuses
{
    public const string Ok = "ok";
    public const string NoNewData = "no_new_data";
    public const string SourceError = "source_error";
    public const string ParseError = "parse_error";
}

/// <summary>An observing platform. Ids are sent explicitly by seed migrations.</summary>
public sealed class Station
{
    public int Id { get; set; }

    public short SourceId { get; set; }

    /// <summary>Stable public code used in URLs, e.g. <c>holyrood-buoy-2</c>.</summary>
    public required string Code { get; set; }

    /// <summary>The source's own id: the ERDDAP dataset id or the ECCC station id.</summary>
    public required string ExternalId { get; set; }

    public required string Name { get; set; }

    /// <summary>One of <see cref="StationKinds"/>.</summary>
    public required string Kind { get; set; }

    public double Latitude { get; set; }

    public double Longitude { get; set; }

    public string TimeZone { get; set; } = "America/St_Johns";

    public TimeSpan ExpectedInterval { get; set; }

    public TimeSpan StaleAfter { get; set; }

    public TimeSpan OfflineAfter { get; set; } = TimeSpan.FromDays(3);

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Station-specific attribution that replaces the source's default, for stations whose data
    /// carries its own notice (St. John's International: NAV CANADA). Null means use the source's.
    /// </summary>
    public string? Attribution { get; set; }

    /// <summary>Newest ACCEPTED observation; rejected rows never move it.</summary>
    public DateTimeOffset? LastObservationAt { get; set; }

    public DateTimeOffset? LastPollAt { get; set; }

    /// <summary>One of <see cref="PollStatuses"/>.</summary>
    public string? LastPollStatus { get; set; }

    public string? LastPollError { get; set; }
}

/// <summary>A canonical variable, always stored in SI units. Explicit, seeded ids.</summary>
public sealed class Variable
{
    public short Id { get; set; }

    /// <summary>Stable public code, e.g. <c>wave_height_significant</c>.</summary>
    public required string Code { get; set; }

    public required string Name { get; set; }

    /// <summary>Canonical unit: <c>m</c>, <c>m/s</c>, <c>s</c>, <c>degC</c>, <c>hPa</c>, <c>deg</c>, <c>%</c>.</summary>
    public required string Unit { get; set; }

    /// <summary>One plain sentence for <c>/v1/variables</c>: what is measured, and how.</summary>
    public string? Description { get; set; }
}

/// <summary>How one source field at one station maps to a canonical variable.</summary>
public sealed class StationVariable
{
    public int StationId { get; set; }

    public short VariableId { get; set; }

    /// <summary>The source's field name, e.g. <c>wave_ht_sig</c> or <c>avg_wnd_spd_10m_pst2mts</c>.</summary>
    public required string SourceField { get; set; }

    /// <summary>
    /// The unit exactly as the source states it (<c>mm s-1</c>, <c>km/h</c>, <c>°C</c>). Every batch
    /// compares the unit it receives with this; a mismatch fails the batch as <c>parse_error</c>.
    /// </summary>
    public required string SourceUnit { get; set; }

    /// <summary>
    /// For direction variables only: <c>from</c> or <c>to</c> (<see cref="DirectionConventions"/>): the
    /// convention this station's field really uses, set in the seed data (ADR 0006). Values are stored as the source gives them, never flipped, so the
    /// API passes the convention through and the UI labels each station correctly. Null for non-directions.
    /// </summary>
    public string? DirectionConvention { get; set; }
}

public static class DirectionConventions
{
    /// <summary>The direction the wind, waves or current come from (meteorological convention).</summary>
    public const string From = "from";

    /// <summary>The direction the waves or current travel toward (oceanographic convention).</summary>
    public const string To = "to";
}

/// <summary>One value. Key: (station, variable, observed time).</summary>
public sealed class Observation
{
    public int StationId { get; set; }

    public short VariableId { get; set; }

    public DateTimeOffset ObservedAt { get; set; }

    public double Value { get; set; }

    /// <summary>Set by the database (<c>now()</c>) on insert, and by the upsert when a value changes.</summary>
    public DateTimeOffset IngestedAt { get; set; }
}

/// <summary>One row per station per poll; kept for 30 days.</summary>
public sealed class IngestionRun
{
    public long Id { get; set; }

    public int StationId { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>One of <see cref="PollStatuses"/>.</summary>
    public required string Status { get; set; }

    public DateTimeOffset? WindowFrom { get; set; }

    public int? RowsReceived { get; set; }

    /// <summary>Values dropped before the upsert: <see cref="RowsNull"/> + <see cref="RowsFuture"/>.</summary>
    public int? RowsRejected { get; set; }

    /// <summary>Values the source sent as null (a sensor not reporting). Null on runs written before this column existed.</summary>
    public int? RowsNull { get; set; }

    /// <summary>Values timestamped more than 10 minutes in the future. Null on runs written before this column existed.</summary>
    public int? RowsFuture { get; set; }

    public int? RowsUpserted { get; set; }

    public string? Error { get; set; }
}
