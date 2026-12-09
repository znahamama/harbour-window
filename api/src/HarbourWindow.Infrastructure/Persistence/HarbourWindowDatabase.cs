using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>
/// Database settings for the worker and for migrations. Both talk to Neon's direct endpoint.
/// </summary>
public static class HarbourWindowDatabase
{
    /// <summary>Configuration key, so <c>ConnectionStrings__Default</c> in the environment.</summary>
    public const string ConnectionStringName = "Default";

    /// <summary>
    /// Neon closes idle connections when its compute suspends (after 5 idle minutes on the Free plan).
    /// Npgsql's default of 300 seconds would keep a dead connection in the pool for the next tick;
    /// 60 seconds lets the pool drop it between the worker's 15-minute writes.
    /// </summary>
    public const int ConnectionIdleLifetimeSeconds = 60;

    /// <summary>
    /// Applies the worker's settings to a raw connection string: Neon's direct endpoint only,
    /// <c>Connection Idle Lifetime=60</c>, no GSS encryption probing, and full TLS verification for Neon hosts unless the
    /// string already requires TLS. Exception messages never include the string.
    /// </summary>
    public static string BuildConnectionString(string raw)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raw);

        if (raw.Length > 1 && raw[0] is ('"' or '\'') && raw[^1] == raw[0])
        {
            throw new InvalidOperationException(
                "The database connection string is wrapped in quotes; store it without them.");
        }

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(raw);
        }
        catch (ArgumentException)
        {
            // The original message can quote the offending part of the string, which may hold the password.
            throw new InvalidOperationException(
                "The database connection string is not in Npgsql keyword format (Host=...;Username=...).");
        }

        var host = builder.Host ?? string.Empty;
        if (host.Contains("-pooler.", StringComparison.OrdinalIgnoreCase))
        {
            // PgBouncer in transaction mode breaks the worker's transaction-scoped advisory lock and
            // gains nothing for one write every 15 minutes.
            throw new InvalidOperationException(
                "The database connection string points at Neon's pooler endpoint; use the direct endpoint (host without '-pooler').");
        }

        builder.ConnectionIdleLifetime = ConnectionIdleLifetimeSeconds;

        // Npgsql 10 tries GSSAPI session encryption by default, which logs a libgssapi_krb5 load error
        // on images without Kerberos. Neither Neon nor local Postgres uses Kerberos.
        builder.GssEncryptionMode = GssEncryptionMode.Disable;

        // Npgsql's default is Prefer, which would accept an unencrypted connection. Neon always
        // speaks TLS with a publicly trusted certificate, so verify it; Require/VerifyCA/VerifyFull stay as given.
        if (IsNeonHost(host) && builder.SslMode is SslMode.Disable or SslMode.Allow or SslMode.Prefer)
        {
            builder.SslMode = SslMode.VerifyFull;
        }

        return builder.ConnectionString;
    }

    /// <summary>
    /// The one place the provider is configured, shared by the app and the design-time factory:
    /// snake_case names and EF Core's retrying execution strategy. With retries on, a
    /// user-started transaction must run inside <c>Database.CreateExecutionStrategy().ExecuteAsync</c>.
    /// </summary>
    public static DbContextOptionsBuilder Configure(DbContextOptionsBuilder options, string rawConnectionString)
        => options
            .UseNpgsql(BuildConnectionString(rawConnectionString), npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention();

    /// <summary>
    /// Registers <see cref="HarbourWindowDbContext"/>. The connection string is read when a context
    /// is first resolved, not at startup, so the API runs without one, and registering opens no connection.
    /// </summary>
    public static IServiceCollection AddHarbourWindowDatabase(this IServiceCollection services)
    {
        services.AddOptions<StationOptions>().BindConfiguration(StationOptions.SectionName);
        return services.AddDbContext<HarbourWindowDbContext>((provider, options) =>
        {
            var raw = provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName);
            if (string.IsNullOrWhiteSpace(raw))
            {
                throw new InvalidOperationException(
                    $"ConnectionStrings:{ConnectionStringName} is not configured.");
            }

            Configure(options, raw);
        });
    }

    private static bool IsNeonHost(string host)
        => host.EndsWith(".neon.tech", StringComparison.OrdinalIgnoreCase);
}
