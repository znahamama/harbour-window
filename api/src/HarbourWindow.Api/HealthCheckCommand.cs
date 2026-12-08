namespace HarbourWindow.Api;

/// <summary>
/// The <c>--healthcheck</c> mode: calls the running process's own <c>/health</c> endpoint on loopback.
/// Exit code 0 means healthy; anything else is unhealthy.
/// </summary>
internal static class HealthCheckCommand
{
    public const string Flag = "--healthcheck";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public static async Task<int> RunAsync()
    {
        var port = FirstHttpPort(Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS")) ?? 8080;
        using var client = new HttpClient { Timeout = Timeout };
        try
        {
            using var response = await client.GetAsync(new Uri($"http://127.0.0.1:{port}/health"));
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
