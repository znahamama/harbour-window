using HarbourWindow.Infrastructure.Persistence;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>One source field the station maps to a canonical variable (a <c>station_variables</c> row).</summary>
public sealed record FieldMapping(short VariableId, string SourceField, string SourceUnit);

/// <summary>What an adapter needs to know about a station: its source's id for it, and its field mappings.</summary>
public sealed record StationDescriptor(int StationId, string Code, string SourceCode, string ExternalId, IReadOnlyList<FieldMapping> Fields);

/// <summary>
/// One value as the source gave it: the unit has been checked against <see cref="FieldMapping.SourceUnit"/>,
/// but the value is NOT converted (Core's conversion table does that) and future timestamps are not yet rejected.
/// </summary>
public readonly record struct SourceObservation(short VariableId, DateTimeOffset ObservedAt, double Value);

/// <summary>
/// The outcome of one fetch. <see cref="Status"/> is one of <see cref="PollStatuses"/>:
/// <list type="bullet">
/// <item><c>ok</c>: the source answered with rows (they may all be older than what is stored; the worker decides what is new).</item>
/// <item><c>no_new_data</c>: the source answered and had no rows in the window (ERDDAP's "no matching results" 404, an empty SWOB page).</item>
/// <item><c>source_error</c>: timeout, 5xx, network failure, open circuit, or a redirect to a host that is not allowed.</item>
/// <item><c>parse_error</c>: the response's format or units no longer match the mapping. The whole batch is discarded.</item>
/// </list>
/// </summary>
public sealed record SourceFetchResult(
    string Status,
    IReadOnlyList<SourceObservation> Observations,
    int NullsSkipped,
    string? Error)
{
    public static SourceFetchResult Ok(IReadOnlyList<SourceObservation> observations, int nullsSkipped)
        => new(PollStatuses.Ok, observations, nullsSkipped, null);

    public static SourceFetchResult NoNewData() => new(PollStatuses.NoNewData, [], 0, null);

    public static SourceFetchResult SourceError(string error) => new(PollStatuses.SourceError, [], 0, error);

    public static SourceFetchResult ParseError(string error) => new(PollStatuses.ParseError, [], 0, error);
}

/// <summary>One adapter per source (ERDDAP, ECCC SWOB).</summary>
public interface IObservationSource
{
    /// <summary>The <c>sources.code</c> this adapter serves.</summary>
    string SourceCode { get; }

    /// <summary>
    /// Fetches every observation at or after <paramref name="since"/>. Never throws for source or
    /// format problems (they come back as a status); throws only when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    Task<SourceFetchResult> FetchSinceAsync(StationDescriptor station, DateTimeOffset since, CancellationToken cancellationToken);
}

/// <summary>Thrown inside an adapter when a response does not match the expected format or units.</summary>
internal sealed class SourceFormatException(string message) : Exception(message);
