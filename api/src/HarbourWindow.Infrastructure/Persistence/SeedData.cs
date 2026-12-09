namespace HarbourWindow.Infrastructure.Persistence;

/// <summary>
/// Phase 1 reference data, inserted by the generated seed migration (HasData). Changing a value
/// here means generating a new migration. Ids are explicit and never reused.
///
/// Source fields and source units are exactly as the sources state them in the recorded fixtures
/// (api/tests/fixtures): ERDDAP <c>columnUnits</c> and the <c>units</c> attribute in each dataset's
/// <c>info</c> response; ECCC SWOB <c>-uom</c> fields. See docs/decisions/0003-database-model.md.
/// </summary>
internal static class SeedData
{
    public const short SmartAtlanticErddap = 1;
    public const short EcccSwob = 2;

    public const int HolyroodBuoy2 = 1;
    public const int StJohnsBuoy = 2;
    public const int StJohnsWestClimate = 3;
    public const int StJohnsInternational = 4;

    public const short WindSpeedAvg = 1;
    public const short WindSpeedMax = 2;
    public const short WindDirection = 3;
    public const short AirTemperature = 4;
    public const short AirPressure = 5;
    public const short SeaSurfaceTemperature = 6;
    public const short WaveHeightSignificant = 7;
    public const short WaveHeightMax = 8;
    public const short WavePeriodMax = 9;
    public const short WaveDirection = 10;
    public const short CurrentSpeedSurface = 11;
    public const short CurrentDirectionSurface = 12;
    public const short DewPointTemperature = 13;
    public const short RelativeHumidity = 14;

    private const string EcccAttribution =
        "Data Source: Environment and Climate Change Canada. Contains information licenced under the "
        + "Data Server End-use Licence of Environment and Climate Change Canada. Units converted by Harbour Window.";


    public static readonly Source[] Sources =
    [
        new()
        {
            Id = SmartAtlanticErddap,
            Code = "smartatlantic-erddap",
            Name = "SmartAtlantic ERDDAP",
            BaseUrl = "https://www.smartatlantic.ca/erddap",
            LicenceName = "CC BY 4.0",
            LicenceUrl = "https://creativecommons.org/licenses/by/4.0/",
            // Default text; the worker can replace it from each dataset's own `license` attribute.
            Attribution = "Marine Institute, Memorial University of Newfoundland (SmartAtlantic), licensed under "
                + "CC BY 4.0. Units converted by Harbour Window.",
        },
        new()
        {
            Id = EcccSwob,
            Code = "eccc-swob",
            Name = "ECCC SWOB real-time observations",
            BaseUrl = "https://api.weather.gc.ca",
            LicenceName = "ECCC Data Server End-use Licence",
            LicenceUrl = "https://eccc-msc.github.io/open-data/licence/readme_en/",
            Attribution = EcccAttribution,
        },
    ];

    public static readonly Station[] Stations =
    [
        // Coordinates from each source's own metadata (ERDDAP geospatial_lat/lon, SWOB geometry).
        new()
        {
            Id = HolyroodBuoy2,
            SourceId = SmartAtlanticErddap,
            Code = "holyrood-buoy-2",
            ExternalId = "SMA_Holyrood_Buoy2",
            Name = "Holyrood Buoy 2",
            Kind = StationKinds.Buoy,
            Latitude = 47.461835,
            Longitude = -53.108107,
            TimeZone = "America/St_Johns",
            ExpectedInterval = TimeSpan.FromHours(1),
            StaleAfter = TimeSpan.FromHours(2),
            OfflineAfter = TimeSpan.FromDays(3),
            IsActive = true,
        },
        new()
        {
            Id = StJohnsBuoy,
            SourceId = SmartAtlanticErddap,
            Code = "st-johns-buoy",
            ExternalId = "SMA_st_johns",
            Name = "St. John's Buoy",
            Kind = StationKinds.Buoy,
            Latitude = 47.56716,
            Longitude = -52.630578,
            TimeZone = "America/St_Johns",
            ExpectedInterval = TimeSpan.FromMinutes(30),
            StaleAfter = TimeSpan.FromMinutes(60),
            OfflineAfter = TimeSpan.FromDays(3),
            IsActive = true,
        },
        new()
        {
            Id = StJohnsWestClimate,
            SourceId = EcccSwob,
            Code = "st-johns-west-climate",
            ExternalId = "CAJW",
            Name = "St. John's West Climate",
            Kind = StationKinds.Land,
            Latitude = 47.5134,
            Longitude = -52.7833,
            TimeZone = "America/St_Johns",
            ExpectedInterval = TimeSpan.FromHours(1),
            StaleAfter = TimeSpan.FromHours(2),
            OfflineAfter = TimeSpan.FromDays(3),
            IsActive = true,
        },
        new()
        {
            Id = StJohnsInternational,
            SourceId = EcccSwob,
            Code = "st-johns-international",
            ExternalId = "CYYT",
            Name = "St. John's International",
            Kind = StationKinds.Land,
            Latitude = 47.6186,
            Longitude = -52.7524,
            TimeZone = "America/St_Johns",
            ExpectedInterval = TimeSpan.FromHours(1),
            StaleAfter = TimeSpan.FromHours(2),
            OfflineAfter = TimeSpan.FromDays(3),
            IsActive = true,
            // The SWOB data carries this notice (data_attrib_not); it must be shown with the data.
            Attribution = EcccAttribution + " " + NavCanada.Notice,
        },
    ];

    public static readonly Variable[] Variables =
    [
        new() { Id = WindSpeedAvg, Code = "wind_speed_avg", Name = "Wind speed (average)", Unit = "m/s", Description = "Wind speed averaged over the reporting period, at the sensor's height." },
        new() { Id = WindSpeedMax, Code = "wind_speed_max", Name = "Wind speed (maximum)", Unit = "m/s", Description = "Highest wind speed (gust) in the reporting period, at the sensor's height." },
        new() { Id = WindDirection, Code = "wind_direction", Name = "Wind direction (from)", Unit = "deg", Description = "Direction the wind blows from, in degrees clockwise from true north." },
        new() { Id = AirTemperature, Code = "air_temperature", Name = "Air temperature", Unit = "degC", Description = "Air temperature near the station." },
        new() { Id = AirPressure, Code = "air_pressure", Name = "Air pressure", Unit = "hPa", Description = "Atmospheric pressure. Land stations report it reduced to mean sea level." },
        new() { Id = SeaSurfaceTemperature, Code = "sea_surface_temperature", Name = "Sea surface temperature", Unit = "degC", Description = "Water temperature at the surface, measured by the buoy." },
        new() { Id = WaveHeightSignificant, Code = "wave_height_significant", Name = "Significant wave height", Unit = "m", Description = "Average height of the highest third of waves, trough to crest." },
        new() { Id = WaveHeightMax, Code = "wave_height_max", Name = "Maximum wave height", Unit = "m", Description = "Highest single wave in the measurement period, trough to crest." },
        new() { Id = WavePeriodMax, Code = "wave_period_max", Name = "Maximum wave period", Unit = "s", Description = "Period of the highest wave in the measurement period." },
        new() { Id = WaveDirection, Code = "wave_direction", Name = "Wave direction", Unit = "deg", Description = "Mean wave direction in degrees clockwise from true north. Each station states whether it is the direction waves come from or travel toward." },
        new() { Id = CurrentSpeedSurface, Code = "current_speed_surface", Name = "Surface current speed", Unit = "m/s", Description = "Speed of the water current near the surface." },
        new() { Id = CurrentDirectionSurface, Code = "current_direction_surface", Name = "Surface current direction", Unit = "deg", Description = "Direction the surface current flows toward, in degrees clockwise from true north." },
        new() { Id = DewPointTemperature, Code = "dew_point_temperature", Name = "Dew point temperature", Unit = "degC", Description = "Temperature at which the air would become saturated with water vapour." },
        new() { Id = RelativeHumidity, Code = "relative_humidity", Name = "Relative humidity", Unit = "%", Description = "Water vapour in the air as a percentage of saturation." },
    ];

    public static readonly StationVariable[] StationVariables =
    [
        // SmartAtlantic labels Holyrood's wave direction "to" (sea_surface_wave_to_direction) and St. John's
        // "from" (sea_surface_wave_from_direction). Kept as labelled until SmartAtlantic confirms (ADR 0006).
        .. BuoyMappings(HolyroodBuoy2, waveDirection: DirectionConventions.To),
        .. BuoyMappings(StJohnsBuoy, waveDirection: DirectionConventions.From),
        .. EcccMappings(StJohnsWestClimate),
        .. EcccMappings(StJohnsInternational),
    ];

    // The 12 buoy variables. Both SmartAtlantic datasets name and unit these fields identically;
    // curr_spd_avg / curr_dir_avg are the first of the 20 current-profile bins.
    // Direction conventions are the datasets' own CF standard_names: wind_from_direction,
    // sea_surface_wave_{to|from}_direction, sea_water_velocity_to_direction.
    private static StationVariable[] BuoyMappings(int stationId, string waveDirection) =>
    [
        Map(stationId, WindSpeedAvg, "wind_spd_avg", "m s-1"),
        Map(stationId, WindSpeedMax, "wind_spd_max", "m s-1"),
        Map(stationId, WindDirection, "wind_dir_avg", "degree", DirectionConventions.From),
        Map(stationId, AirTemperature, "air_temp_avg", "degree_C"),
        Map(stationId, AirPressure, "air_pressure_avg", "mbar"),
        Map(stationId, SeaSurfaceTemperature, "surface_temp_avg", "degree_C"),
        Map(stationId, WaveHeightSignificant, "wave_ht_sig", "m"),
        Map(stationId, WaveHeightMax, "wave_ht_max", "m"),
        Map(stationId, WavePeriodMax, "wave_period_max", "s"),
        Map(stationId, WaveDirection, "wave_dir_avg", "degree", waveDirection),
        Map(stationId, CurrentSpeedSurface, "curr_spd_avg", "mm s-1"),
        Map(stationId, CurrentDirectionSurface, "curr_dir_avg", "degree", DirectionConventions.To),
    ];

    // The 6 ECCC variables kept, reported by both CAJW and CYYT. Wind is the 2-minute average: CYYT
    // sends the 10-minute average only in its 3-hourly synoptic reports, but the 2-minute one in every report.
    private static StationVariable[] EcccMappings(int stationId) =>
    [
        Map(stationId, WindSpeedAvg, "avg_wnd_spd_10m_pst2mts", "km/h"),
        // SWOB does not label the convention in the response; ECCC's wind direction is the direction the
        // wind blows from, as in every WMO surface report.
        Map(stationId, WindDirection, "avg_wnd_dir_10m_pst2mts", "°", DirectionConventions.From),
        Map(stationId, AirTemperature, "air_temp", "°C"),
        Map(stationId, AirPressure, "mslp", "hPa"),
        Map(stationId, DewPointTemperature, "dwpt_temp", "°C"),
        Map(stationId, RelativeHumidity, "rel_hum", "%"),
    ];

    private static StationVariable Map(int stationId, short variableId, string sourceField, string sourceUnit, string? directionConvention = null)
        => new()
        {
            StationId = stationId,
            VariableId = variableId,
            SourceField = sourceField,
            SourceUnit = sourceUnit,
            DirectionConvention = directionConvention,
        };
}
