using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>
/// Used by <c>dotnet ef</c> and by migration bundles. The connection string comes from the
/// <see cref="EnvironmentVariable"/> environment variable, never from the command line, so it
/// stays out of shell history and process listings:
/// <code>
/// HARBOURWINDOW_MIGRATIONS_CONNECTION="$(aws ssm get-parameter ... /harbour-window/db/owner ...)" \
///   dotnet ef database update --project src/HarbourWindow.Infrastructure
/// </code>
/// Generating migrations and scripts needs no database, so a placeholder is used when it is unset.
/// </summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HarbourWindowDbContext>
{
    public const string EnvironmentVariable = "HARBOURWINDOW_MIGRATIONS_CONNECTION";

    private const string Placeholder = "Host=localhost;Database=harbour_window;Username=harbour";

    public HarbourWindowDbContext CreateDbContext(string[] args)
    {
        var raw = Environment.GetEnvironmentVariable(EnvironmentVariable);
        var options = new DbContextOptionsBuilder<HarbourWindowDbContext>();
        HarbourWindowDatabase.Configure(options, string.IsNullOrWhiteSpace(raw) ? Placeholder : raw);
        return new HarbourWindowDbContext(options.Options);
    }
}
