# 0010. Station page charts: gaps, Newfoundland time, direction arrows

- Status: accepted
- Date: 2026-12-09

## Context

The station page draws 7-day ECharts lines. The plan asks for breaks where data is missing, a time axis in Newfoundland time and direction labels that follow each source, but does not say what counts as missing, and ECharts has no time zone setting.

## Decision

- **What a gap is.** Two readings further apart than 1.5 × the station's `expectedIntervalSeconds` get a null between them, and `connectNulls` stays off, so the line breaks. 1.5 tolerates report-time jitter (62- or 85-minute steps at hourly stations) but breaks at a single missed report. Each chart's caption counts its gaps.
- **Newfoundland time on any browser.** Each instant is plotted as its Newfoundland wall-clock time (the instant plus the zone's offset at that instant, −3:30 or −2:30) with `useUTC: true`. Daily ticks then fall on Newfoundland midnights whatever the viewer's zone, across NST/NDT changes. The real instant travels with each point, so tooltips print true times ("4:56 PM NST").
- **Range.** `to` is the next whole UTC hour and `from` 168 hours earlier: whole hours as the API requires, the newest readings included, and one query key (and CloudFront cache key) per hour. Pages are followed through `nextCursor`.
- **Directions.** Wind and wave direction are a strip of arrows above their charts, one every 6 hours, always pointing the way the wind or water goes, and labelled with the source's own convention ("Wind direction (from)", "Wave direction (toward)" at Holyrood). Tooltips give the direction at each reading ("from WSW 240°"). Values are never flipped (ADR 0006). Current direction stays in the latest-readings panel: a current chart is not among the four.
- **Charts per kind.** Buoys: significant wave height, wind with gusts, air temperature, air pressure. Land stations: wind, air temperature, air pressure, humidity. A series or chart for a variable the station lacks is dropped.
- **ECharts.** A ~40-line `useECharts` hook creates the chart in an effect and disposes it in the cleanup, so StrictMode's double mount leaves one live chart; option changes go to that chart without recreating it. Only line, scatter, grid, legend, tooltip and the SVG renderer are registered. The station route is lazy-loaded, so the overview does not download ECharts (overview 121 kB gzipped, station chunk 184 kB).
