using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace HarbourWindow.Api.V1;

/// <summary>
/// What an <c>/observations</c> cursor holds: the station, variable and range it belongs to, and the last
/// <c>observed_at</c> returned. Times are UTC ticks.
/// </summary>
public sealed record CursorPayload(string S, string V, long F, long To, long T)
{
    public DateTimeOffset From => new(F, TimeSpan.Zero);

    public DateTimeOffset Until => new(To, TimeSpan.Zero);

    public DateTimeOffset After => new(T, TimeSpan.Zero);
}

/// <summary>
/// Signs and verifies <c>/observations</c> cursors: <c>base64url(json).base64url(HMAC-SHA256)</c>.
/// The key must survive deploys, because CloudFront can cache a page, cursor included, for a day (ADR 0008).
/// </summary>
public sealed class CursorSigner
{
    private const string KeyInfo = "harbour-window/v1/observations-cursor";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly byte[] _key;

    public CursorSigner(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length < 32)
        {
            throw new ArgumentException("The cursor key must be at least 32 bytes.", nameof(key));
        }

        _key = key;
    }

    /// <summary>
    /// The key, in order of preference: <c>Cursor:Key</c> (base64, 32+ bytes); else derived with HKDF from the
    /// origin-verify secret the task already receives, so no new secret is needed and every task derives the
    /// same key; else random (local development only, where cursors need not outlive the process).
    /// </summary>
    public static CursorSigner FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return Create(configuration["Cursor:Key"], configuration[$"{OriginVerifyOptions.SectionName}:Secret"]);
    }

    /// <summary>See <see cref="FromConfiguration"/>.</summary>
    public static CursorSigner Create(string? configured, string? originSecret)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return new CursorSigner(Convert.FromBase64String(configured));
        }

        if (!string.IsNullOrEmpty(originSecret))
        {
            return new CursorSigner(HKDF.DeriveKey(
                HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(originSecret), 32, salt: [], info: Encoding.UTF8.GetBytes(KeyInfo)));
        }

        return new CursorSigner(RandomNumberGenerator.GetBytes(32));
    }

    public string Sign(CursorPayload payload)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        return $"{Base64Url.EncodeToString(body)}.{Base64Url.EncodeToString(HMACSHA256.HashData(_key, body))}";
    }

    /// <summary>False for anything malformed, edited or signed with another key. Never throws.</summary>
    public bool TryVerify(string? cursor, out CursorPayload? payload)
    {
        payload = null;
        if (string.IsNullOrEmpty(cursor) || cursor.Length > 1024)
        {
            return false;
        }

        var dot = cursor.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0 || dot != cursor.LastIndexOf('.'))
        {
            return false;
        }

        try
        {
            var body = Base64Url.DecodeFromChars(cursor.AsSpan(0, dot));
            var signature = Base64Url.DecodeFromChars(cursor.AsSpan(dot + 1));
            if (!CryptographicOperations.FixedTimeEquals(signature, HMACSHA256.HashData(_key, body)))
            {
                return false;
            }

            payload = JsonSerializer.Deserialize<CursorPayload>(body, Json);
            return payload is { S: not null, V: not null };
        }
        catch (Exception e) when (e is FormatException or JsonException)
        {
            return false;
        }
    }
}
