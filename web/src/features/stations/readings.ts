import type { Freshness, LatestValue, StationVariable } from '../../api/generated'
import { compassPoint, toKnots } from '../../lib/format'

// Turns the API's latest values into what a station card shows. Pure, so it is tested without React.

export type GroupTitle = 'Air' | 'Sea' | 'Other'

export type Reading =
  | { state: 'value'; text: string; value: number; observedAt: string; directionNote?: string }
  | { state: 'no-recent-data'; lastObservedAt: string | null }

export interface Row {
  code: string
  label: string
  reading: Reading
}

export interface Wind {
  speed: Reading
  gust: Reading | null
  direction: Reading | null
}

export interface StationReadings {
  wind: Wind | null
  groups: { title: GroupTitle; rows: Row[] }[]
}

interface Display {
  label: string
  group: GroupTitle
  format: (value: number) => string
  bearing?: boolean
}

const oneDecimal = (unit: string) => (v: number) => `${v.toFixed(1)} ${unit}`
const knots = (v: number) => {
  const kn = toKnots(v)
  return `${kn < 1 ? kn.toFixed(2) : kn.toFixed(1)} kn`
}
// Wind in whole knots, as marine forecasts give it; currents are slow, so they keep decimals.
const windKnots = (v: number) => `${Math.round(toKnots(v))} kn`
const bearing = (v: number) => `${compassPoint(v)} ${Math.round(v)}°`

// Order here is the order on the card.
const DISPLAY: Record<string, Display> = {
  air_temperature: { label: 'Air temperature', group: 'Air', format: oneDecimal('°C') },
  dew_point_temperature: { label: 'Dew point', group: 'Air', format: oneDecimal('°C') },
  relative_humidity: { label: 'Humidity', group: 'Air', format: (v) => `${Math.round(v)}%` },
  air_pressure: { label: 'Pressure', group: 'Air', format: oneDecimal('hPa') },
  sea_surface_temperature: { label: 'Water temperature', group: 'Sea', format: oneDecimal('°C') },
  wave_height_significant: { label: 'Waves (significant)', group: 'Sea', format: oneDecimal('m') },
  wave_height_max: { label: 'Highest wave', group: 'Sea', format: oneDecimal('m') },
  wave_period_max: { label: 'Wave period', group: 'Sea', format: (v) => `${v < 10 ? v.toFixed(1) : v.toFixed(0)} s` },
  wave_direction: { label: 'Wave direction', group: 'Sea', format: bearing, bearing: true },
  current_speed_surface: { label: 'Surface current', group: 'Sea', format: knots },
  current_direction_surface: { label: 'Current direction', group: 'Sea', format: bearing, bearing: true },
}

const WIND_SPEED = 'wind_speed_avg'
const WIND_GUST = 'wind_speed_max'
const WIND_DIRECTION = 'wind_direction'
const WIND_CODES = new Set([WIND_SPEED, WIND_GUST, WIND_DIRECTION])
const GROUP_ORDER: GroupTitle[] = ['Air', 'Sea', 'Other']

/** "from" or "toward", exactly as the source labels the direction (never flipped). */
export function directionNote(direction: string | null | undefined): string | undefined {
  if (direction === 'from') return 'from'
  if (direction === 'to') return 'toward'
  return undefined
}

/**
 * A value is "no recent data" when the latest response has none for it, or when it stopped well before the
 * station's newest reading (older than that reading minus staleAfterSeconds): variables at one station can
 * stop independently. A station that is stale as a whole keeps showing its last values; its badge says so.
 */
function toReading(
  value: LatestValue | undefined,
  freshness: Freshness,
  format: (v: number) => string,
): Reading {
  if (!value) {
    return { state: 'no-recent-data', lastObservedAt: null }
  }

  if (freshness.lastObservationAt) {
    const newest = Date.parse(freshness.lastObservationAt)
    if (Date.parse(value.observedAt) < newest - freshness.staleAfterSeconds * 1000) {
      return { state: 'no-recent-data', lastObservedAt: value.observedAt }
    }
  }

  return {
    state: 'value',
    text: format(value.value),
    value: value.value,
    observedAt: value.observedAt,
    directionNote: directionNote(value.direction),
  }
}

export function buildReadings(
  variables: StationVariable[],
  values: LatestValue[],
  freshness: Freshness,
): StationReadings {
  const byCode = new Map(values.map((v) => [v.variable, v]))
  // The station's own variable list says what to expect; a value for anything else is shown too.
  const codes = [...new Set([...variables.map((v) => v.code), ...values.map((v) => v.variable)])]
  const names = new Map(variables.map((v) => [v.code, v]))

  const wind = codes.includes(WIND_SPEED) || codes.includes(WIND_DIRECTION)
    ? {
        speed: toReading(byCode.get(WIND_SPEED), freshness, windKnots),
        gust: codes.includes(WIND_GUST) ? toReading(byCode.get(WIND_GUST), freshness, windKnots) : null,
        direction: codes.includes(WIND_DIRECTION) ? toReading(byCode.get(WIND_DIRECTION), freshness, bearing) : null,
      }
    : null

  const known = Object.keys(DISPLAY)
  const rows = codes
    .filter((code) => !WIND_CODES.has(code))
    .sort((a, b) => rank(a) - rank(b))
    .map((code) => {
      const display: Display = DISPLAY[code] ?? {
        label: names.get(code)?.name ?? code,
        group: 'Other',
        format: (v: number) => `${v} ${names.get(code)?.unit ?? byCode.get(code)?.unit ?? ''}`.trim(),
      }
      return { group: display.group, row: { code, label: display.label, reading: toReading(byCode.get(code), freshness, display.format) } }
    })

  function rank(code: string): number {
    const index = known.indexOf(code)
    return index === -1 ? known.length : index
  }

  const groups = GROUP_ORDER
    .map((title) => ({ title, rows: rows.filter((r) => r.group === title).map((r) => r.row) }))
    .filter((g) => g.rows.length > 0)

  return { wind, groups }
}
