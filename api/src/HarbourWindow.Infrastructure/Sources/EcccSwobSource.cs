using System.Text;
using System.Text.Json;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>
/// ECCC's real-time surface weather observations (SWOB) through the MSC GeoMet OGC API:
/// <c>collections/swob-realtime/items?f=json&amp;url={station}&amp;datetime={since}/..&amp;sortby=date_tm-value</c>,
/// paged with <c>limit</c>/<c>offset</c>. Every value's <c>-uom</c> field is checked against the mapping.
/// </summary>
internal sealed class EcccSwobSource(HttpClient http) : IObservationSource
{
    public const string Code = "eccc-swob";

    public const int PageSize = 500;

    /// <summary>swob-realtime keeps about 30 days: at most a few thousand reports per station.</summary>
    public const int MaxPages = 20;

    public string SourceCode => Code;

    public Task<SourceFetchResult> FetchSinceAsync(StationDescriptor station, DateTimeOffset since, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(station);
        if (station.SourceCode != Code)
        {
            throw new ArgumentException($"Station {station.Code} belongs to {station.SourceCode}, not {Code}.", nameof(station));
        }

        return SourceFetch.GuardAsync(() => FetchPagesAsync(station, since.ToUniversalTime(), cancellationToken), cancellationToken);
    }

    internal static string BuildQuery(StationDescriptor station, DateTimeOffset since, int offset)
        => new StringBuilder("collections/swob-realtime/items?f=json&url=")
            .Append(Uri.EscapeDataString(station.ExternalId))
            .Append("&datetime=").Append(SourceFetch.FormatUtc(since)).Append("/..")
            .Append("&sortby=date_tm-value")
            .Append("&limit=").Append(PageSize)
            .Append("&offset=").Append(offset)
            .ToString();

    private async Task<SourceFetchResult> FetchPagesAsync(StationDescriptor station, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var reports = new List<Report>();
        for (var page = 0; page < MaxPages; page++)
        {
            using var response = await http.GetAsync(BuildQuery(station, since, page * PageSize), cancellationToken)
                .ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return SourceFetchResult.SourceError($"HTTP {(int)response.StatusCode}: {SourceFetch.Truncate(body)}");
            }

            var returned = ParseReports(body, station, reports);
            if (returned < PageSize)
            {
                break;
            }
        }

        return reports.Count == 0 ? SourceFetchResult.NoNewData() : ToResult(reports, station);
    }

    /// <summary>
    /// One SWOB report. A station can send an original and corrections (<c>cor-value</c> CCA, CCB…)
    /// with the same observation time; the one processed last wins.
    /// </summary>
    internal sealed record Report(string Id, DateTimeOffset ObservedAt, DateTimeOffset ProcessedAt, IReadOnlyDictionary<short, double?> Values);

    /// <summary>Parses one page of features into <paramref name="into"/>; returns how many features the page held.</summary>
    internal static int ParseReports(string json, StationDescriptor station, List<Report> into)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
        {
            throw new SourceFormatException("Response has no features array.");
        }

        var stationMarker = $"-{station.ExternalId}-";
        foreach (var feature in features.EnumerateArray())
        {
            if (!feature.TryGetProperty("properties", out var properties))
            {
                throw new SourceFormatException("A feature has no properties.");
            }

            var id = String(properties, "id");
            if (!id.Contains(stationMarker, StringComparison.Ordinal))
            {
                throw new SourceFormatException($"Report '{id}' is not from station {station.ExternalId}.");
            }

            var values = new Dictionary<short, double?>();
            foreach (var field in station.Fields)
            {
                if (!properties.TryGetProperty(field.SourceField, out var value))
                {
                    continue; // Not in this report; checked across the whole batch in ToResult.
                }

                var unit = properties.TryGetProperty(field.SourceField + "-uom", out var uom) && uom.ValueKind == JsonValueKind.String
                    ? uom.GetString()
                    : null;
                if (!string.Equals(unit, field.SourceUnit, StringComparison.Ordinal))
                {
                    throw new SourceFormatException(
                        $"Unit mismatch at {station.Code}: '{field.SourceField}' is '{unit}', the mapping says '{field.SourceUnit}'.");
                }

                values[field.VariableId] = value.ValueKind switch
                {
                    JsonValueKind.Null => null,
                    JsonValueKind.Number => value.GetDouble(),
                    _ => throw new SourceFormatException($"'{field.SourceField}' holds {value.ValueKind}, not a number."),
                };
            }

            into.Add(new Report(
                id,
                SourceFetch.ParseUtc(String(properties, "date_tm-value"), "date_tm-value"),
                SourceFetch.ParseUtc(String(properties, "processed_date_tm"), "processed_date_tm"),
                values));
        }

        return features.GetArrayLength();
    }

    /// <summary>
    /// Keeps one report per observation time (latest <c>processed_date_tm</c>, then highest id), so the
    /// upsert never sees one key twice. A mapped field that no report in the batch carries means the
    /// format changed, and fails the batch.
    /// </summary>
    internal static SourceFetchResult ToResult(IReadOnlyCollection<Report> reports, StationDescriptor station)
    {
        foreach (var field in station.Fields)
        {
            if (!reports.Any(r => r.Values.ContainsKey(field.VariableId)))
            {
                return SourceFetchResult.ParseError(
                    $"'{field.SourceField}' is missing from all {reports.Count} reports from {station.Code}.");
            }
        }

        var latest = reports
            .GroupBy(r => r.ObservedAt)
            .Select(g => g.OrderByDescending(r => r.ProcessedAt).ThenByDescending(r => r.Id, StringComparer.Ordinal).First())
            .OrderBy(r => r.ObservedAt);

        var observations = new List<SourceObservation>();
        var nulls = 0;
        foreach (var report in latest)
        {
            foreach (var field in station.Fields)
            {
                if (report.Values.TryGetValue(field.VariableId, out var value) && value is { } number)
                {
                    observations.Add(new SourceObservation(field.VariableId, report.ObservedAt, number));
                }
                else
                {
                    nulls++;
                }
            }
        }

        return SourceFetchResult.Ok(observations, nulls);
    }

    private static string String(JsonElement properties, string name)
        => properties.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new SourceFormatException($"Report has no '{name}'.");
}
