using System.Net;
using HarbourWindow.Api;

namespace HarbourWindow.IntegrationTests;

// The smoke test waits for X-Harbour-Window-Build to show the commit it tests, so every kind of response
// must carry it: data, problems (written after the exception handler clears headers) and the 403.
public sealed class BuildVersionTests : IDisposable
{
    private const string Version = "940dbb04636f";

    private readonly V1.ApiFactory _factory = new(buildVersion: Version);

    public BuildVersionTests() => _factory.Seed();

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("/v1/stations", HttpStatusCode.OK)]
    [InlineData("/v1/stations?build-check=1", HttpStatusCode.OK)]
    [InlineData("/v1/stations/nowhere", HttpStatusCode.NotFound)]
    [InlineData("/v1/stations/holyrood-buoy-2/observations?variable=nope", HttpStatusCode.BadRequest)]
    [InlineData("/health", HttpStatusCode.OK)]
    public async Task Every_response_names_the_build(string path, HttpStatusCode status)
    {
        using var client = _factory.CreateVerifiedClient();
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Equal(Version, Assert.Single(response.Headers.GetValues(BuildVersion.HeaderName)));
    }

    [Fact]
    public async Task Requests_rejected_by_the_origin_check_name_the_build_too()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/v1/stations", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(Version, Assert.Single(response.Headers.GetValues(BuildVersion.HeaderName)));
    }

    [Fact]
    public async Task Without_a_version_there_is_no_header()
    {
        using var factory = new V1.ApiFactory();
        factory.Seed();
        using var client = factory.CreateVerifiedClient();
        using var response = await client.GetAsync(new Uri("/v1/stations", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains(BuildVersion.HeaderName));
    }
}
