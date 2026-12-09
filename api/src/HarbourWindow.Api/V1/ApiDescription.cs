namespace HarbourWindow.Api.V1;

/// <summary>The OpenAPI description, shown at the top of <c>/docs</c>.</summary>
internal static class ApiDescription
{
    public const string Text = """
        **Not for navigation or safety-of-life decisions.** Data can be late, missing or wrong. For marine
        decisions use official forecasts and warnings from Environment and Climate Change Canada.

        Read-only marine and weather observations around St. John's, Newfoundland and Labrador. All times are
        UTC (ISO 8601 with `Z`); every station gives its `timeZone`. Units are SI and stated on every variable.
        Raw data covers the last 31 days.

        Attribution travels with the data: `/latest` and `/observations` include a `source` object, every
        response sends `Link: </v1/sources>; rel="license"`, and `/v1/sources` lists each licence and any
        station-specific notice (St. John's International: "Observational data provided by NAV CANADA. All
        rights reserved.").

        Direction variables carry `direction`: `from` or `to`, exactly as each source labels it. Values are
        never converted.

        Versioning: only additive changes within v1; clients must ignore unknown fields. Errors are RFC 9457
        problem details with a `traceId`.
        """;
}
