using HarbourWindow.Api;
using HarbourWindow.Api.Ingestion;
using HarbourWindow.Api.V1;
using Microsoft.OpenApi;
using Scalar.AspNetCore;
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

// RFC 9457 problem details for every error. The framework adds traceId (the W3C trace id); this adds the
// request path as instance.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Instance ??= context.HttpContext.Request.Path);
builder.Services.Configure<OriginVerifyOptions>(builder.Configuration.GetSection(OriginVerifyOptions.SectionName));

// The web defaults read numbers from JSON strings too, which makes the OpenAPI document type every number
// as "number | string". The API reads no JSON bodies and always writes numbers, so strict handling only
// tightens the contract that the web client is generated from.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.Strict);

// The worker's database (ConnectionStrings:Default, Neon's direct endpoint). Read lazily: registering it
// opens no connection, and no request path resolves it, because reads are served from memory.
builder.Services.AddHarbourWindowDatabase();

// Source adapters (ERDDAP, ECCC SWOB): typed HttpClients with a 20-second budget per request. Registering
// them makes no request; the ingestion worker (task 6) calls them.
builder.Services.AddObservationSources(builder.Configuration);

// The in-memory read path (every /v1 read is served from the cache, never from Postgres) and the worker that fills it.
builder.Services.AddIngestion();

// Signs /observations cursors with a key that survives deploys (ADR 0008).
builder.Services.AddSingleton(provider => CursorSigner.FromConfiguration(provider.GetRequiredService<IConfiguration>()));

builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info = new OpenApiInfo
    {
        Title = "Harbour Window API",
        Version = "v1",
        Description = ApiDescription.Text,
    };

    // Relative: examples and "Test Request" resolve against whatever origin serves /docs (CloudFront).
    // Generated from the request, the server would be API Gateway's execute-api host, which answers 403.
    document.Servers = [new OpenApiServer { Url = "/" }];
    return Task.CompletedTask;
}));

var app = builder.Build();

app.UseBuildVersionHeader();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseLicenceLink();
app.UseDocsCaching();
app.UseMiddleware<OriginVerifyMiddleware>();

// /docs and /openapi/v1.json are public through CloudFront, like /v1; /health stays internal.
app.MapHealth();
app.MapOpenApi();
app.MapScalarApiReference("/docs", options => options
    .WithTitle("Harbour Window API")
    .DisableAgent()
    .DisableMcp()
    .DisableTelemetry()
    .HideDeveloperTools());
app.MapV1();

await app.RunAsync();
return 0;
