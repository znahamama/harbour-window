using System.Diagnostics;
using System.Net;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace HarbourWindow.UnitTests.Sources;

/// <summary>
/// The adapters as the app registers them: typed clients with the resilience pipeline and the redirect
/// policy. Only the socket-level handler is replaced by a stub.
/// </summary>
public sealed class SourcePipelineTests
{
    private static readonly DateTimeOffset Since = DateTimeOffset.UtcNow.AddHours(-2);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Defaults_are_a_20_second_budget_and_two_jittered_retries()
    {
        var options = new SourceHttpOptions();
        var resilience = new HttpStandardResilienceOptions();

        SourceRegistration.ConfigureResilience(resilience, options);

        Assert.Equal(TimeSpan.FromSeconds(20), resilience.TotalRequestTimeout.Timeout);
        Assert.Equal(2, resilience.Retry.MaxRetryAttempts);
        Assert.True(resilience.Retry.UseJitter);
        Assert.True(resilience.AttemptTimeout.Timeout < resilience.TotalRequestTimeout.Timeout);
        Assert.True(resilience.CircuitBreaker.BreakDuration < TimeSpan.FromMinutes(15), "the circuit must close before the next poll");
    }

    [Fact]
    public async Task A_5xx_is_retried_twice_then_reported_as_source_error()
    {
        var stub = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        using var services = Build(stub);

        var result = await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
        Assert.Equal(3, stub.Requests.Count);
    }

    [Fact]
    public async Task The_no_matching_results_404_is_not_retried()
    {
        var stub = new StubHandler(_ => Fixtures.ReadHttp("erddap-holyrood-empty-result.http.txt"));
        using var services = Build(stub);

        var result = await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.NoNewData, result.Status);
        Assert.Single(stub.Requests);
    }

    [Fact]
    public async Task A_hanging_source_is_cut_off_by_the_total_budget_retries_included()
    {
        // Every attempt hangs until cancelled. The total budget must end the whole request, retries and all.
        var stub = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var services = Build(stub, totalBudget: TimeSpan.FromSeconds(1.5), attemptTimeout: TimeSpan.FromMilliseconds(600));
        var clock = Stopwatch.StartNew();

        var result = await services.GetRequiredService<EcccSwobSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
        Assert.Contains("Timed out", result.Error, StringComparison.Ordinal);
        Assert.InRange(clock.Elapsed, TimeSpan.FromSeconds(1.4), TimeSpan.FromSeconds(4));
        Assert.InRange(stub.Requests.Count, 2, 3);
    }

    [Fact]
    public async Task A_redirect_to_www_smartatlantic_ca_is_followed()
    {
        // What CIOOS Atlantic actually does: 302 to SmartAtlantic's own server.
        var stub = new StubHandler(request => request.RequestUri!.Host == "cioosatlantic.ca"
            ? Redirect("https://www.smartatlantic.ca/erddap" + request.RequestUri.PathAndQuery[7..])
            : StubHandler.Json(Fixtures.Read("erddap-SMA_Holyrood_Buoy2-2026-12-08T00-06.json")));
        using var services = Build(stub, erddapBaseUrl: "https://cioosatlantic.ca/erddap/");

        var result = await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.Ok, result.Status);
        Assert.Equal(["cioosatlantic.ca", "www.smartatlantic.ca"], stub.Requests.Select(r => r.RequestUri!.Host));
        Assert.All(stub.Requests, r => Assert.Contains(r.Headers.UserAgent, p => p.Product?.Name == "HarbourWindow"));
    }

    [Theory]
    [InlineData("https://erddap.example.org/erddap/tabledap/x.json")]
    [InlineData("http://www.smartatlantic.ca/erddap/tabledap/x.json")]
    [InlineData("https://smartatlantic.ca.example.net/erddap/tabledap/x.json")]
    public async Task A_redirect_anywhere_else_is_a_source_error_and_is_not_followed_or_retried(string target)
    {
        var stub = new StubHandler(_ => Redirect(target));
        using var services = Build(stub);

        var result = await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
        Assert.Contains("not allowed", result.Error, StringComparison.Ordinal);
        var request = Assert.Single(stub.Requests);
        Assert.Equal("www.smartatlantic.ca", request.RequestUri!.Host);
    }

    [Fact]
    public async Task A_redirect_loop_on_the_allowed_host_stops()
    {
        var stub = new StubHandler(_ => Redirect("https://www.smartatlantic.ca/erddap/again"));
        using var services = Build(stub);

        var result = await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, result.Status);
        Assert.Equal(1 + RedirectPolicyHandler.MaxRedirects, stub.Requests.Count);
    }

    [Fact]
    public async Task The_user_agent_names_the_project_and_the_configured_contact()
    {
        var stub = new StubHandler(_ => Fixtures.ReadHttp("erddap-holyrood-empty-result.http.txt"));
        using var services = Build(stub, contact: "mailto:operator@example.com");

        await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal("HarbourWindow/1.0 (+mailto:operator@example.com)", stub.Requests[0].Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Without_a_contact_the_user_agent_names_only_the_project()
    {
        var stub = new StubHandler(_ => Fixtures.ReadHttp("erddap-holyrood-empty-result.http.txt"));
        using var services = Build(stub);

        await services.GetRequiredService<ErddapSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);

        Assert.Equal("HarbourWindow/1.0", stub.Requests[0].Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Once_a_source_fails_repeatedly_its_next_station_fails_fast_and_other_sources_are_unaffected()
    {
        var stub = new StubHandler(request => request.RequestUri!.Host == "www.smartatlantic.ca"
            ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : StubHandler.Json(Fixtures.Read("eccc-swob-CYYT-latest.json")));
        using var services = Build(stub);
        var erddap = services.GetRequiredService<ErddapSource>();

        var holyrood = await erddap.FetchSinceAsync(SeedStations.ByExternalId("SMA_Holyrood_Buoy2"), Since, Ct);
        var stJohns = await erddap.FetchSinceAsync(SeedStations.ByExternalId("SMA_st_johns"), Since, Ct);
        var cyyt = await services.GetRequiredService<EcccSwobSource>()
            .FetchSinceAsync(SeedStations.ByExternalId("CYYT"), Since, Ct);

        Assert.Equal(PollStatuses.SourceError, holyrood.Status);
        Assert.Equal(PollStatuses.SourceError, stJohns.Status);
        Assert.Contains("Circuit open", stJohns.Error, StringComparison.Ordinal);
        Assert.Equal(3, stub.Requests.Count(r => r.RequestUri!.Host == "www.smartatlantic.ca"));
        Assert.Equal(PollStatuses.Ok, cyyt.Status);
    }

    [Fact]
    public void Both_adapters_are_registered_as_observation_sources()
    {
        using var services = Build(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        var codes = services.GetServices<IObservationSource>().Select(s => s.SourceCode);

        Assert.Equal(
            SeedData.Sources.Select(s => s.Code).Order(),
            codes.Order());
    }

    private static ServiceProvider Build(
        StubHandler stub,
        string? erddapBaseUrl = null,
        string? contact = null,
        TimeSpan? totalBudget = null,
        TimeSpan? attemptTimeout = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Sources:RetryBaseDelay"] = "00:00:00.010",
            ["Sources:Contact"] = contact,
        };
        if (erddapBaseUrl is not null)
        {
            settings["Sources:ErddapBaseUrl"] = erddapBaseUrl;
        }

        if (totalBudget is { } budget)
        {
            settings["Sources:TotalBudget"] = budget.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        }

        if (attemptTimeout is { } attempt)
        {
            settings["Sources:AttemptTimeout"] = attempt.ToString("c", System.Globalization.CultureInfo.InvariantCulture);
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddObservationSources(configuration);
        services.AddHttpClient<ErddapSource>().ConfigurePrimaryHttpMessageHandler(() => stub);
        services.AddHttpClient<EcccSwobSource>().ConfigurePrimaryHttpMessageHandler(() => stub);
        return services.BuildServiceProvider();
    }

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(location);
        return response;
    }
}
