# Harbour Window

A public API and dashboard for live Newfoundland ocean and weather conditions, built to stay honest when sensors go dark.

**[Live site](https://d1uc3bnsk2jxgl.cloudfront.net) · [API docs (`/docs`)](https://d1uc3bnsk2jxgl.cloudfront.net/docs)**

<!-- The line above is the only place the site's address appears; a new address changes only that line. -->

![A 38-second walkthrough: the overview, Holyrood Buoy 2's station page and 7-day charts, the API docs, and an /observations call run from the docs](docs/media/demo.gif)

<details>
<summary>Screenshot of the overview page</summary>

![The overview page: four station cards with freshness badges, Holyrood Buoy 2 showing "No recent data" for water temperature and current](docs/media/overview.png)

</details>

> **Not for navigation or safety-of-life decisions.** Readings come from automated sensors and can be late, missing or wrong. Use official marine forecasts and warnings before going on the water.

## Data and attribution

| Source | Stations | Licence |
| --- | --- | --- |
| Marine Institute, Memorial University of Newfoundland (SmartAtlantic), served from SmartAtlantic's ERDDAP | Holyrood Buoy 2, St. John's Buoy | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Units converted by Harbour Window. |
| Data Source: Environment and Climate Change Canada. Contains information licenced under the Data Server End-use Licence of Environment and Climate Change Canada. | St. John's West Climate, St. John's International | [ECCC Data Server End-use Licence](https://eccc-msc.github.io/open-data/licence/readme_en/). Units converted by Harbour Window. |

**St. John's International (CYYT):** Observational data provided by NAV CANADA. All rights reserved. This notice is shown wherever CYYT's data appears: its station card, its station page, its API objects and `/v1/sources` ([ADR 0005](docs/decisions/0005-nav-canada-data.md)).

Attribution travels with the data: `/latest` and `/observations` carry a `source` object, every `/v1` response sends `Link: </v1/sources>; rel="license"`, and the site footer is rendered from `/v1/sources`, so the text cannot drift from the code. Harbour Window is not affiliated with or endorsed by any of these organizations.

## Architecture

```mermaid
flowchart LR
    visitor["Visitor"] --> cf["CloudFront<br/>(pay-as-you-go)"]
    cf -- "default" --> s3[("S3<br/>React + TS site")]
    cf -- "/v1/*, /docs, /openapi/*<br/>+ X-Origin-Verify" --> apigw["API Gateway<br/>HTTP API<br/>5 req/s, burst 20"]
    apigw -- "VPC link +<br/>Cloud Map" --> api
    subgraph task["One Fargate task (ARM64, public subnet, no NAT)"]
        api["ASP.NET Core<br/>/v1 endpoints"] -- "every read" --> cache[("In-memory cache<br/>latest + 31 days")]
        worker["Ingestion worker<br/>every 15 min"] -- "swap snapshot" --> cache
    end
    erddap["SmartAtlantic ERDDAP<br/>(2 buoys)"] -- "1. fetch" --> worker
    eccc["ECCC SWOB<br/>(2 land stations)"] -- "1. fetch" --> worker
    worker -- "2. one transaction<br/>per tick" --> neon[("Neon Postgres 18<br/>aws-us-east-2")]
```

Everything runs in us-east-2 and is built with Terraform ([`infra/`](infra/README.md)).

- **No load balancer.** An ALB would cost about $16/month plus two more public IPv4 addresses, about double the whole bill. API Gateway reaches the single task privately through a VPC link and Cloud Map service discovery instead. The cost is API Gateway's hard 30-second timeout and no WebSockets.
- **No NAT gateway.** The task sits in a public subnet with a security group that only accepts the VPC link, on port 8080. A NAT gateway would cost about $33/month.
- **No database on the read path.** Every public read is answered from memory: the latest values and the last 31 days of every variable at every station. Only the worker reaches Neon, once every 15 minutes, in one short transaction. No visitor can wake the database or spend its free compute budget. A test enforces this (see [Testing](#testing)).
- **The cache is per task.** That is fine with one task. A second task would serve stale data until it reloaded the stations the other task had written.
- **Calls that skip CloudFront are rejected.** CloudFront adds a secret `X-Origin-Verify` header, and the API answers `403` without it, so calling the `execute-api` URL directly cannot get around the edge cache.
- **Outages are expected.** The worker fetches from every source before it opens a database connection, so the cache updates even when Neon is down. Rows not yet written wait in a pending buffer until a write commits ([ADR 0007](docs/decisions/0007-ingestion-pending-buffer.md)). At startup the cache warms from Postgres, or straight from the sources if Neon is unreachable.

## The API in 30 seconds

Six read-only endpoints under `/v1`. They return JSON with UTC timestamps (`…Z`) and SI units named on every variable; errors are [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem details with a `traceId`. Try them in the browser at `/docs`, or with curl. Set `HW` to the live site's address from the top of this page:

```bash
export HW=<the live site's address>
```

**Stations, with freshness**

```console
$ curl -s "$HW/v1/stations"
{
  "items": [
    {
      "code": "holyrood-buoy-2",
      "name": "Holyrood Buoy 2",
      "kind": "buoy",
      "latitude": 47.461835,
      "longitude": -53.108107,
      "timeZone": "America/St_Johns",
      "source": "smartatlantic-erddap",
      "notice": null,
      "freshness": {
        "status": "live",
        "lastObservationAt": "2026-12-10T02:26:40Z",
        "ageSeconds": 2193,
        "staleAfterSeconds": 7200,
        "lastPollAt": "2026-12-10T03:00:00.1573153Z",
        "lastPollStatus": "no_new_data"
      }
    },
    …three more stations…
  ]
}
```

**The newest value of each variable.** Each value has its own `observedAt`, because one sensor can die while the rest keep working.

```console
$ curl -s "$HW/v1/stations/holyrood-buoy-2/latest"
{
  "station": "holyrood-buoy-2",
  "source": {
    "attribution": "Marine Institute, Memorial University of Newfoundland (SmartAtlantic), licensed under CC BY 4.0. Units converted by Harbour Window.",
    "licence": "CC BY 4.0",
    "licenceUrl": "https://creativecommons.org/licenses/by/4.0/",
    "notice": null
  },
  "freshness": { "status": "live", "lastObservationAt": "2026-12-10T02:26:40Z", … },
  "values": [
    { "variable": "wind_speed_avg", "unit": "m/s", "value": 6.7, "observedAt": "2026-12-10T02:26:40Z" },
    { "variable": "wind_direction", "unit": "deg", "direction": "from", "value": 221, "observedAt": "2026-12-10T02:26:40Z" },
    { "variable": "wave_height_significant", "unit": "m", "value": 0.1, "observedAt": "2026-12-10T02:26:40Z" },
    { "variable": "wave_direction", "unit": "deg", "direction": "from", "value": 4, "observedAt": "2026-12-10T02:26:40Z" },
    …
  ]
}
```

**A time series, keyset-paginated.** `from` and `to` are whole UTC hours within the last 31 days. A range that ended more than 3 hours ago cannot change any more, so it is served with `max-age=86400` and CloudFront keeps it for a day.

```console
$ curl -si "$HW/v1/stations/holyrood-buoy-2/observations?variable=wave_height_significant&from=2026-12-08T00:00:00Z&to=2026-12-09T00:00:00Z&limit=3"
HTTP/2 200
cache-control: public, max-age=86400
link: </v1/sources>; rel="license"

{
  "station": "holyrood-buoy-2",
  "variable": { "code": "wave_height_significant", "unit": "m" },
  "source": { "attribution": "Marine Institute, …", "licence": "CC BY 4.0", … },
  "from": "2026-12-08T00:00:00Z",
  "to": "2026-12-09T00:00:00Z",
  "items": [
    { "t": "2026-12-08T00:26:40Z", "v": 0.7 },
    { "t": "2026-12-08T01:26:40Z", "v": 0.6 },
    { "t": "2026-12-08T02:26:40Z", "v": 0.5 }
  ],
  "nextCursor": "eyJzIjoiaG9seXJvb2QtYnVveS0yIiwidiI6…CtluDW3DJ_pdtD53bTsM6_AkpYUUzXwUnwnXHxQmTIk"
}

$ curl -s -G "$HW/v1/stations/holyrood-buoy-2/observations" \
    --data-urlencode variable=wave_height_significant \
    --data-urlencode from=2026-12-08T00:00:00Z --data-urlencode to=2026-12-09T00:00:00Z \
    --data-urlencode limit=3 --data-urlencode "cursor=<nextCursor from the first page>"
{ …, "items": [ { "t": "2026-12-08T03:26:40Z", "v": 0.5 }, { "t": "2026-12-08T04:26:40Z", "v": 0.4 }, … ], "nextCursor": "…" }
```

The cursor holds the last timestamp returned and is HMAC-signed together with the station, variable and range it belongs to. The next page starts strictly after it, so rows arriving while you page cannot shift or repeat. An edited cursor, or one reused with another variable, gets `400`. Gaps are not filled: that day has 23 hourly readings, not 24, and the chart draws the gap as a break.

**When something is wrong**

```console
$ curl -s "$HW/v1/stations/holyrood-buoy-2/observations?variable=wave_height_significant&from=2026-10-01T00:00:00Z"
{
  "type": "/docs#v1/description/invalid-range",
  "title": "Invalid time range",
  "status": 400,
  "detail": "from 2026-10-01T00:00:00Z is more than 31 days ago; raw data is available from 2026-11-09T04:00:00Z.",
  "instance": "/v1/stations/holyrood-buoy-2/observations",
  "errors": { "from": ["Must be within the last 31 days."] },
  "traceId": "00-b257cfb9b19906f78fc0118d2616935c-c2f4ed02018e1446-00"
}
```

The other endpoints are `/v1/stations/{code}` (one station and the variables it reports), `/v1/variables` and `/v1/sources`. The OpenAPI document is at `/openapi/v1.json` and is committed as [`contracts/openapi.v1.json`](contracts/openapi.v1.json).

**Versioning.** The major version is in the path. Within `/v1` changes are additive only: new endpoints, new optional parameters, new response fields. Clients must ignore fields they do not know. A breaking change means `/v2`, and `/v1` keeps running for at least 6 months after it ships.

**Limits.** API Gateway throttles at 5 requests/second (burst 20) across all clients, behind CloudFront's cache. Over the limit, you get `429`.

## Freshness: how it handles bad data

Every station carries a `freshness` object. It keeps two questions apart, because they fail independently: how old is the newest reading, and did our last fetch work?

| `status` | Rule | On the site |
| --- | --- | --- |
| `live` | newest reading no older than `staleAfterSeconds`: 60 min for the 30-minute St. John's Buoy, 2 h for the hourly stations | green badge, values shown normally |
| `stale` | older than that, but newer than 3 days | amber badge, "Last reading 2 days ago", values greyed |
| `offline` | older than 3 days | grey badge and a banner ("No data since Dec 5. The buoy may be out of the water."); values hidden from the card, history still charted |
| `unknown` | never observed | grey badge, "No data yet" |

`lastPollStatus` says why: `ok` (new rows), `no_new_data` (the source answered with nothing newer, including ERDDAP's "no matching results" 404), `source_error` (timeout, 5xx, DNS) or `parse_error` (the format or units changed, so the batch is refused rather than stored wrong).

**A real example: Holyrood Buoy 2's dead sensors.** As this was written, Holyrood Buoy 2 was `live`: wind, air, pressure and waves reported every hour. But its water-temperature and surface-current sensors have sent nothing in the whole 31-day window (the ERDDAP column `surface_temp_avg` was already empty on Dec 8, [ADR 0001](docs/decisions/0001-data-sources.md)). The API does not hide this behind the station's green badge. `/latest` simply has no value for `sea_surface_temperature`, `current_speed_surface` or `current_direction_surface`, while `/v1/stations/holyrood-buoy-2` still lists them. The card and station page show **No recent data** for those three rows and normal values for the rest. The same rule greys out a single value whose `observedAt` falls behind the station's newest reading ([ADR 0009](docs/decisions/0009-web-overview.md)).

Other bad-data rules: rows more than 10 minutes in the future are rejected and never move `lastObservationAt`; each source's units are checked against the expected mapping before anything is converted; and direction values are never flipped. Each direction says whether it is "from" or "to". Waves are "from" at both buoys: Holyrood's metadata said "to", and the Marine Institute confirmed on Dec 15, 2026 that the label was wrong, not the values ([ADR 0006](docs/decisions/0006-direction-conventions.md)).

## Reliability

Two weeks unattended, Dec 11–25, 2026, from `ingestion_runs` (1,344 polls per station, one every 15 minutes, none missed):

| Station | Source | Successful polls |
| --- | --- | --- |
| Holyrood Buoy 2 | SmartAtlantic ERDDAP | 99.85% |
| St. John's Buoy | SmartAtlantic ERDDAP | 99.70% |
| St. John's West Climate | ECCC | 96.35% |
| St. John's International | ECCC | 95.16% |

- **No restarts.** One Fargate task ran the whole two weeks, from the Dec 10 deploy on.
- **A 14-hour source outage, no data lost.** On Dec 20, ECCC's API timed out on and off for about 14 hours, which caused most of the failed polls above. Some readings arrived up to 6.5 hours late; the backfill recovered them, and the buoys were unaffected. No alarm fired, because the only ingestion alarm needed every source to fail, so each source now has its own ([ADR 0011](docs/decisions/0011-alarms.md)).
- **An upstream metadata error, corrected.** Holyrood's wave direction was labelled "to" and St. John's "from". We asked; the Marine Institute confirmed that Holyrood's label was wrong, and their metadata now says "from". No stored value had to change ([ADR 0006](docs/decisions/0006-direction-conventions.md)).
- **Cost.** About US$0.40 a day on AWS, or $12–13 a month, before credits. Neon is on pace for about 65 of its 100 free CU-hours a month.

## Running it locally

You need Docker, the .NET 10 SDK and Node 24.

```bash
# Postgres 18.7 (the same version as Neon) and the API on http://localhost:8080
docker compose up --build
#   On an empty database the worker backfills 30 days from the real sources;
#   the API answers once the cache has warmed (GET /health returns 200).
#   Docs at http://localhost:8080/docs. The origin-verify check is off in Development.

# The site on http://localhost:5173, against the local API
# (leave HW_API_ORIGIN unset to use the live API instead)
cd web && npm ci && HW_API_ORIGIN=http://localhost:8080 npm run dev
```

Tests:

```console
$ cd api && dotnet test          # needs Docker: the integration tests start Postgres 18.7 with Testcontainers
  total: 220
  failed: 0
  succeeded: 220
  skipped: 0

$ cd web && npm test
 Test Files  7 passed (7)
      Tests  65 passed (65)

$ cd e2e && npm ci && SITE_URL=<site address> npm run smoke   # the Playwright smoke tests, against a deployed site
```

`cd e2e && SITE_URL=<site address> npm run demo` re-records this README's GIF and screenshot ([`e2e/demo/record-demo.ts`](e2e/demo/record-demo.ts); needs ffmpeg).

## Testing

| Layer | Tests | Tools |
| --- | --- | --- |
| .NET unit (no I/O) | 144 | xUnit v3 |
| .NET integration | 79 | xUnit v3, Testcontainers Postgres 18.7, `WebApplicationFactory` |
| Web | 65 | Vitest, React Testing Library, MSW |
| Smoke | 2 | Playwright, against the live site after every deploy: the pages and charts render, and a problem `type` opens its section of `/docs` |

The unit tests cover parsing recorded ERDDAP and ECCC responses (including ERDDAP's empty result and a fixture edited to the wrong units), the unit conversions, every freshness boundary, query validation and the signed cursor.

What the integration tests prove, against a real Postgres:

- **Reads never touch the database.** Every `/v1` and `/health` request opens zero database connections, counted with an EF Core `DbConnectionInterceptor`. This is the test that protects Neon's compute budget.
- **Upserts are idempotent.** Writing the same batch twice changes nothing; overlapping and out-of-order batches end with exactly one row per key; the raw upsert SQL matches the EF-generated snake_case schema.
- **It serves and ingests through a database outage.** With Postgres stopped mid-run, a tick still updates the cache and `/latest` shows the new values; after a restart, the next tick persists them. A cold start with no database warms the cache from the sources, and terminating every connection does not break the next tick.
- **One bad source cannot take the site down.** A throwing adapter fails only its own station; `/v1/stations` still returns `200`.
- **Two workers, one tick:** exactly one writes (a Postgres advisory lock); the other skips.
- **Paging is exact:** every row comes back once, even when rows arrive between page requests.
- **The edge cannot be bypassed:** requests without the origin-verify header get `403`.
- **The contract cannot drift:** the committed `contracts/openapi.v1.json` must match the document the API serves.

CI runs all of them on every push; deploys use GitHub OIDC, with no stored AWS keys ([ADR 0012](docs/decisions/0012-ci-cd.md)).

## Monthly cost

About **US$13–14 a month**, estimated from AWS's published us-east prices (730 hours):

| Item | Configuration | Monthly |
| --- | --- | --- |
| ECS Fargate | Linux/ARM64, 0.25 vCPU, 1 GB, 24/7 | $8.51 |
| Public IPv4 | the task's one address | $3.65 |
| Cloud Map | one registered task, private DNS namespace | ~$0.60 |
| API Gateway HTTP API | under 300k requests reach it (CloudFront absorbs repeats) | ≤ $0.30 |
| S3, ECR | static site, last 5 images | ~$0.10 |
| CloudFront | pay-as-you-go, inside the always-free 1 TB and 10M requests | $0 |
| CloudWatch | Info-level logs, 14-day retention, 4 alarms | $0 (free tier) |
| SSM Parameter Store | standard parameters for the three secrets | $0 |
| Neon Postgres | Free plan, 0.25 CU | $0 |
| **Total** |  | **≈ $13.20** |

There is no custom domain: the site stays on its CloudFront address to keep the project at $0 out of pocket.

**Why Neon stays free.** Neon's Free plan gives 100 CU-hours a month and suspends compute after 5 idle minutes. If reads could reach the database, one stranger with a slow loop could keep it awake all month (up to 182 CU-hours) and suspend it. Because only the worker connects, once per 15-minute tick in one short transaction, the database is awake about 22 minutes an hour: about 67 CU-hours a month at 0.25 CU, with about 33 to spare. If the budget ran out anyway, the site would keep serving from memory and only the writes would pause.

AWS Budgets alerts at $15 and $25. CloudFront on pay-as-you-go has no ceiling, and there is no WAF ([ADR 0002](docs/decisions/0002-cloudfront-edge.md) explains the trade-off and the fallback).

## Decisions

Short records of each real choice, in [`docs/decisions/`](docs/decisions/):

- [0001. Data sources for Phase 1](docs/decisions/0001-data-sources.md): what the day-one checks found, and why there is no live water level
- [0002. CloudFront edge: pay-as-you-go, a custom /v1 cache policy, no WAF](docs/decisions/0002-cloudfront-edge.md)
- [0003. Database model and Phase 1 seed](docs/decisions/0003-database-model.md)
- [0004. Source adapters (ERDDAP and ECCC SWOB)](docs/decisions/0004-source-adapters.md)
- [0005. St. John's International (CYYT) stays, with NAV CANADA's notice](docs/decisions/0005-nav-canada-data.md)
- [0006. Direction conventions are carried, not converted](docs/decisions/0006-direction-conventions.md)
- [0007. Unwritten ingestion data is kept until a write succeeds](docs/decisions/0007-ingestion-pending-buffer.md)
- [0008. /v1 endpoints: cursor key, reference data in the cache, health](docs/decisions/0008-v1-endpoints.md)
- [0009. Web overview: contract pipeline, "no recent data", dev proxy, fonts](docs/decisions/0009-web-overview.md)
- [0010. Station page charts: gaps, Newfoundland time, direction arrows](docs/decisions/0010-station-page-charts.md)
- [0011. Alarms from log metric filters](docs/decisions/0011-alarms.md)
- [0012. CI/CD in GitHub Actions](docs/decisions/0012-ci-cd.md)

The full build plan is [`docs/plan.md`](docs/plan.md).

## Limitations and next steps

**Limitations**

- **No live water level.** Every tide source allowed for Newfoundland is stale (the St. John's tide station stopped in 2021), and CHS data is excluded by decision ([ADR 0001](docs/decisions/0001-data-sources.md)).
- **Observations only.** No forecasts: the site says what the sensors reported, not what is coming.
- **31 days of raw data.** The API serves only what it holds in memory; older ranges get `400`.
- **One open question with a data owner.** ECCC has been asked to confirm that CYYT's NAV CANADA data may be shown publicly; if not, one setting (`Stations__IncludeNavCanadaStations=false`) removes it ([ADR 0005](docs/decisions/0005-nav-canada-data.md)).
- **Throttling is global, not per client.** Without a WAF, one client hammering uncached URLs can push everyone into `429`s; CloudFront still serves cached reads.
- **One task, one cache.** Scaling out would need cache reloads after each write.

**Next steps**

- **Phase 1.1:** CI regenerates the contract and the client and fails on any difference; `ETag` support on `/observations`; a Trivy image scan; a nightly job that checks the sources' columns and units and opens an issue on drift; a 7-day uptime summary from `ingestion_runs` in this README.
- **Phase 2:** more stations, sensor quality control with flagged values, failover to the CIOOS mirror, a map.
- **Phase 3:** operating windows (inside or outside your limits, never "go"), sign-in, and alerts.
- **Phase 4:** a signed-in assistant that answers questions through tool calls over this API's service layer, with evals and prompt-injection tests.
- **Ideas:** forecast-based windows.

## Changelog

- **Phase 1.0 (December 2026):** two SmartAtlantic buoys and two ECCC stations; the `/v1` API with OpenAPI docs, signed keyset pagination and problem details; the dashboard with freshness badges and 7-day charts; Terraform for the whole stack; CI/CD with OIDC; alarms for missed ingestion, a failing source and task restarts.
