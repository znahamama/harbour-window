using System.Net;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>
/// Follows HTTP redirects only to HTTPS URLs on an allowed host. The primary handler has automatic
/// redirects turned off, so this is the only place a redirect can be followed. CIOOS Atlantic answers
/// the buoy datasets with a 302 to www.smartatlantic.ca, which is why redirects are allowed at all;
/// a redirect anywhere else fails the request instead of sending it to an unknown server.
/// </summary>
internal sealed class RedirectPolicyHandler(IReadOnlySet<string> allowedHosts) : DelegatingHandler
{
    public const int MaxRedirects = 3;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        for (var hop = 0; IsRedirect(response.StatusCode); hop++)
        {
            var target = response.Headers.Location;
            if (target is null)
            {
                return response;
            }

            if (!target.IsAbsoluteUri)
            {
                target = new Uri(request.RequestUri!, target);
            }

            if (hop >= MaxRedirects)
            {
                response.Dispose();
                throw new DisallowedRedirectException($"More than {MaxRedirects} redirects.");
            }

            if (target.Scheme != Uri.UriSchemeHttps || !allowedHosts.Contains(target.IdnHost))
            {
                response.Dispose();
                throw new DisallowedRedirectException($"Redirect to {target.Scheme}://{target.IdnHost} is not allowed.");
            }

            response.Dispose();
            var next = new HttpRequestMessage(HttpMethod.Get, target);
            foreach (var header in request.Headers)
            {
                next.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            request = next;
            response = await base.SendAsync(next, cancellationToken).ConfigureAwait(false);
        }

        return response;
    }

    private static bool IsRedirect(HttpStatusCode status)
        => status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
}

/// <summary>
/// A source tried to send us somewhere we do not go. Reported as <c>source_error</c>. Deliberately not an
/// <see cref="HttpRequestException"/>: the resilience pipeline treats those as transient and would retry.
/// </summary>
internal sealed class DisallowedRedirectException(string message) : Exception(message);
