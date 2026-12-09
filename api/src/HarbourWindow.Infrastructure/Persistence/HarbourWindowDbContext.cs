using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>
/// The EF Core model is the source of truth for the schema: migrations are generated from it,
/// never written by hand. Configure it with <see cref="HarbourWindowDatabase.Configure"/> so the
/// snake_case convention is always on (the raw upsert SQL depends on those names).
/// </summary>
public sealed class HarbourWindowDbContext(DbContextOptions<HarbourWindowDbContext> options) : DbContext(options)
{
    public DbSet<Source> Sources => Set<Source>();

    public DbSet<Station> Stations => Set<Station>();

    public DbSet<Variable> Variables => Set<Variable>();

    public DbSet<StationVariable> StationVariables => Set<StationVariable>();

    public DbSet<Observation> Observations => Set<Observation>();

    public DbSet<IngestionRun> IngestionRuns => Set<IngestionRun>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // EF indexes every foreign key by default. The plan's schema indexes only what is queried:
        // an index on observations.variable_id alone would cost storage on the biggest table and
        // serve only deletes of a variable, which never happen. Indexes are declared explicitly.
        configurationBuilder.Conventions.Remove<ForeignKeyIndexConvention>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(HarbourWindowDbContext).Assembly);
}
