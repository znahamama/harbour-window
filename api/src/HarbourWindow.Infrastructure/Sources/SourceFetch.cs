using System.Globalization;
using System.Text.Json;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace HarbourWindow.Infrastructure.Sources;

/// <summary>Shared plumbing for the adapters: turning exceptions into statuses, and time formatting.</summary>
internal static class SourceFetch
{
    /// <summary>
    /// Runs one fetch and maps every failure that is not the caller's cancellation to a status.
    /// Format problems are <c>parse_error</c>; everything about reaching the source is <c>source_error</c>.
    /// </summary>
    public static async Task<SourceFetchResult> GuardAsync(
        Func<Task<SourceFetchResult>> fetch, CancellationToken cancellationToken)
    {
        try
        {
            return await fetch().ConfigureAwait(false);
        }
        catch (SourceFormatException e)
        {
            return SourceFetchResult.ParseError(e.Message);
        }
        catch (JsonException e)
        {
            return SourceFetchResult.ParseError($"Response is not the expected JSON: {e.Message}");
        }
        catch (TimeoutRejectedException)
        {
            return SourceFetchResult.SourceError("Timed out: the request's total budget, retries included, ran out.");
        }
        catch (BrokenCircuitException)
        {
            return SourceFetchResult.SourceError("Circuit open: the source failed repeatedly in this cycle.");
        }
        catch (DisallowedRedirectException e)
        {
            return SourceFetchResult.SourceError(e.Message);
        }
        catch (HttpRequestException e)
        {
            return SourceFetchResult.SourceError($"Request failed: {e.Message}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SourceFetchResult.SourceError("Request was cancelled before it completed.");
        }
    }

    public static string FormatUtc(DateTimeOffset value)
        => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>Parses an ISO 8601 UTC timestamp that must end in <c>Z</c>.</summary>
    public static DateTimeOffset ParseUtc(string? text, string what)
    {
        if (text is null || !text.EndsWith('Z')
            || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var value))
        {
            throw new SourceFormatException($"{what} is not a UTC timestamp: '{text}'.");
        }

        return value;
    }

    public static string Truncate(string text, int length = 300)
        => text.Length <= length ? text : string.Concat(text.AsSpan(0, length), "…");
}
