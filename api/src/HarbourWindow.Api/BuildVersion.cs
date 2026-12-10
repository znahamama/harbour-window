namespace HarbourWindow.Api;

/// <summary>
/// Sends the commit the running image was built from as <c>X-Harbour-Window-Build</c> on every response.
/// deploy-api.yml builds the image with <c>--build-arg BUILD_VERSION=&lt;12-character SHA&gt;</c>, which the
/// Dockerfile turns into <c>Build__Version</c>. The smoke test waits for this header to show the commit it
/// tests, so it never runs against a half-deployed API (docs/decisions/0012-ci-cd.md). Without a version
/// (local runs, tests) no header is sent.
/// </summary>
public static class BuildVersion
{
    public const string HeaderName = "X-Harbour-Window-Build";
    public const string ConfigurationKey = "Build:Version";

    public static IApplicationBuilder UseBuildVersionHeader(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var version = app.ApplicationServices.GetRequiredService<IConfiguration>()[ConfigurationKey];
        if (string.IsNullOrWhiteSpace(version))
        {
            return app;
        }

        // OnStarting, not a header set up front: the exception handler clears headers before writing its problem.
        return app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[HeaderName] = version;
                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}
