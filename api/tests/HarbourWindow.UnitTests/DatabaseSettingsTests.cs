using HarbourWindow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;

namespace HarbourWindow.UnitTests;

public sealed class DatabaseSettingsTests
{
    private const string NeonDirect =
        "Host=ep-quiet-sky-123456.us-east-2.aws.neon.tech;Database=harbour_window;Username=harbour_app;Password=not-a-real-password";

    [Fact]
    public void Sets_connection_idle_lifetime_to_60_seconds()
    {
        var built = new NpgsqlConnectionStringBuilder(HarbourWindowDatabase.BuildConnectionString(NeonDirect));
        Assert.Equal(GssEncryptionMode.Disable, built.GssEncryptionMode);
        Assert.Equal(60, built.ConnectionIdleLifetime);
    }

    [Fact]
    public void Verifies_tls_for_neon_when_the_string_does_not_require_it()
    {
        var built = new NpgsqlConnectionStringBuilder(HarbourWindowDatabase.BuildConnectionString(NeonDirect));
        Assert.Equal(SslMode.VerifyFull, built.SslMode);

        var preferred = new NpgsqlConnectionStringBuilder(
            HarbourWindowDatabase.BuildConnectionString(NeonDirect + ";SSL Mode=Prefer"));
        Assert.Equal(SslMode.VerifyFull, preferred.SslMode);
    }

    [Fact]
    public void Keeps_an_explicit_tls_mode_that_already_requires_tls()
    {
        var built = new NpgsqlConnectionStringBuilder(
            HarbourWindowDatabase.BuildConnectionString(NeonDirect + ";SSL Mode=Require"));
        Assert.Equal(SslMode.Require, built.SslMode);
    }

    [Fact]
    public void Leaves_local_databases_without_tls()
    {
        var built = new NpgsqlConnectionStringBuilder(HarbourWindowDatabase.BuildConnectionString(
            "Host=localhost;Database=harbour_window;Username=harbour;Password=harbour-local-only"));
        Assert.Equal(SslMode.Prefer, built.SslMode);
        Assert.Equal(60, built.ConnectionIdleLifetime);
    }

    [Fact]
    public void Rejects_neons_pooler_endpoint_without_echoing_the_string()
    {
        var pooled = NeonDirect.Replace("-123456.", "-123456-pooler.", StringComparison.Ordinal);

        var error = Assert.Throws<InvalidOperationException>(() => HarbourWindowDatabase.BuildConnectionString(pooled));

        Assert.Contains("pooler", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-password", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_a_malformed_string_without_echoing_it()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => HarbourWindowDatabase.BuildConnectionString("postgresql://user:secret-password@host/db"));

        Assert.DoesNotContain("secret-password", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_a_quoted_string_with_a_clear_message()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => HarbourWindowDatabase.BuildConnectionString("\"" + NeonDirect + "\""));

        Assert.Contains("wrapped in quotes", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-password", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_registered_context_uses_snake_case_and_the_retrying_execution_strategy()
    {
        using var provider = BuildServices(NeonDirect);
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HarbourWindowDbContext>();

        Assert.IsType<NpgsqlRetryingExecutionStrategy>(db.Database.CreateExecutionStrategy());
        Assert.Equal("observations", db.Model.FindEntityType(typeof(Observation))!.GetTableName());
        Assert.Equal(60, new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).ConnectionIdleLifetime);
    }

    [Fact]
    public void Registering_without_a_connection_string_fails_only_when_a_context_is_resolved()
    {
        using var provider = BuildServices(connectionString: null);
        using var scope = provider.CreateScope();

        Assert.Throws<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<HarbourWindowDbContext>());
    }

    private static ServiceProvider BuildServices(string? connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"ConnectionStrings:{HarbourWindowDatabase.ConnectionStringName}"] = connectionString,
            })
            .Build();

        return new ServiceCollection()
            .AddSingleton<IConfiguration>(configuration)
            .AddHarbourWindowDatabase()
            .BuildServiceProvider();
    }
}
