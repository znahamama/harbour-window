using System.Globalization;
using System.Text.RegularExpressions;
using HarbourWindow.Api.Cache;

namespace HarbourWindow.Api.V1;

/// <summary>The raw query string of <c>/observations</c>, as received.</summary>
public sealed record ObservationParameters(string? Variable, string? From, string? To, string? Limit, string? Cursor);

/// <summary>A validated <c>/observations</c> request: which series, which range, where to start.</summary>
public sealed record ObservationQuery(VariableSeries Series, DateTimeOffset From, DateTimeOffset To, int Limit, DateTimeOffset? After);

/// <summary>Why a request was rejected: one problem type, and the message for each parameter.</summary>
public sealed record QueryErrors(string Type, string Title, string Detail, IDictionary<string, string[]> Errors);

/// <summary>The <c>/observations</c> rules from the API contract. Pure: the clock and the station come in.</summary>
public static partial class ObservationQueryRules
{
    public const int DefaultLimit = 2000;
    public const int MaxLimit = 5000;
    public static readonly TimeSpan DefaultSpan = TimeSpan.FromDays(7);

    /// <summary>The earliest <c>from</c> allowed: now − 31 days. Reported to clients rounded up to the whole hour.</summary>
    public static DateTimeOffset WindowStart(DateTimeOffset now) => now - CacheSnapshot.Window;

    public static DateTimeOffset CeilingHour(DateTimeOffset t)
    {
        var utc = t.ToUniversalTime();
        var floor = new DateTimeOffset(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerHour), TimeSpan.Zero);
        return floor == utc ? floor : floor.AddHours(1);
    }

    public static bool TryValidate(
        StationSnapshot station,
        ObservationParameters parameters,
        DateTimeOffset now,
        CursorSigner signer,
        out ObservationQuery? query,
        out QueryErrors? errors)
    {
        ArgumentNullException.ThrowIfNull(station);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(signer);
        query = null;
        errors = null;
        var problems = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var type = ProblemTypes.InvalidParameter;
        var title = "Invalid parameter";
        string? detail = null;

        // variable
        VariableSeries? series = null;
        if (string.IsNullOrEmpty(parameters.Variable))
        {
            problems["variable"] = ["Required."];
        }
        else if (!station.Variables.TryGetValue(parameters.Variable, out series))
        {
            problems["variable"] = [$"The station does not report '{parameters.Variable}'. See /v1/stations/{station.Station.Code}."];
        }

        // limit
        var limit = DefaultLimit;
        if (parameters.Limit is not null
            && (!int.TryParse(parameters.Limit, NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit is < 1 or > MaxLimit))
        {
            problems["limit"] = [$"Must be a whole number from 1 to {MaxLimit}."];
        }

        // cursor
        CursorPayload? cursor = null;
        if (parameters.Cursor is not null)
        {
            if (!signer.TryVerify(parameters.Cursor, out cursor))
            {
                problems["cursor"] = ["Not a cursor this API issued, or it was changed."];
                type = ProblemTypes.InvalidCursor;
                title = "Invalid cursor";
            }
        }

        // from / to: explicit values must be whole UTC hours; with a cursor, omitted values come from it.
        var from = ParseHour("from", parameters.From, problems);
        var to = ParseHour("to", parameters.To, problems);
        if (problems.ContainsKey("from") || problems.ContainsKey("to"))
        {
            type = ProblemTypes.InvalidRange;
            title = "Invalid time range";
        }

        if (problems.Count > 0)
        {
            errors = new QueryErrors(type, title, detail ?? "One or more parameters are invalid.", problems);
            return false;
        }

        var windowStart = WindowStart(now);
        var resolvedTo = to ?? cursor?.Until ?? now;
        DateTimeOffset resolvedFrom;
        if (from is not null)
        {
            resolvedFrom = from.Value;
            if (resolvedFrom < windowStart)
            {
                problems["from"] = ["Must be within the last 31 days."];
                detail = $"from {Format(resolvedFrom)} is more than 31 days ago; raw data is available from {Format(CeilingHour(windowStart))}.";
            }
        }
        else if (cursor is not null)
        {
            resolvedFrom = cursor.From;
        }
        else
        {
            // The default never reaches past the window.
            var start = resolvedTo - DefaultSpan;
            resolvedFrom = start < windowStart ? CeilingHour(windowStart) : start;
        }

        if (to is not null && to.Value <= windowStart)
        {
            problems["to"] = ["Must be within the last 31 days."];
        }
        else if (!problems.ContainsKey("from") && resolvedFrom >= resolvedTo)
        {
            problems[from is not null ? "from" : "to"] = ["from must be before to."];
        }

        if (problems.Count > 0)
        {
            errors = new QueryErrors(ProblemTypes.InvalidRange, "Invalid time range", detail ?? "The time range is invalid.", problems);
            return false;
        }

        if (cursor is not null
            && (cursor.S != station.Station.Code || cursor.V != series!.Variable.Code
                || cursor.From != resolvedFrom || cursor.Until != resolvedTo))
        {
            errors = new QueryErrors(
                ProblemTypes.InvalidCursor,
                "Invalid cursor",
                "The cursor belongs to a different station, variable or time range.",
                new Dictionary<string, string[]>(StringComparer.Ordinal) { ["cursor"] = ["Use the cursor with the request that returned it."] });
            return false;
        }

        query = new ObservationQuery(series!, resolvedFrom, resolvedTo, limit, cursor?.After);
        return true;
    }

    /// <summary>The page this query asks for, and the cursor for the next one (null on the last page).</summary>
    public static (Point[] Items, string? NextCursor) Page(ObservationQuery query, string stationCode, CursorSigner signer)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(signer);
        var series = query.Series;
        var page = query.After is { } after
            ? series.PageAfter(after, query.To, query.Limit)
            : series.Range(query.From, query.To);
        if (page.Length > query.Limit)
        {
            page = page[..query.Limit];
        }

        var items = page.ToArray();
        string? next = null;
        if (items.Length == query.Limit && series.PageAfter(items[^1].T, query.To, 1).Length > 0)
        {
            next = signer.Sign(new CursorPayload(
                stationCode, series.Variable.Code, query.From.UtcTicks, query.To.UtcTicks, items[^1].T.UtcTicks));
        }

        return (items, next);
    }

    public static string Format(DateTimeOffset t)
        => t.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ParseHour(string name, string? raw, Dictionary<string, string[]> problems)
    {
        if (raw is null)
        {
            return null;
        }

        if (!Rfc3339().IsMatch(raw)
            || !DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var value))
        {
            problems[name] = ["Must be an RFC 3339 timestamp with a zone, e.g. 2026-12-05T20:00:00Z."];
            return null;
        }

        if (value.UtcTicks % TimeSpan.TicksPerHour != 0)
        {
            problems[name] = ["Must be a whole UTC hour, e.g. 2026-12-05T20:00:00Z."];
            return null;
        }

        return value.ToUniversalTime();
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[Tt]\d{2}:\d{2}:\d{2}(\.\d{1,7})?([Zz]|[+-]\d{2}:\d{2})$", RegexOptions.CultureInvariant)]
    private static partial Regex Rfc3339();
}
