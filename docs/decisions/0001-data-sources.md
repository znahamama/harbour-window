# 0001. Data sources for Phase 1

- Status: accepted
- Date: 2026-12-08
- Checks run: 2026-12-08, about 03:21 UTC (first run, recorded in `docs/plan.md`) and 04:00 UTC (second run, responses saved in `api/tests/fixtures/`)

## Decision

Phase 1 ingests four stations from two providers:

| Station | Source | Dataset / id | Licence |
| --- | --- | --- | --- |
| Holyrood Buoy 2 | SmartAtlantic ERDDAP, `https://www.smartatlantic.ca/erddap` | `SMA_Holyrood_Buoy2` | CC BY 4.0 |
| St. John's Buoy | SmartAtlantic ERDDAP | `SMA_st_johns` | CC BY 4.0 |
| St. John's West Climate | ECCC `swob-realtime` (OGC API) | `CAJW` (msc_id 8403603), MSC-operated, automatic | ECCC Data Server End-use Licence |
| St. John's International | ECCC `swob-realtime` | `CYYT` (msc_id 8403505), NAV CANADA, staffed | ECCC licence + "Observational data provided by NAV CANADA. All rights reserved." (redistribution still to confirm with ECCC) |

The ERDDAP adapter calls SmartAtlantic's own server directly. CIOOS Atlantic answers the same dataset URLs with an HTTP 302 redirect there, and the adapter never follows a redirect to any other host.

There is no live water level in this project. CHS stays excluded.

## Results

### First run, Dec 8 about 03:21 UTC (from the plan)

- **ECCC:** the St. John's bounding box has only two stations, CAJW and CYYT. CYYT was live (newest observation 03:00 UTC). Units are `°C`, `km/h`, `hPa` and `km`; every value has a `-qa` field (100 on reported values, -1 where the value is null). CYYT carries the NAV CANADA notice above.
- **ERDDAP:** CIOOS Atlantic answered with HTTP 302 redirects to `www.smartatlantic.ca/erddap` (so `curl -s` without `-L` printed nothing). On SmartAtlantic's server Holyrood Buoy 2 was live: newest row 2026-12-08T02:26:40Z, with `surface_temp_avg` null. The "stopped on Dec 5" dates came from the CIOOS mirror's metadata, not from the buoys.

### Second run, Dec 8 04:00:33 UTC

| # | Request | HTTP | Result | Live? | Fixture |
| --- | --- | --- | --- | --- | --- |
| 1 | ECCC newest, CYYT | 200 | newest `date_tm-value` 2026-12-08T03:00:00Z (1 h old) | yes | `eccc-swob-CYYT-latest.json` |
| 1 | ECCC newest, CAJW | 200 | found by `url=CAJW` (no `msc_id` fallback needed); newest 2026-12-08T03:00:00Z | yes | `eccc-swob-CAJW-latest.json` |
| 4 | St. John's buoy newest | 200 | 2026-12-08T03:30:01Z, `wave_ht_sig` 2.4 m, `wind_spd_avg` 4.8 m s-1, `surface_temp_avg` 3.8 degree_C | yes (30 min old) | `erddap-st-johns-latest.json` |
| 5 | Empty result on purpose | **404** | ERDDAP's standard no-match error (below) | n/a | `erddap-holyrood-empty-result.http.txt` |
| 6 | Holyrood cadence, last 3 days | 200 | 72 rows, one every **60 minutes** at :26:40, no gaps; newest 2026-12-08T03:26:40Z | yes (34 min old) | `erddap-holyrood-cadence-3days.csv` |
| 7 | St. John's tide station | 200 | newest 2021-09-15T16:44:54Z, `tide_ht_avg` 2.259 m | no (stale, as expected) | `erddap-st-johns-wharf-latest.csv` |

Each fixture has a matching `*.headers.txt` with the response headers (request 5 keeps headers and body together in one file). Servers seen: ERDDAP 2.31.1 on SmartAtlantic; pygeoapi 0.20.0 on `api.weather.gc.ca`.

Request 5's exact body (status 404, `content-type: text/plain;charset=UTF-8`, `content-description: dods-error`):

```
Error {
    code=404;
    message="Not Found: Your query produced no matching results. (No data matches time>=\"1.796702448E9\" because the String variable's source min=\"2018-08-29T17:53:00Z\", max=\"2026-12-08T03:26:40Z\", and hasNaN=false.)";
}
```

The adapter maps an HTTP 404 whose body contains `Your query produced no matching results` to `no_new_data`. Any other 404 is a `source_error`.

### Units seen

| Source | Field | Unit as stated |
| --- | --- | --- |
| ERDDAP (St. John's buoy) | `time`, `wave_ht_sig`, `wind_spd_avg`, `surface_temp_avg` | `UTC`, `m`, `m s-1`, `degree_C` |
| ERDDAP (tide) | `tide_ht_avg` | `m` |
| ECCC (both) | `air_temp`, `dwpt_temp` | `°C` |
| ECCC (both) | `avg_wnd_spd_10m_pst10mts`, `avg_wnd_spd_10m_pst2mts` | `km/h` |
| ECCC (both) | `avg_wnd_dir_10m_pst10mts` | `°` |
| ECCC (both) | `stn_pres`, `mslp` | `hPa` |
| ECCC (both) | `rel_hum` | `%` |
| ECCC (CYYT only) | `vis` | `km` |
| ECCC (CYYT only) | `altmetr_setng` | `inHg` |

### Other things the fixtures show

- **CAJW is strictly hourly**, on the hour, and appears about 5 minutes after the hour (`processed_date_tm` 03:05:28 for the 03:00 report). It reports more fields than CYYT, including 1-hour wind averages (`avg_wnd_spd_10m_pst1hr`) and per-value `-data_flag` fields. It has 28 `-qa` fields against CYYT's 30.
- **CYYT is hourly plus special reports**: the last 30 reports include unscheduled ones (02:26, 02:33, 00:06, 23:10, 13:32, 12:26, 11:33). It also returns **two reports with the same `date_tm-value`** (12:00 and 08:00 each appear twice), : an original report (`cor-value` `orig`, id `...-MAN-swob.xml`) and a correction (`cor-value` `CCA`, id `...-MAN-COR1-swob.xml`) processed a minute or so later. The adapter must keep one row per (station, variable, time), preferring the latest correction (highest `processed_date_tm`), before the upsert: Postgres rejects an `insert ... on conflict do update` that touches the same key twice in one statement.
- **Nulls are literal JSON `null`** in ECCC (for example `max_wnd_gst_spd_10m_pst10mts`, `vert_vis`, `snw_dpth` at CYYT); they are rejected rows, as the plan says.
- **ERDDAP's `time` is a String variable** at the source (per the request 5 error). `time>=...` constraints and `orderByMax("time")` still work.

## Cadence and freshness (approved Dec 8)

Holyrood Buoy 2 reports **hourly, not every 10 minutes** as the plan first assumed: over the last 3 days every row is at :26:40. A 60-minute `stale_after` would have flipped its badge `live → stale → live` every hour, because a reading is already about 34 minutes old when it is fetched and the next one only appears after the following :26:40.

| Station | `expected_interval` | `stale_after` |
| --- | --- | --- |
| Holyrood Buoy 2 | 1 hour | 2 hours |
| St. John's Buoy | 30 minutes | 60 minutes (unchanged) |
| St. John's West Climate (CAJW) | 1 hour | 2 hours |
| St. John's International (CYYT) | 1 hour | 2 hours |

Consequences, already applied to `docs/plan.md`:

- Rows per year: Holyrood 12 × 8,760 = 105,120 (not 630,720), so the Phase 1 total is **≈ 420,480 rows, about 48 MB a year** (not 946,080 and 115 MB).
- The 31-day in-memory window holds about 36,000 values (not 85,000).
- The API example's `expectedIntervalSeconds` for Holyrood is 3600 and its `staleAfterSeconds` 7200.
- The `/observations` `limit` default of 2000 stays; 7 days at the fastest cadence (30 minutes) is 336 points.

## ECCC duplicate timestamps (decided Dec 8)

CYYT sends extra (special) reports between the hourly ones, and corrected reports that repeat an earlier report's timestamp (`cor-value` `CCA`, id `...-COR1-swob.xml`). The ECCC adapter therefore keeps **one row per (station, variable, observed time), taking the latest correction** (highest `processed_date_tm`) before the upsert. Without this, a batch could hold the same key twice, and Postgres rejects an `insert ... on conflict do update` that touches one row twice in a single statement. Special reports at off-hour times are kept as ordinary observations.

The St. John's buoy's 30-minute cadence was not re-measured (request 4 returns only the newest row); its newest timestamp, 03:30:01, fits the documented cadence.

## Still open

- Confirm with ECCC that public redistribution of CYYT (NAV CANADA) data is allowed before 1.0. If not, drop CYYT and keep CAJW.
- The CIOOS redirect (request 3) was not re-run; it was confirmed in the first run.
