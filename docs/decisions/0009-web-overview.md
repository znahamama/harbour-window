# 0009. Web overview: contract pipeline, "no recent data", dev proxy, fonts

- Status: accepted
- Date: 2026-12-09

## Context

Task 9 starts the frontend with the overview page. The plan fixes the stack but leaves open how the contract reaches the client, what "no recent data" means for one value, how local development gets data, and how fonts load.

## Decision

- **Contract pipeline.** Every Debug build of the API writes `contracts/openapi.v1.json` (`Microsoft.Extensions.ApiDescription.Server` 10.0.15, generated into `obj/openapi/` and copied, because the generator allows no dots in file names). Release builds, including the Docker image, skip it. An integration test fails when the committed contract differs from what the API serves. `npm run generate:api` in `web/` regenerates the committed client (`@hey-api/openapi-ts` 0.99.0, fetch client and TanStack Query options) from it.
- **Strict JSON numbers.** The API's web JSON defaults also read numbers from strings, which typed every number as `number | string` in the contract and the client. The API reads no JSON bodies, so `JsonNumberHandling.Strict` changes no response and gives the client plain `number`s.
- **"No recent data", value by value.** A value shows "No recent data" when the station lists the variable but `/latest` has no value for it, or when its `observedAt` is older than the station's newest reading minus `staleAfterSeconds` (with the last reading's time). A station that is stale as a whole keeps its last values: the badge says it is behind. This puts Holyrood Buoy 2's empty water-temperature and current sensors on its card without hiding its live wind and waves.
- **Units.** Wind in whole knots (gusts too), currents in knots with decimals (they are often below 0.1 kn), pressure in hPa, temperatures in °C. Directions are labelled "from" or "toward" exactly as the API says.
- **Local development** proxies `/v1` to the CloudFront URL (`HW_API_ORIGIN` overrides it), so the dev server uses the same relative URLs as production and real data, and needs no local API or database.
- **Fonts** are IBM Plex Sans and IBM Plex Sans Condensed from `@fontsource` (Latin subset, three weights), bundled with the site: no third-party requests, so nothing to add to a future content security policy.

## Consequences

- An API change that alters the document needs a Debug build, the regenerated contract and the regenerated client in the same commit; the drift test catches the first two.
- `npm audit` reports js-yaml (quadratic-CPU advisories) inside `@hey-api/openapi-ts` 0.99.0. It is a dev-only tool that parses only our own contract, so the advisory does not apply in practice; the only offered fix is a downgrade to 0.90.x. `cross-spawn` is overridden to 7.1.2 for its Windows advisories. Recheck both when the generator is upgraded.
