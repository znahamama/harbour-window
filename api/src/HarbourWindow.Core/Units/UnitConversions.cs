namespace HarbourWindow.Core.Units;

/// <summary>
/// Converts a value from a source's unit (exactly as the source states it) to a canonical SI unit.
/// A table keyed by (from, to) rather than a multiplier per unit, because some conversions are not a
/// scale factor: °F → °C and K → °C have offsets. A pair that is not in the table cannot be converted,
/// and the worker fails that batch as <c>parse_error</c> instead of storing a wrong number.
/// </summary>
public static class UnitConversions
{
    /// <summary>Canonical units, as stored in <c>variables.unit</c>.</summary>
    public static class Canonical
    {
        public const string Metre = "m";
        public const string MetresPerSecond = "m/s";
        public const string Second = "s";
        public const string DegreesCelsius = "degC";
        public const string Hectopascal = "hPa";
        public const string Degree = "deg";
        public const string Percent = "%";
    }

    private static readonly Dictionary<(string From, string To), Func<double, double>> Table = new()
    {
        // Same quantity, different spelling: the sources' own unit strings.
        [("m", Canonical.Metre)] = Identity,
        [("s", Canonical.Second)] = Identity,
        [("m s-1", Canonical.MetresPerSecond)] = Identity,     // ERDDAP (UDUNITS)
        [("m/s", Canonical.MetresPerSecond)] = Identity,
        [("degree", Canonical.Degree)] = Identity,             // ERDDAP
        [("°", Canonical.Degree)] = Identity,                  // ECCC SWOB
        [("degree_C", Canonical.DegreesCelsius)] = Identity,   // ERDDAP
        [("°C", Canonical.DegreesCelsius)] = Identity,         // ECCC SWOB
        [("mbar", Canonical.Hectopascal)] = Identity,          // 1 mbar is exactly 1 hPa
        [("hPa", Canonical.Hectopascal)] = Identity,
        [("%", Canonical.Percent)] = Identity,

        // Scale factors.
        [("mm s-1", Canonical.MetresPerSecond)] = v => v / 1000.0,  // ERDDAP current speed
        [("cm s-1", Canonical.MetresPerSecond)] = v => v / 100.0,
        [("km/h", Canonical.MetresPerSecond)] = v => v / 3.6,       // ECCC wind
        [("knots", Canonical.MetresPerSecond)] = v => v * 1852.0 / 3600.0,
        [("kPa", Canonical.Hectopascal)] = v => v * 10.0,
        [("inHg", Canonical.Hectopascal)] = v => v * 33.8638866667,

        // Not a scale factor: an offset, or both.
        [("°F", Canonical.DegreesCelsius)] = v => (v - 32.0) * 5.0 / 9.0,
        [("degree_F", Canonical.DegreesCelsius)] = v => (v - 32.0) * 5.0 / 9.0,
        [("K", Canonical.DegreesCelsius)] = v => v - 273.15,
    };

    /// <summary>Whether a source unit can be converted to the canonical unit.</summary>
    public static bool CanConvert(string from, string to) => Table.ContainsKey((from, to));

    /// <summary>Converts <paramref name="value"/>; false when the pair is not in the table.</summary>
    public static bool TryConvert(string from, string to, double value, out double converted)
    {
        if (Table.TryGetValue((from, to), out var convert))
        {
            converted = convert(value);
            return true;
        }

        converted = double.NaN;
        return false;
    }

    /// <summary>Converts <paramref name="value"/>, or throws for a pair that is not in the table.</summary>
    public static double Convert(string from, string to, double value)
        => TryConvert(from, to, value, out var converted)
            ? converted
            : throw new ArgumentException($"No conversion from '{from}' to '{to}'.", nameof(from));

    private static double Identity(double value) => value;
}
