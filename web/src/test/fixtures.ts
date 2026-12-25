import { http, HttpResponse } from 'msw'
import type {
  Freshness,
  LatestResponse,
  ObservationsResponse,
  SourceList,
  StationDetail,
  StationList,
  StationSummary,
  StationVariable,
} from '../api/generated'

// Canned API responses modelled on real ones from 2026-12-09, plus a stale, an offline and a never-reported
// station, so every freshness state and the per-value "no recent data" state appear on one page.

export const NOW = new Date('2026-12-09T13:30:00Z') // 10:00 AM NST

const ERDDAP = {
  attribution: 'Marine Institute, Memorial University of Newfoundland (SmartAtlantic), licensed under CC BY 4.0. Units converted by Harbour Window.',
  licence: 'CC BY 4.0',
  licenceUrl: 'https://creativecommons.org/licenses/by/4.0/',
  notice: null,
}
const NAV_CANADA = 'Observational data provided by NAV CANADA. All rights reserved.'
const SWOB = {
  attribution: 'Data Source: Environment and Climate Change Canada. Contains information licenced under the Data Server End-use Licence of Environment and Climate Change Canada. Units converted by Harbour Window.',
  licence: 'ECCC Data Server End-use Licence',
  licenceUrl: 'https://eccc-msc.github.io/open-data/licence/readme_en/',
  notice: null,
}

function freshness(status: string, lastObservationAt: string | null, staleAfterSeconds = 7200): Freshness {
  return {
    status,
    lastObservationAt,
    ageSeconds: lastObservationAt ? Math.round((NOW.getTime() - Date.parse(lastObservationAt)) / 1000) : null,
    staleAfterSeconds,
    lastPollAt: '2026-12-09T13:30:00.013Z',
    lastPollStatus: 'no_new_data',
  }
}

function v(code: string, unit: string, direction: string | null = null): StationVariable {
  return { code, name: code, unit, direction }
}

const BUOY_VARIABLES = [
  v('wind_speed_avg', 'm/s'), v('wind_speed_max', 'm/s'), v('wind_direction', 'deg', 'from'),
  v('air_temperature', 'degC'), v('air_pressure', 'hPa'), v('sea_surface_temperature', 'degC'),
  v('wave_height_significant', 'm'), v('wave_height_max', 'm'), v('wave_period_max', 's'),
  v('wave_direction', 'deg', 'from'), v('current_speed_surface', 'm/s'), v('current_direction_surface', 'deg', 'to'),
]
const LAND_VARIABLES = [
  v('wind_speed_avg', 'm/s'), v('wind_direction', 'deg', 'from'), v('air_temperature', 'degC'),
  v('air_pressure', 'hPa'), v('dew_point_temperature', 'degC'), v('relative_humidity', '%'),
]

interface Fixture {
  summary: StationSummary
  variables: StationVariable[]
  latest: LatestResponse
}

function station(
  code: string, name: string, kind: string, source: string, f: Freshness, variables: StationVariable[],
  values: LatestResponse['values'], notice: string | null = null,
): Fixture {
  const summary = { code, name, kind, latitude: 47.5, longitude: -52.7, timeZone: 'America/St_Johns', source, notice, freshness: f }
  const dataSource = source === 'eccc-swob' ? { ...SWOB, notice, attribution: notice ? `${SWOB.attribution} ${notice}` : SWOB.attribution } : ERDDAP
  return { summary, variables, latest: { station: code, source: dataSource, freshness: f, values } }
}

const HOLYROOD_AT = '2026-12-09T12:26:40Z'
const CYYT_AT = '2026-12-09T13:00:00Z'

export const STATIONS: Fixture[] = [
  // Holyrood: live, but its water temperature and current sensors send nothing.
  station('holyrood-buoy-2', 'Holyrood Buoy 2', 'buoy', 'smartatlantic-erddap', freshness('live', HOLYROOD_AT), BUOY_VARIABLES, [
    { variable: 'wind_speed_avg', unit: 'm/s', direction: null, value: 9, observedAt: HOLYROOD_AT },
    { variable: 'wind_speed_max', unit: 'm/s', direction: null, value: 12.7, observedAt: HOLYROOD_AT },
    { variable: 'wind_direction', unit: 'deg', direction: 'from', value: 240, observedAt: HOLYROOD_AT },
    { variable: 'air_temperature', unit: 'degC', direction: null, value: 2.1, observedAt: HOLYROOD_AT },
    { variable: 'air_pressure', unit: 'hPa', direction: null, value: 1010.5, observedAt: HOLYROOD_AT },
    { variable: 'wave_height_significant', unit: 'm', direction: null, value: 0.2, observedAt: HOLYROOD_AT },
    { variable: 'wave_height_max', unit: 'm', direction: null, value: 0.4, observedAt: HOLYROOD_AT },
    { variable: 'wave_period_max', unit: 's', direction: null, value: 2.1, observedAt: HOLYROOD_AT },
    { variable: 'wave_direction', unit: 'deg', direction: 'from', value: 357, observedAt: HOLYROOD_AT },
  ]),
  // A stale buoy, to show the amber badge.
  station('st-johns-buoy', "St. John's Buoy", 'buoy', 'smartatlantic-erddap', freshness('stale', '2026-12-09T10:00:01Z', 3600), BUOY_VARIABLES, [
    { variable: 'wind_speed_avg', unit: 'm/s', direction: null, value: 9.3, observedAt: '2026-12-09T10:00:01Z' },
  ]),
  station('st-johns-international', "St. John's International", 'land', 'eccc-swob', freshness('live', CYYT_AT), LAND_VARIABLES, [
    { variable: 'wind_speed_avg', unit: 'm/s', direction: null, value: 10.388888888888888, observedAt: CYYT_AT },
    { variable: 'wind_direction', unit: 'deg', direction: 'from', value: 262, observedAt: CYYT_AT },
    { variable: 'air_temperature', unit: 'degC', direction: null, value: 1.3, observedAt: CYYT_AT },
    { variable: 'air_pressure', unit: 'hPa', direction: null, value: 1009.4, observedAt: CYYT_AT },
    { variable: 'dew_point_temperature', unit: 'degC', direction: null, value: -5.1, observedAt: CYYT_AT },
    { variable: 'relative_humidity', unit: '%', direction: null, value: 63, observedAt: CYYT_AT },
  ], NAV_CANADA),
  station('st-johns-west-climate', "St. John's West Climate", 'land', 'eccc-swob', freshness('offline', '2026-12-01T13:00:00Z'), LAND_VARIABLES, [
    { variable: 'air_temperature', unit: 'degC', direction: null, value: 4.2, observedAt: '2026-12-01T13:00:00Z' },
  ]),
  station('argentia-buoy', 'Argentia Buoy', 'buoy', 'smartatlantic-erddap', freshness('unknown', null), BUOY_VARIABLES, []),
]

export const SOURCES: SourceList = {
  items: [
    { code: 'smartatlantic-erddap', name: 'SmartAtlantic ERDDAP', ...ERDDAP },
    { code: 'eccc-swob', name: 'ECCC SWOB real-time observations', ...SWOB },
  ],
  stationNotices: [{ station: 'st-johns-international', notice: NAV_CANADA }],
}

function find(code: unknown): Fixture | undefined {
  return STATIONS.find((s) => s.summary.code === code)
}

const HOUR = 3_600_000

/** Hours, counted from the start of the requested range, with no reading: one 6-hour hole at Holyrood. */
export const HOLYROOD_MISSING_HOURS = [40, 41, 42, 43, 44, 45]

const SERIES_VALUES: Record<string, number> = {
  wind_speed_avg: 9, wind_speed_max: 12.7, wind_direction: 240, wave_height_significant: 0.6, wave_direction: 357,
  air_temperature: 2.1, air_pressure: 1010.5, relative_humidity: 63,
}

/** Hourly readings over the requested range, up to NOW, as /observations returns them. */
export function observations(code: string, variable: string, from: string, to: string): ObservationsResponse {
  const s = find(code)!
  const start = Date.parse(from)
  const end = Math.min(Date.parse(to), NOW.getTime())
  const items = []
  for (let t = start, i = 0; t < end; t += HOUR, i++) {
    if (code === 'holyrood-buoy-2' && HOLYROOD_MISSING_HOURS.includes(i)) continue
    items.push({ t: new Date(t).toISOString().replace('.000Z', 'Z'), v: (SERIES_VALUES[variable] ?? 1) + (i % 5) / 10 })
  }

  const declared = s.variables.find((v) => v.code === variable)!
  return {
    station: code,
    variable: { code: variable, unit: declared.unit, direction: declared.direction },
    source: s.latest.source,
    from,
    to,
    items,
    nextCursor: null,
  }
}

const notFound = () => HttpResponse.json({ title: 'Not Found', status: 404 }, { status: 404 })

export const handlers = [
  http.get('*/v1/stations', () => HttpResponse.json<StationList>({ items: STATIONS.map((s) => s.summary) })),
  http.get('*/v1/stations/:code', ({ params }) => {
    const s = find(params.code)
    return s
      ? HttpResponse.json<StationDetail>({ ...s.summary, expectedIntervalSeconds: 3600, variables: s.variables })
      : notFound()
  }),
  http.get('*/v1/stations/:code/latest', ({ params }) => {
    const s = find(params.code)
    return s ? HttpResponse.json<LatestResponse>(s.latest) : notFound()
  }),
  http.get('*/v1/stations/:code/observations', ({ params, request }) => {
    const url = new URL(request.url)
    const s = find(params.code)
    const variable = url.searchParams.get('variable') ?? ''
    if (!s || !s.variables.some((v) => v.code === variable)) return notFound()
    return HttpResponse.json<ObservationsResponse>(
      observations(s.summary.code, variable, url.searchParams.get('from')!, url.searchParams.get('to')!),
    )
  }),
  http.get('*/v1/sources', () => HttpResponse.json<SourceList>(SOURCES)),
]
