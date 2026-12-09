# 0005. St. John's International (CYYT) stays, with NAV CANADA's notice

- Status: accepted
- Date: 2026-12-09

## Context

CYYT's SWOB observations come from NAV CANADA (`data_pvdr` "NAV CANADA") and carry the notice "Observational data provided by NAV CANADA. All rights reserved." (`data_attrib_not`). ECCC's Data Server End-use Licence covers ECCC's data, but it is not clear that it covers redistributing NAV CANADA's. ECCC was asked on Dec 9 (draft: `docs/outreach/2026-12-09-eccc-cyyt-redistribution.txt`, to `ECWeather-Meteo@ec.gc.ca`). There is no answer yet.

## Decision

- **CYYT stays active.** The licence question is open, and the site is free and non-commercial. It shows the notice wherever CYYT data appears and offers no bulk download.
- **The notice appears wherever CYYT data does:**
  - **API:** the `notice` field of CYYT's station objects (`/v1/stations`, `/v1/stations/{code}`), the `source` object in its `/latest` and `/observations` responses, and `stationNotices` in `/v1/sources`.
  - **UI:** its station card and its station page.
  - **Text:** exactly as the data carries it.

  Its attribution text also ends with the notice (`stations.attribution`, ADR 0003).
- **One switch, no migration:** `Stations:IncludeNavCanadaStations` (env `Stations__IncludeNavCanadaStations=false`) removes NAV CANADA stations from `StationCatalog`. That stops polling and serving them, and drops their notice from `/v1/sources`. Stored rows stay in the database. NAV CANADA stations and the notice text are defined once, in `NavCanada` (Infrastructure).

## Consequences

- If ECCC or NAV CANADA says no, set the switch, redeploy, and update this ADR. CAJW keeps the dashboard's land weather.
- Tasks 7 and 9 must wire the notice into the endpoints and pages listed above. `StationCatalog` already provides `CatalogStation.Notice`.

## Open

- ECCC's answer, or NAV CANADA's if ECCC redirects the question.
