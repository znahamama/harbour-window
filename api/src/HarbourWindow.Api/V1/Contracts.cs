using System.Text.Json.Serialization;

namespace HarbourWindow.Api.V1;

// The /v1 response shapes (docs/plan.md, "Phase 1 API contract"). Times are DateTime with Kind=Utc, which
// System.Text.Json writes as ISO 8601 with "Z" ("2026-12-05T20:26:40Z") and OpenAPI describes as date-time.
// Within v1, changes are additive only.

/// <summary>
/// Problem type URIs (RFC 9457 <c>type</c>). They are relative references with the full path, as RFC 9457
/// §3.1.1 recommends for relative types: resolved against the URL that was requested, each one opens its
/// section of <c>/docs</c> (the "Errors" headings in <see cref="ApiDescription"/>, whose ids Scalar
/// generates as <c>v1/description/{heading}</c>). No host is written here, so the site's address lives only
/// in CloudFront.
/// </summary>
public static class ProblemTypes
{
    public const string Base = "/docs#v1/description/";

    public const string InvalidParameter = Base + "invalid-parameter";
    public const string InvalidRange = Base + "invalid-range";
    public const string InvalidCursor = Base + "invalid-cursor";
    public const string UnknownStation = Base + "unknown-station";
    public const string WarmingUp = Base + "warming-up";

    public static IReadOnlyList<string> All { get; } = [InvalidParameter, InvalidRange, InvalidCursor, UnknownStation, WarmingUp];
}

public sealed record Freshness(
    string Status,
    DateTime? LastObservationAt,
    long? AgeSeconds,
    long StaleAfterSeconds,
    DateTime? LastPollAt,
    string? LastPollStatus);

public sealed record StationSummary(
    string Code,
    string Name,
    string Kind,
    double Latitude,
    double Longitude,
    string TimeZone,
    string Source,
    string? Notice,
    Freshness Freshness);

public sealed record StationList(IReadOnlyList<StationSummary> Items);

/// <summary>A variable as one station reports it. <c>direction</c> appears on direction variables only.</summary>
public sealed record StationVariable(
    string Code,
    string Name,
    string Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direction);

public sealed record StationDetail(
    string Code,
    string Name,
    string Kind,
    double Latitude,
    double Longitude,
    string TimeZone,
    string Source,
    long ExpectedIntervalSeconds,
    IReadOnlyList<StationVariable> Variables,
    string? Notice,
    Freshness Freshness);

/// <summary>Where the data came from and under what terms. <c>notice</c> is null unless the station's data carries one.</summary>
public sealed record DataSource(string Attribution, string Licence, string LicenceUrl, string? Notice);

public sealed record LatestValue(
    string Variable,
    string Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direction,
    double Value,
    DateTime ObservedAt);

public sealed record LatestResponse(string Station, DataSource Source, Freshness Freshness, IReadOnlyList<LatestValue> Values);

public sealed record SeriesVariable(
    string Code,
    string Unit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Direction);

public sealed record ObservationPoint(DateTime T, double V);

public sealed record ObservationsResponse(
    string Station,
    SeriesVariable Variable,
    DataSource Source,
    DateTime From,
    DateTime To,
    IReadOnlyList<ObservationPoint> Items,
    string? NextCursor);

public sealed record VariableInfo(string Code, string Name, string Unit, string? Description);

public sealed record VariableList(IReadOnlyList<VariableInfo> Items);

public sealed record SourceInfo(string Code, string Name, string Licence, string LicenceUrl, string Attribution);

public sealed record StationNotice(string Station, string Notice);

public sealed record SourceList(IReadOnlyList<SourceInfo> Items, IReadOnlyList<StationNotice> StationNotices);

public sealed record HealthResponse(string Status, DateTime? CacheBuiltAt);
