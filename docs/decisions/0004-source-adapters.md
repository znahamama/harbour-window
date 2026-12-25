# 0004. Source adapters (ERDDAP and ECCC SWOB)

- Status: accepted
- Date: 2026-12-09

## Context

Build-order task 3: one adapter per source behind `IObservationSource.FetchSinceAsync(station, since, ct)`, checking units against `station_variables` and handling each source's quirks recorded in ADR 0001.

## Decisions

**What an adapter returns.** A status (`ok`, `no_new_data`, `source_error`, `parse_error`), the observations, and how many null values were skipped. Values stay **in the source's units and conventions**: conversion and the rejection of rows more than 10 minutes in the future are task 4 (Core). `ok` means the source answered with rows. Whether any of them are newer than `last_observation_at` is the worker's call (task 6), which can downgrade `ok` to `no_new_data`. An adapter never throws for source or format problems, only when the caller cancels.

**ERDDAP** (`smartatlantic-erddap`, base `https://www.smartatlantic.ca/erddap/`):

- `tabledap/{dataset}.json?time,{fields}&time>={from}&time<{to}&orderBy("time")` in 7-day pages; the last page has no upper bound.
- `columnUnits` must equal `station_variables.source_unit` exactly for every mapped field, and `time` must be `UTC`. Any mismatch or missing column fails the whole batch as `parse_error`.
- HTTP 404 whose body contains `Your query produced no matching results` is an empty page, which maps to `no_new_data` and is never retried. Any other 404 is `source_error`.
- **Holyrood's wave direction is stored exactly as the source gives it.** The dataset labelled it "to" (`sea_surface_wave_to_direction`), while St. John's is labelled "from". Nothing is flipped. Each station's convention is carried to the API instead (ADR 0006). The Marine Institute confirmed on Dec 15 that Holyrood's label was an error and the values are "from".

**ECCC SWOB** (`eccc-swob`, base `https://api.weather.gc.ca/`):

- `collections/swob-realtime/items?f=json&url={station}&datetime={since}/..&sortby=date_tm-value&limit=500&offset={n}`. The open-ended `datetime` interval was checked against the live API on Dec 9.
- Every mapped value's `-uom` must equal `source_unit`. A mismatch or a missing `-uom` fails the batch as `parse_error`. A mapped field missing from *every* report in the batch is also `parse_error`, because the format changed. A field missing from some reports counts as a skipped null.
- **One report per observation time:** the report with the latest `processed_date_tm` wins (ties go to the highest id), so an original and its corrections (`cor-value` CCA…) become one row per (station, variable, time). Special reports at off-hour times are kept.
- Each report's id must contain the station id, which guards against a query that returns another station.
- **Wind is the 2-minute average** (`avg_wnd_spd_10m_pst2mts`, `avg_wnd_dir_10m_pst2mts`). CYYT sends the 10-minute average only in its 3-hourly synoptic reports, so migration `UseTwoMinuteEcccWind` switches both ECCC stations (ADR 0003).

**HTTP, per source.** Each adapter has its own typed `HttpClient`, and so its own `AddStandardResilienceHandler` pipeline and circuit breaker:

- **Budget:** 20 seconds **per request**, all attempts and retry delays included (`TotalRequestTimeout`). Each attempt gets 8 seconds. A multi-page backfill spends up to 20 seconds per page.
- **Retries:** 2, exponential backoff from 1 second with jitter, on timeouts, 408, 5xx and network failures only. 404 (ERDDAP's "no results") is never retried or counted as a failure. 429 is not retried either.
- **Circuit breaker:** opens after 3 failed attempts (one fetch and its retries) within 60 seconds and stays open 5 minutes. Within one poll cycle the next station on the same source then fails fast instead of spending another 20 seconds. It closes before the next 15-minute cycle, and other sources are unaffected.
- **Redirects:** automatic redirects are off. `RedirectPolicyHandler` follows at most 3 redirects, only over HTTPS and only to `www.smartatlantic.ca` (ERDDAP) or `api.weather.gc.ca` (ECCC). Any other target is `source_error`, and it is not retried. The handler sits inside the resilience pipeline, so a followed redirect counts against the same budget.
- **User-Agent:** `HarbourWindow/1.0`, plus `(+{contact})` when `Sources:Contact` is configured. The plan asks for the owner's email there. It is configuration (set in the deployment, task 10), not in the public repo.

**Fixtures.** Tests use only recorded responses. Besides the day-one fixtures, these were recorded on Dec 9 in exactly the adapters' query shapes:

| Fixture | Why |
| --- | --- |
| `erddap-SMA_Holyrood_Buoy2-2026-12-08T00-06.json` | All 12 mapped fields (day-one data has 3). Sea temperature and currents are null in every row. |
| `erddap-SMA_st_johns-2026-12-08T00-06.json` | All 12 fields, 12 rows 30 minutes apart, which confirms the St. John's cadence that ADR 0001 had not measured. |
| `eccc-swob-CYYT-2026-12-07T07-13.json` | 12 reports for 9 times: originals and corrections at 07:00, 08:00 and 12:00, plus specials at 11:33 and 12:26. |
| `erddap-SMA_*-info.json` | Dataset metadata: units, direction conventions and the contact address (task 2). |

The recorded corrections change only fields we do not keep. The "latest correction wins" test therefore edits one report's air temperature in memory and checks both directions.

## Open

- ~~SmartAtlantic's answer on Holyrood's wave direction.~~ Answered Dec 15: "from" (ADR 0006).
- ECCC's answer on public display of CYYT (NAV CANADA) data (draft in `docs/outreach/`).
- ~~Migration `UseTwoMinuteEcccWind` not yet applied to Neon.~~ Applied Dec 9; both ECCC stations map to `avg_wnd_spd_10m_pst2mts` / `avg_wnd_dir_10m_pst2mts`.
