using HarbourWindow.Api;
using HarbourWindow.Api.Ingestion;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;

// The ECS container health check runs `dotnet HarbourWindow.Api.dll --healthcheck`:
// the runtime image has no curl, so the app checks itself and exits 0 or 1.
if (args.Contains(HealthCheckCommand.Flag, StringComparer.Ordinal))
{
    return await HealthCheckCommand.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.UseUtcTimestamp = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
});

builder.Services.AddProblemDetails();
builder.Services.Configure<OriginVerifyOptions>(builder.Configuration.GetSection(OriginVerifyOptions.SectionName));

// The worker's database (ConnectionStrings:Default, Neon's direct endpoint). Read lazily: registering it
// opens no connection, and no request path resolves it, because reads are served from memory.
builder.Services.AddHarbourWindowDatabase();

// Source adapters (ERDDAP, ECCC SWOB): typed HttpClients with a 20-second budget per request. Registering
// them makes no request; the ingestion worker (task 6) calls them.
builder.Services.AddObservationSources(builder.Configuration);

// The in-memory read path (every /v1 read is served from the cache, never from Postgres) and the worker that fills it.
builder.Services.AddIngestion();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseMiddleware<OriginVerifyMiddleware>();

// Process up. Never opens a database connection. Not routed through API Gateway (only /v1/* is).
app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("ok")));

var v1 = app.MapGroup("/v1");

// Infrastructure spike endpoint: proves the CloudFront → API Gateway → VPC link → Cloud Map → Fargate path
// and that the origin-verify header arrives (the middleware has already checked it by the time this runs).
// Cacheable for 60 seconds so the spike can show CloudFront's custom /v1 cache policy honouring Cache-Control
// (a second request within a minute is "Hit from cloudfront"; see docs/decisions/0002-cloudfront-edge.md).
v1.MapGet("/hello", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "public, max-age=60";
    return TypedResults.Ok(new HelloResponse(
        Message: "Hello from Harbour Window",
        ServerTimeUtc: DateTimeOffset.UtcNow,
        Host: Environment.MachineName,
        ForwardedFor: context.Request.Headers["X-Forwarded-For"].ToString(),
        Via: context.Request.Headers.Via.ToString()));
});

await app.RunAsync();
return 0;
