namespace HarbourWindow.Api;

internal sealed record HealthResponse(string Status);

internal sealed record HelloResponse(
    string Message,
    DateTimeOffset ServerTimeUtc,
    string Host,
    string ForwardedFor,
    string Via);
