using System.Net;
using System.Text;
using HarbourWindow.Infrastructure.Persistence;
using HarbourWindow.Infrastructure.Sources;

namespace HarbourWindow.UnitTests.Sources;

/// <summary>Recorded responses from api/tests/fixtures, copied next to the test assembly.</summary>
internal static class Fixtures
{
    public static string Read(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    /// <summary>
    /// Reads a raw HTTP fixture (status line, headers, blank line, body), such as ERDDAP's empty-result response.
    /// </summary>
    public static HttpResponseMessage ReadHttp(string name)
    {
        var raw = Read(name).Replace("\r\n", "\n", StringComparison.Ordinal);
        var split = raw.IndexOf("\n\n", StringComparison.Ordinal);
        var head = raw[..split].Split('\n');
        var status = int.Parse(head[0].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        return new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(raw[(split + 2)..], Encoding.UTF8, "text/plain"),
        };
    }
}

/// <summary>Station descriptors built from the real seed data, so the tests check fixtures against the mappings we ship.</summary>
internal static class SeedStations
{
    public static StationDescriptor ByExternalId(string externalId)
    {
        var station = SeedData.Stations.Single(s => s.ExternalId == externalId);
        var source = SeedData.Sources.Single(s => s.Id == station.SourceId);
        var fields = SeedData.StationVariables
            .Where(sv => sv.StationId == station.Id)
            .OrderBy(sv => sv.VariableId)
            .Select(sv => new FieldMapping(sv.VariableId, sv.SourceField, sv.SourceUnit))
            .ToList();
        return new StationDescriptor(station.Id, station.Code, source.Code, station.ExternalId, fields);
    }

    public static StationDescriptor OnlyFields(this StationDescriptor station, params string[] sourceFields)
        => station with { Fields = station.Fields.Where(f => sourceFields.Contains(f.SourceField)).ToList() };
}

/// <summary>Answers requests from a function and records every request it saw.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly List<HttpRequestMessage> _requests = [];

    public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        : this((request, _) => Task.FromResult(respond(request)))
    {
    }

    public IReadOnlyList<HttpRequestMessage> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>The path and query of each request, relative to the host.</summary>
    public IReadOnlyList<string> PathsAndQueries => Requests.Select(r => r.RequestUri!.PathAndQuery).ToList();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_requests)
        {
            _requests.Add(request);
        }

        return respond(request, cancellationToken);
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

/// <summary>A clock fixed at one instant.</summary>
internal sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
