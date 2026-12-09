using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace HarbourWindow.IntegrationTests;

public sealed class OriginVerifyTests : IDisposable
{
    private const string Secret = "test-origin-secret";

    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("OriginVerify:Secret", Secret);
            builder.UseSetting("Ingestion:Enabled", "false");
        });

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Health_does_not_need_the_header()
    {
        using var client = _factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-secret")]
    public async Task V1_without_the_right_header_is_403(string? header)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/hello");
        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Origin-Verify", header);
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(response.Headers.CacheControl?.Public ?? false, "a 403 must never be publicly cacheable");
    }

    [Fact]
    public async Task V1_with_the_right_header_is_200()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/hello");
        request.Headers.Add("X-Origin-Verify", Secret);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.Public);
        Assert.Equal(TimeSpan.FromSeconds(60), response.Headers.CacheControl?.MaxAge);
    }

    [Fact]
    public async Task V1_fails_closed_outside_development_when_no_secret_is_configured()
    {
        using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseEnvironment("Production").UseSetting("Ingestion:Enabled", "false"));
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/v1/hello", UriKind.Relative), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
