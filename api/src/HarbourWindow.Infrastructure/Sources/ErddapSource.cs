using System.Net;
using System.Text;
using System.Text.Json;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>
/// SmartAtlantic's ERDDAP server (tabledap, <c>.json</c>). One request per 7-day page:
/// <c>tabledap/{dataset}.json?time,{fields}&amp;time&gt;={from}&amp;time&lt;{to}&amp;orderBy("time")</c>,
/// with no upper bound on the last page. Units are checked against <c>columnUnits</c>.
/// Values are returned in the source's units and conventions. The datasets' <c>long_name</c> and
/// <c>standard_name</c> labels are never read, so a corrected label cannot fail a poll (ADR 0006).
/// </summary>
internal sealed class ErddapSource(HttpClient http, TimeProvider time) : IObservationSource
{
    public const string Code = "smartatlantic-erddap";

    public static readonly TimeSpan PageLength = TimeSpan.FromDays(7);

    /// <summary>ERDDAP answers an empty result with HTTP 404 and this text. Any other 404 is an error.</summary>
    public const string NoMatchingResults = "Your query produced no matching results";

    private const string TimeColumn = "time";
    private const string TimeUnit = "UTC";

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

    internal static string BuildQuery(StationDescriptor station, DateTimeOffset from, DateTimeOffset? to)
    {
        var query = new StringBuilder()
            .Append("tabledap/").Append(Uri.EscapeDataString(station.ExternalId)).Append(".json?")
            .Append(TimeColumn);
        foreach (var field in station.Fields)
        {
            query.Append(',').Append(Uri.EscapeDataString(field.SourceField));
        }

        query.Append("&time%3E=").Append(SourceFetch.FormatUtc(from));
        if (to is { } end)
        {
            query.Append("&time%3C").Append(SourceFetch.FormatUtc(end));
        }

        return query.Append("&orderBy(%22time%22)").ToString();
    }

    private async Task<SourceFetchResult> FetchPagesAsync(StationDescriptor station, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var observations = new List<SourceObservation>();
        var nulls = 0;

        for (var from = since; ; from += PageLength)
        {
            var to = from + PageLength;
            var lastPage = to >= now;

            using var response = await http.GetAsync(BuildQuery(station, from, lastPage ? null : to), cancellationToken)
                .ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotFound && body.Contains(NoMatchingResults, StringComparison.Ordinal))
            {
                // An empty page: the buoy sent nothing in this window. Not an error, and never retried.
            }
            else if (!response.IsSuccessStatusCode)
            {
                return SourceFetchResult.SourceError($"HTTP {(int)response.StatusCode}: {SourceFetch.Truncate(body)}");
            }
            else
            {
                nulls += Parse(body, station, observations);
            }

            if (lastPage)
            {
                break;
            }
        }

        return observations.Count == 0 && nulls == 0
            ? SourceFetchResult.NoNewData()
            : SourceFetchResult.Ok(observations, nulls);
    }

    /// <summary>Parses one page into <paramref name="into"/>; returns the number of null values skipped.</summary>
    internal static int Parse(string json, StationDescriptor station, List<SourceObservation> into)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("table", out var table)
            || !table.TryGetProperty("columnNames", out var namesElement)
            || !table.TryGetProperty("columnUnits", out var unitsElement)
            || !table.TryGetProperty("rows", out var rows))
        {
            throw new SourceFormatException("Response has no table with columnNames, columnUnits and rows.");
        }

        var names = namesElement.EnumerateArray().Select(e => e.GetString()).ToList();
        var units = unitsElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : null).ToList();
        if (names.Count != units.Count)
        {
            throw new SourceFormatException("columnNames and columnUnits differ in length.");
        }

        var timeIndex = ColumnIndex(names, TimeColumn);
        if (units[timeIndex] != TimeUnit)
        {
            throw new SourceFormatException($"Column '{TimeColumn}' has unit '{units[timeIndex]}', expected '{TimeUnit}'.");
        }

        var columns = station.Fields.Select(field =>
        {
            var index = ColumnIndex(names, field.SourceField);
            if (!string.Equals(units[index], field.SourceUnit, StringComparison.Ordinal))
            {
                throw new SourceFormatException(
                    $"Unit mismatch at {station.Code}: '{field.SourceField}' is '{units[index]}', the mapping says '{field.SourceUnit}'.");
            }

            return (Field: field, Index: index);
        }).ToList();

        var nulls = 0;
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() != names.Count)
            {
                throw new SourceFormatException("A row does not have one value per column.");
            }

            var observedAt = SourceFetch.ParseUtc(row[timeIndex].GetString(), "ERDDAP time");
            foreach (var (field, index) in columns)
            {
                var cell = row[index];
                switch (cell.ValueKind)
                {
                    case JsonValueKind.Null:
                        nulls++;
                        break;
                    case JsonValueKind.Number:
                        into.Add(new SourceObservation(field.VariableId, observedAt, cell.GetDouble()));
                        break;
                    default:
                        throw new SourceFormatException($"'{field.SourceField}' holds {cell.ValueKind}, not a number.");
                }
            }
        }

        return nulls;
    }

    private static int ColumnIndex(List<string?> names, string column)
    {
        var index = names.IndexOf(column);
        return index >= 0 ? index : throw new SourceFormatException($"Column '{column}' is missing from the response.");
    }
}
