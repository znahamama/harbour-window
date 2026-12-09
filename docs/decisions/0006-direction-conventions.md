# 0006. Direction conventions are carried, not converted

- Status: accepted
- Date: 2026-12-09

## Context

SmartAtlantic's two buoy datasets label wave direction differently:

| Dataset | `wave_dir_avg` long_name | standard_name |
| --- | --- | --- |
| `SMA_Holyrood_Buoy2` | Sea Surface Wave To Direction | `sea_surface_wave_to_direction` |
| `SMA_st_johns` | Sea Surface Wave From Direction | `sea_surface_wave_from_direction` |

Wind direction is "from" on both buoys, and surface current direction (`sea_water_velocity_to_direction`) is "to" on both. ECCC's SWOB wind direction is not labelled in the response; it is the WMO surface-report convention, "from". SmartBay was emailed on Dec 9 to confirm the Holyrood label.

## Decision

- **No 180° conversion.** Values are stored and served exactly as the source gives them.
- **Each station's convention is data:** `station_variables.direction_convention` is `from` or `to` for direction variables and null otherwise, with a check constraint. It is set from each source's own labels (migration `AddDirectionConvention`).
- **The API passes it through:** each direction variable in a station's variable metadata carries `"direction": "from" | "to"`, and the UI labels the value from it ("from" / "toward"). `StationCatalog` exposes it as `CatalogVariable.DirectionConvention`.

## Open

- **SmartBay's answer.** If Holyrood's "to" label is right, nothing changes: the API already says "to". If the label is wrong, update the convention with a migration. Every stored value stays correct either way, because none were flipped.
