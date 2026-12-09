using HarbourWindow.Api.Cache;
using HarbourWindow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Net.Http.Headers;

namespace HarbourWindow.Api.V1;

/// <summary>
/// The six read-only <c>/v1</c> endpoints. Every handler reads one <see cref="CacheSnapshot"/> and nothing
/// else: no handler may resolve the database context (an integration test counts connections).
/// </summary>
public static class V1Endpoints
{
    /// <summary><c>Link: &lt;/v1/sources&gt;; rel="license"</c>, on every /v1 response, errors included.</summary>
    public const string LicenceLink = "</v1/sources>; rel=\"license\"";

    private const string ShortCache = "public, max-age=60";
    private const string LongCache = "public, max-age=86400";
    private const string DocsCache = "public, max-age=300";

    /// <summary>An /observations range ending this long ago can no longer change: the overlap window is 2 hours.</summary>
    private static readonly TimeSpan SettledAfter = TimeSpan.FromHours(3);

    public static RouteGroupBuilder MapV1(this IEndpointRouteBuilder app)
    {
        var v1 = app.MapGroup("/v1").WithTags("v1");

        v1.MapGet("/stations", ListStations)
            .WithName("ListStations")
            .WithSummary("All active stations, with freshness")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        v1.MapGet("/stations/{code}", GetStation)
            .WithName("GetStation")
            .WithSummary("One station and the variables it reports")
            .WithDescription("Direction variables (unit deg) carry `direction`: `from` or `to`, exactly as the source labels them. Values are never converted.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        v1.MapGet("/stations/{code}/latest", GetLatest)
            .WithName("GetLatest")
            .WithSummary("The newest value of each variable")
            .WithDescription("Each value has its own observedAt: variables at one station can stop independently.")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        v1.MapGet("/stations/{code}/observations", GetObservations)
            .WithName("GetObservations")
            .WithSummary("One variable's time series within the last 31 days, oldest first")
            .WithDescription(
                "`from` and `to` are RFC 3339 whole UTC hours; `from` is inclusive, `to` exclusive. Defaults: `to` = now, " +
                "`from` = `to` − 7 days. `limit` 1–5000, default 2000. Keyset-paginated: pass `nextCursor` back as `cursor` " +
                "with the same station, variable and range; it is null on the last page. Missing intervals are absent, not filled.")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        v1.MapGet("/variables", ListVariables)
            .WithName("ListVariables")
            .WithSummary("Every canonical variable, with its SI unit")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        v1.MapGet("/sources", ListSources)
            .WithName("ListSources")
            .WithSummary("Data sources, licences and attribution, plus station-specific notices")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return v1;
    }

    /// <summary><c>/health</c>: 200 once the cache has warmed, 503 before. Never opens a database connection.</summary>
    public static void MapHealth(this IEndpointRouteBuilder app)
        => app.MapGet("/health", Results<Ok<HealthResponse>, JsonHttpResult<HealthResponse>> (StationCache cache) =>
                cache.Current is { } snapshot
                    ? TypedResults.Ok(new HealthResponse("ok", snapshot.BuiltAt.UtcDateTime))
                    : TypedResults.Json(new HealthResponse("warming", null), statusCode: StatusCodes.Status503ServiceUnavailable))
            .WithName("Health")
            .WithSummary("Process up and cache warmed (200), or still warming (503)")
            .ExcludeFromDescription();

    /// <summary>The public documentation paths: Scalar's page and assets, and the OpenAPI document.</summary>
    public static bool IsDocsPath(PathString path)
        => path.StartsWithSegments("/docs", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/openapi", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <c>Cache-Control: public, max-age=300</c> on successful /docs and /openapi responses, replacing Scalar's
    /// <c>no-cache</c>, so CloudFront serves the 4.8 MB scalar.js from its cache. Errors are never made cacheable.
    /// </summary>
    public static IApplicationBuilder UseDocsCaching(this IApplicationBuilder app)
        => app.Use((context, next) =>
        {
            if (IsDocsPath(context.Request.Path))
            {
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode < 400)
                    {
                        context.Response.Headers.CacheControl = DocsCache;
                    }

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });

    /// <summary>Adds the licence link to every /v1 response, including errors written after an exception.</summary>
    public static IApplicationBuilder UseLicenceLink(this IApplicationBuilder app)
        => app.Use((context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/v1", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.OnStarting(() =>
                {
                    context.Response.Headers[HeaderNames.Link] = LicenceLink;
                    return Task.CompletedTask;
                });
            }

            return next(context);
        });

    internal static Results<Ok<StationList>, ProblemHttpResult> ListStations(StationCache cache, TimeProvider time, HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        var now = time.GetUtcNow();
        context.Response.Headers.CacheControl = ShortCache;
        return TypedResults.Ok(new StationList(
            snapshot.Stations.Values
                .OrderBy(s => s.Station.Id)
                .Select(s => new StationSummary(
                    s.Station.Code, s.Station.Name, s.Station.Kind, s.Station.Latitude, s.Station.Longitude,
                    s.Station.TimeZone, s.Station.SourceCode, s.Station.Notice, ToFreshness(s, now)))
                .ToList()));
    }

    internal static Results<Ok<StationDetail>, ProblemHttpResult> GetStation(string code, StationCache cache, TimeProvider time, HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        if (!snapshot.Stations.TryGetValue(code, out var s))
        {
            return UnknownStation(code);
        }

        context.Response.Headers.CacheControl = ShortCache;
        var c = s.Station;
        return TypedResults.Ok(new StationDetail(
            c.Code, c.Name, c.Kind, c.Latitude, c.Longitude, c.TimeZone, c.SourceCode,
            (long)c.ExpectedInterval.TotalSeconds,
            c.Variables.Select(v => new StationVariable(v.Code, v.Name, v.Unit, v.DirectionConvention)).ToList(),
            c.Notice,
            ToFreshness(s, time.GetUtcNow())));
    }

    internal static Results<Ok<LatestResponse>, ProblemHttpResult> GetLatest(string code, StationCache cache, TimeProvider time, HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        if (!snapshot.Stations.TryGetValue(code, out var s))
        {
            return UnknownStation(code);
        }

        context.Response.Headers.CacheControl = ShortCache;
        var values = s.Station.Variables
            .Select(v => s.Variables[v.Code])
            .Where(series => series.Latest is not null)
            .Select(series => new LatestValue(
                series.Variable.Code, series.Variable.Unit, series.Variable.DirectionConvention,
                series.Latest!.Value.V, series.Latest.Value.T.UtcDateTime))
            .ToList();
        return TypedResults.Ok(new LatestResponse(s.Station.Code, ToSource(s.Station), ToFreshness(s, time.GetUtcNow()), values));
    }

    internal static Results<Ok<ObservationsResponse>, ProblemHttpResult, ValidationProblem> GetObservations(
        string code,
        string? variable,
        string? from,
        string? to,
        string? limit,
        string? cursor,
        StationCache cache,
        TimeProvider time,
        CursorSigner signer,
        HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        if (!snapshot.Stations.TryGetValue(code, out var s))
        {
            return UnknownStation(code);
        }

        var now = time.GetUtcNow();
        if (!ObservationQueryRules.TryValidate(s, new ObservationParameters(variable, from, to, limit, cursor), now, signer, out var query, out var errors))
        {
            return TypedResults.ValidationProblem(errors!.Errors, errors.Detail, title: errors.Title, type: errors.Type);
        }

        var (items, next) = ObservationQueryRules.Page(query!, s.Station.Code, signer);
        context.Response.Headers.CacheControl = query!.To <= now - SettledAfter ? LongCache : ShortCache;
        var v = query.Series.Variable;
        return TypedResults.Ok(new ObservationsResponse(
            s.Station.Code,
            new SeriesVariable(v.Code, v.Unit, v.DirectionConvention),
            ToSource(s.Station),
            query.From.UtcDateTime,
            query.To.UtcDateTime,
            items.Select(p => new ObservationPoint(p.T.UtcDateTime, p.V)).ToList(),
            next));
    }

    internal static Results<Ok<VariableList>, ProblemHttpResult> ListVariables(StationCache cache, HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        context.Response.Headers.CacheControl = ShortCache;
        return TypedResults.Ok(new VariableList(
            snapshot.Reference.Variables.Select(v => new VariableInfo(v.Code, v.Name, v.Unit, v.Description)).ToList()));
    }

    internal static Results<Ok<SourceList>, ProblemHttpResult> ListSources(StationCache cache, HttpContext context)
    {
        if (cache.Current is not { } snapshot)
        {
            return WarmingUp();
        }

        context.Response.Headers.CacheControl = ShortCache;
        return TypedResults.Ok(new SourceList(
            snapshot.Reference.Sources.Select(s => new SourceInfo(s.Code, s.Name, s.LicenceName, s.LicenceUrl, s.Attribution)).ToList(),
            snapshot.Stations.Values
                .Where(s => s.Station.Notice is not null)
                .OrderBy(s => s.Station.Id)
                .Select(s => new StationNotice(s.Station.Code, s.Station.Notice!))
                .ToList()));
    }

    private static Freshness ToFreshness(StationSnapshot s, DateTimeOffset now)
    {
        var f = s.Freshness(now);
        return new Freshness(
            f.Status.ToString().ToLowerInvariant(),
            s.LastObservationAt?.UtcDateTime,
            f.Age is { } age ? (long)age.TotalSeconds : null,
            (long)s.Station.StaleAfter.TotalSeconds,
            s.LastPoll?.At.UtcDateTime,
            s.LastPoll?.Status);
    }

    private static DataSource ToSource(CatalogStation station)
        => new(station.Attribution, station.LicenceName, station.LicenceUrl, station.Notice);

    private static ProblemHttpResult UnknownStation(string code)
        => TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Unknown station",
            detail: $"There is no active station '{code}'. See /v1/stations.",
            type: ProblemTypes.UnknownStation);

    private static ProblemHttpResult WarmingUp()
        => TypedResults.Problem(
            statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Warming up",
            detail: "The service has just started and is loading data. Try again in a minute.",
            type: ProblemTypes.WarmingUp);
}
