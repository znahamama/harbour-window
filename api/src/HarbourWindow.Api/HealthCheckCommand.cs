namespace HarbourWindow.Api;

/// <summary>
/// The <c>--healthcheck</c> mode: calls the running process's own <c>/health</c> endpoint on loopback.
/// Exit code 0 means healthy: the process is up and the cache has warmed at least once, exactly when
/// <c>/health</c> answers 200. Anything else (503 while warming, no answer, a timeout) is 1. Ingestion
/// recency never counts, so a source outage cannot make ECS restart a healthy task.
/// </summary>
internal static class HealthCheckCommand
{
    public const string Flag = "--healthcheck";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public static async Task<int> RunAsync()
    {
        var port = FirstHttpPort(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")) ?? 8080;
        using var client = new HttpClient { Timeout = Timeout, BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        return await CheckAsync(client);
    }

    /// <summary>The check itself, against any client whose base address is the app.</summary>
    internal static async Task<int> CheckAsync(HttpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        try
        {
            using var response = await client.GetAsync(new Uri("/health", UriKind.Relative));
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException)
        {
            return 1;
        }
        catch (TaskCanceledException)
        {
            return 1;
        }
    }

    internal static int? FirstHttpPort(string? httpPorts)
    {
        if (string.IsNullOrWhiteSpace(httpPorts))
        {
            return null;
        }

        var first = httpPorts.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)[0];
        return int.TryParse(first, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var port)
            && port is > 0 and <= 65535
            ? port
            : null;
    }
}
