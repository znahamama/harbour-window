using System.Net;
using HarbourWindow.Api;
using HarbourWindow.IntegrationTests.Ingestion;
using HarbourWindow.IntegrationTests.V1;

namespace HarbourWindow.IntegrationTests;

/// <summary>The container's --healthcheck mode must agree with /health at every stage.</summary>
public sealed class HealthCheckTests
{
    [Fact]
    public async Task The_healthcheck_exits_1_while_the_cache_warms_and_0_once_it_has()
    {
        var ct = TestContext.Current.CancellationToken;
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();

        using (var health = await client.GetAsync(new Uri("/health", UriKind.Relative), ct))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        }

        Assert.Equal(1, await HealthCheckCommand.CheckAsync(client));

        factory.Seed();

        using (var health = await client.GetAsync(new Uri("/health", UriKind.Relative), ct))
        {
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        }

        Assert.Equal(0, await HealthCheckCommand.CheckAsync(client));
    }

    [Fact]
    public async Task The_healthcheck_exits_1_when_nothing_answers()
    {
        using var client = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{IngestionHarness.FreePort()}"), Timeout = TimeSpan.FromSeconds(3) };

        Assert.Equal(1, await HealthCheckCommand.CheckAsync(client));
    }
}
