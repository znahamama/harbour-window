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

        Versioning: only additive changes within v1; clients must ignore unknown fields.

        ## Errors

        Errors are RFC 9457 problem details (`application/problem+json`) with a `traceId`. Each `type` is a
        relative URI reference: resolve it against the URL you requested to get the link to its section below.

        ### invalid-parameter

        `400`: a parameter is missing, malformed or not allowed, such as a `variable` the station does not
        report or a `limit` outside 1–5000. `errors` names each parameter.

        ### invalid-range

        `400`: `from` or `to` is not a whole UTC hour, `from` is not before `to`, or the range reaches back more
        than 31 days. When `from` is too old, `detail` says from when raw data is available.

        ### invalid-cursor

        `400`: the cursor is malformed, was edited, or belongs to another station, variable or range. Start
        again without `cursor`.

        ### unknown-station

        `404`: no active station has this code. `GET /v1/stations` lists them.

        ### warming-up

        `503`: the API has just started and is loading data. Try again in a minute.
        """;
}
