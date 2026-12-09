using HarbourWindow.Infrastructure.Sources;
using Microsoft.EntityFrameworkCore;

namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>Configuration section <c>Stations</c>.</summary>
public sealed class StationOptions
{
    public const string SectionName = "Stations";

    /// <summary>
    /// The one switch for NAV CANADA data (ADR 0005). True by default: St. John's International (CYYT)
    /// is polled and served with NAV CANADA's notice. Set <c>Stations__IncludeNavCanadaStations=false</c>
    /// to stop polling and serving it without a migration; its stored rows are kept.
    /// </summary>
    public bool IncludeNavCanadaStations { get; set; } = true;
}

/// <summary>Stations whose observations NAV CANADA provides, and the notice that must travel with them.</summary>
public static class NavCanada
{
    /// <summary>Exactly as the SWOB data carries it (<c>data_attrib_not</c>).</summary>
    public const string Notice = "Observational data provided by NAV CANADA. All rights reserved.";

    public static readonly IReadOnlySet<string> StationCodes = new HashSet<string>(StringComparer.Ordinal) { "st-johns-international" };
}

/// <summary>A variable as one station reports it.</summary>
public sealed record CatalogVariable(
    short Id,
    string Code,
    string Name,
    string Unit,
    string SourceField,
    string SourceUnit,
    string? DirectionConvention);

/// <summary>
/// Everything the worker, cache and API need about one active station. <see cref="Notice"/> is set for
/// stations whose data carries a notice that must be shown wherever the data appears (CYYT: NAV CANADA).
/// </summary>
public sealed record CatalogStation(
    int Id,
    string Code,
    string ExternalId,
    string Name,
    string Kind,
    double Latitude,
    double Longitude,
    string TimeZone,
    TimeSpan ExpectedInterval,
    TimeSpan StaleAfter,
    TimeSpan OfflineAfter,
    string SourceCode,
    string LicenceName,
    string LicenceUrl,
    string Attribution,
    string? Notice,
    DateTimeOffset? LastObservationAt,
    IReadOnlyList<CatalogVariable> Variables)
{
    /// <summary>What a source adapter needs.</summary>
    public StationDescriptor ToDescriptor()
        => new(Id, Code, SourceCode, ExternalId,
            Variables.Select(v => new FieldMapping(v.Id, v.SourceField, v.SourceUnit)).ToList());
}

/// <summary>A data source as <c>/v1/sources</c> describes it.</summary>
public sealed record CatalogSource(string Code, string Name, string LicenceName, string LicenceUrl, string Attribution);

/// <summary>A canonical variable as <c>/v1/variables</c> describes it.</summary>
public sealed record CanonicalVariable(short Id, string Code, string Name, string Unit, string? Description);

/// <summary>The reference data the API serves besides stations: every source and every canonical variable.</summary>
public sealed record CatalogReference(IReadOnlyList<CatalogSource> Sources, IReadOnlyList<CanonicalVariable> Variables)
{
    /// <summary>The same rows built from the compiled seed data, for a cold start without the database.</summary>
    public static CatalogReference FromSeed()
        => new(
            SeedData.Sources.OrderBy(s => s.Id).Select(ToCatalog).ToList(),
            SeedData.Variables.OrderBy(v => v.Id).Select(ToCanonical).ToList());

    /// <summary>Loads every source and variable: two small queries, once at startup.</summary>
    public static async Task<CatalogReference> LoadAsync(HarbourWindowDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var sources = await db.Sources.AsNoTracking().OrderBy(s => s.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var variables = await db.Variables.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return new(sources.Select(ToCatalog).ToList(), variables.Select(ToCanonical).ToList());
    }

    private static CatalogSource ToCatalog(Source s) => new(s.Code, s.Name, s.LicenceName, s.LicenceUrl, s.Attribution);

    private static CanonicalVariable ToCanonical(Variable v) => new(v.Id, v.Code, v.Name, v.Unit, v.Description);
}

public static class StationCatalog
{
    /// <summary>
    /// Loads the stations to poll and serve: <c>is_active</c>, minus NAV CANADA stations when
    /// <see cref="StationOptions.IncludeNavCanadaStations"/> is off. One query per table, read once at startup.
    /// </summary>
    public static async Task<IReadOnlyList<CatalogStation>> LoadAsync(
        HarbourWindowDbContext db, StationOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(options);

        var sources = await db.Sources.AsNoTracking().ToDictionaryAsync(s => s.Id, cancellationToken).ConfigureAwait(false);
        var variables = await db.Variables.AsNoTracking().ToDictionaryAsync(v => v.Id, cancellationToken).ConfigureAwait(false);
        var mappings = (await db.StationVariables.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToLookup(sv => sv.StationId);
        var stations = await db.Stations.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return stations
            .Where(s => IsIncluded(s.Code, options))
            .Select(s =>
            {
                var source = sources[s.SourceId];
                return new CatalogStation(
                    s.Id, s.Code, s.ExternalId, s.Name, s.Kind, s.Latitude, s.Longitude, s.TimeZone,
                    s.ExpectedInterval, s.StaleAfter, s.OfflineAfter,
                    source.Code, source.LicenceName, source.LicenceUrl,
                    s.Attribution ?? source.Attribution,
                    NoticeFor(s.Code),
                    s.LastObservationAt,
                    mappings[s.Id]
                        .OrderBy(m => m.VariableId)
                        .Select(m =>
                        {
                            var v = variables[m.VariableId];
                            return new CatalogVariable(v.Id, v.Code, v.Name, v.Unit, m.SourceField, m.SourceUnit, m.DirectionConvention);
                        })
                        .ToList());
            })
            .ToList();
    }

    /// <summary>
    /// The same stations built from the compiled seed data (what the migrations insert), for a cold start
    /// when the database is unreachable. <c>LastObservationAt</c> is unknown, so every station backfills.
    /// </summary>
    public static IReadOnlyList<CatalogStation> FromSeed(StationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var sources = SeedData.Sources.ToDictionary(s => s.Id);
        var variables = SeedData.Variables.ToDictionary(v => v.Id);
        return SeedData.Stations
            .Where(s => s.IsActive && IsIncluded(s.Code, options))
            .OrderBy(s => s.Id)
            .Select(s =>
            {
                var source = sources[s.SourceId];
                return new CatalogStation(
                    s.Id, s.Code, s.ExternalId, s.Name, s.Kind, s.Latitude, s.Longitude, s.TimeZone,
                    s.ExpectedInterval, s.StaleAfter, s.OfflineAfter,
                    source.Code, source.LicenceName, source.LicenceUrl,
                    s.Attribution ?? source.Attribution,
                    NoticeFor(s.Code),
                    null,
                    SeedData.StationVariables
                        .Where(m => m.StationId == s.Id)
                        .OrderBy(m => m.VariableId)
                        .Select(m =>
                        {
                            var v = variables[m.VariableId];
                            return new CatalogVariable(v.Id, v.Code, v.Name, v.Unit, m.SourceField, m.SourceUnit, m.DirectionConvention);
                        })
                        .ToList());
            })
            .ToList();
    }

    public static bool IsIncluded(string stationCode, StationOptions options)
        => options.IncludeNavCanadaStations || !NavCanada.StationCodes.Contains(stationCode);

    public static string? NoticeFor(string stationCode)
        => NavCanada.StationCodes.Contains(stationCode) ? NavCanada.Notice : null;
}
