# 0006. Direction conventions are carried, not converted

- Status: accepted; Holyrood's wave direction resolved 2026-12-15
- Date: 2026-12-09, updated 2026-12-24

## Context

On Dec 9, SmartAtlantic's two buoy datasets labelled wave direction differently:

| Dataset | `wave_dir_avg` long_name | standard_name |
| --- | --- | --- |
| `SMA_Holyrood_Buoy2` | Sea Surface Wave To Direction | `sea_surface_wave_to_direction` |
| `SMA_st_johns` | Sea Surface Wave From Direction | `sea_surface_wave_from_direction` |

Wind direction is "from" on both buoys, and surface current direction (`sea_water_velocity_to_direction`) is "to" on both. ECCC's SWOB wind direction is not labelled in the response; it is the WMO surface-report convention, "from". SmartBay was emailed on Dec 9 to confirm the Holyrood label.

## Decision

- **No 180° conversion.** Values are stored and served exactly as the source gives them.
- **Each station's convention is data:** `station_variables.direction_convention` is `from` or `to` for direction variables and null otherwise, with a check constraint. It was first set from each source's own labels (migration `AddDirectionConvention`), then corrected for Holyrood's waves (see Resolved).
- **The API passes it through:** each direction variable in a station's variable metadata carries `"direction": "from" | "to"`, and the UI labels the value from it ("from" / "toward"). `StationCatalog` exposes it as `CatalogVariable.DirectionConvention`.

## Resolved: Holyrood's wave direction is "from"

- **Answer.** On Dec 15, 2026, Scott Bruce, Ocean Data Specialist at the Marine Institute, confirmed for SmartAtlantic that Holyrood Buoy 2's wave direction is "from". The "to" in the ERDDAP metadata was an error in the metadata, not in the values.
- **Change.** Migration `CorrectHolyroodWaveDirection` sets `direction_convention` to `from` for Holyrood's `wave_direction`. Applied to Neon on Dec 24. No observation changes: the stored values were always "from". On the station page, Holyrood's wave arrows now point the opposite way, because they are drawn in the direction of travel.
- **SmartAtlantic has corrected the label.** When checked on Dec 24, the live metadata said "Sea Surface Wave From Direction" (`sea_surface_wave_from_direction`), and Holyrood was still ingesting normally. A label change cannot fail a poll: ingestion checks only column names and `columnUnits` in the data response, never `long_name` or `standard_name`. A unit test covers both labels.
- **Fixtures.** `erddap-SMA_Holyrood_Buoy2-info.json` keeps the "to" label: it is the metadata as recorded on Dec 8, and no test reads the label.
