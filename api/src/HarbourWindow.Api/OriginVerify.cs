using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace HarbourWindow.Api;

internal sealed class OriginVerifyOptions
{
    public const string SectionName = "OriginVerify";
    public const string HeaderName = "X-Origin-Verify";

    /// <summary>
    /// The shared secret CloudFront sends in <c>X-Origin-Verify</c>. In ECS it comes from the SSM parameter
    /// <c>/harbour-window/origin-verify</c> as the environment variable <c>OriginVerify__Secret</c>.
    /// </summary>
    public string? Secret { get; set; }
}

/// <summary>
/// Rejects every <c>/v1</c>, <c>/docs</c> and <c>/openapi</c> request that lacks CloudFront's origin-verify
/// header, so calling the <c>execute-api</c> URL directly cannot skip CloudFront's caching. Fails closed: with no secret configured,
/// <c>/v1</c> answers 403 everywhere except the Development environment.
/// </summary>
internal sealed partial class OriginVerifyMiddleware(
    RequestDelegate next,
    IOptions<OriginVerifyOptions> options,
    IHostEnvironment environment,
    ILogger<OriginVerifyMiddleware> logger)
{
    private readonly byte[]? _secret = string.IsNullOrEmpty(options.Value.Secret)
        ? null
        : Encoding.UTF8.GetBytes(options.Value.Secret);

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var guarded = path.StartsWithSegments("/v1", StringComparison.OrdinalIgnoreCase) || V1.V1Endpoints.IsDocsPath(path);
        if (!guarded || IsVerified(context))
        {
            await next(context);
            return;
        }

        LogRejected(logger, context.Request.Path);
        await Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Forbidden",
                detail: "Requests must come through the Harbour Window site.")
            .ExecuteAsync(context);
    }

    private bool IsVerified(HttpContext context)
    {
        if (_secret is null)
        {
            return environment.IsDevelopment();
        }

        var presented = context.Request.Headers[OriginVerifyOptions.HeaderName].ToString();
        return presented.Length > 0
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), _secret);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected {Path}: missing or wrong origin-verify header")]
    private static partial void LogRejected(ILogger logger, PathString path);
}
