using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Timeout;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>HTTP settings shared by the source adapters. Configuration section <c>Sources</c>.</summary>
public sealed class SourceHttpOptions
{
    public const string SectionName = "Sources";

    public Uri ErddapBaseUrl { get; set; } = new("https://www.smartatlantic.ca/erddap/");

    public Uri EcccBaseUrl { get; set; } = new("https://api.weather.gc.ca/");

    /// <summary>
    /// Contact added to the User-Agent (for example <c>mailto:someone@example.com</c>) so a source's
    /// operators can reach whoever runs the poller. Set it in the deployment's configuration, not in the repo.
    /// </summary>
    public string? Contact { get; set; }

    /// <summary>Total time for one request, all attempts and retry delays included.</summary>
    public TimeSpan TotalBudget { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Time for a single attempt.</summary>
    public TimeSpan AttemptTimeout { get; set; } = TimeSpan.FromSeconds(8);

    /// <summary>Base delay before a retry; exponential with jitter.</summary>
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Retries after the first attempt, on timeouts, 5xx and network failures only.</summary>
    public int MaxRetries { get; set; } = 2;

    /// <summary>How long a source's circuit stays open: shorter than one 15-minute poll cycle.</summary>
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromMinutes(5);
}

public static class SourceRegistration
{
    public const string UserAgentProduct = "HarbourWindow";

    /// <summary>
    /// The only host an ERDDAP redirect may lead to. CIOOS Atlantic answers the buoy datasets with a
    /// 302 to SmartAtlantic's server; any other redirect target fails the request as source_error.
    /// </summary>
    public const string ErddapRedirectHost = "www.smartatlantic.ca";

    /// <summary>The only host an ECCC redirect may lead to.</summary>
    public const string EcccRedirectHost = "api.weather.gc.ca";

    /// <summary>
    /// Registers both adapters, each with its own typed <see cref="HttpClient"/> and therefore its own
    /// resilience pipeline and circuit breaker, so a dead ERDDAP server never fails ECCC fetches.
    /// </summary>
    public static IServiceCollection AddObservationSources(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SourceHttpOptions>().Bind(configuration.GetSection(SourceHttpOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);

        AddSourceClient<ErddapSource>(services, o => o.ErddapBaseUrl, ErddapRedirectHost);
        AddSourceClient<EcccSwobSource>(services, o => o.EcccBaseUrl, EcccRedirectHost);

        services.AddTransient<IObservationSource>(sp => sp.GetRequiredService<ErddapSource>());
        services.AddTransient<IObservationSource>(sp => sp.GetRequiredService<EcccSwobSource>());
        return services;
    }

    private static void AddSourceClient<TSource>(IServiceCollection services, Func<SourceHttpOptions, Uri> baseUrl, string redirectHost)
        where TSource : class
    {
        var http = services.AddHttpClient<TSource>((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<SourceHttpOptions>>().Value;
                client.BaseAddress = baseUrl(options);
                // The resilience pipeline owns timing; this only has to outlast it.
                client.Timeout = Timeout.InfiniteTimeSpan;
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(UserAgentProduct, "1.0"));
                if (!string.IsNullOrWhiteSpace(options.Contact))
                {
                    client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue($"(+{options.Contact.Trim()})"));
                }
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                // Redirects are followed only by RedirectPolicyHandler, and only to the source's allowed host.
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.All,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            });

        // Handlers run outer to inner in the order added: resilience first, then the redirect policy,
        // so a followed redirect counts against the same budget and the same circuit.
        http.AddStandardResilienceHandler()
            .Configure((resilience, sp) => ConfigureResilience(resilience, sp.GetRequiredService<IOptions<SourceHttpOptions>>().Value));
        http.AddHttpMessageHandler(() => new RedirectPolicyHandler(
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { redirectHost }));
    }

    internal static void ConfigureResilience(HttpStandardResilienceOptions resilience, SourceHttpOptions options)
    {
        resilience.TotalRequestTimeout.Timeout = options.TotalBudget;
        resilience.AttemptTimeout.Timeout = options.AttemptTimeout;

        resilience.Retry.MaxRetryAttempts = options.MaxRetries;
        resilience.Retry.UseJitter = true;
        resilience.Retry.BackoffType = DelayBackoffType.Exponential;
        resilience.Retry.Delay = options.RetryBaseDelay;
        resilience.Retry.ShouldHandle = args => ValueTask.FromResult(IsTimeoutOr5xx(args.Outcome));

        // Polls are 15 minutes apart, so the breaker only matters within one cycle: once a source has
        // failed three attempts in a row (one fetch and its retries), the next station on the same source
        // fails fast instead of spending another 20 seconds. It closes again before the next cycle.
        resilience.CircuitBreaker.ShouldHandle = args => ValueTask.FromResult(IsTimeoutOr5xx(args.Outcome));
        resilience.CircuitBreaker.MinimumThroughput = 3;
        resilience.CircuitBreaker.FailureRatio = 0.5;
        resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(Math.Max(60, options.AttemptTimeout.TotalSeconds * 2));
        resilience.CircuitBreaker.BreakDuration = options.BreakDuration;
    }

    /// <summary>
    /// Timeouts, 5xx and network failures. Not 4xx: ERDDAP's "no matching results" is a 404 and must never
    /// count as a failure. Not 429: a source asking us to slow down gets no immediate retry.
    /// </summary>
    private static bool IsTimeoutOr5xx(Outcome<HttpResponseMessage> outcome) => outcome switch
    {
        { Exception: TimeoutRejectedException or HttpRequestException } => true,
        { Result: { } response } => (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout,
        _ => false,
    };
}
