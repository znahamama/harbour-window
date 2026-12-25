import { describe, expect, it } from 'vitest'
import type { Freshness, LatestValue, StationVariable } from '../../api/generated'
import { buildReadings } from './readings'

const AT = '2026-12-09T12:26:40Z'
const fresh: Freshness = {
  status: 'live', lastObservationAt: AT, ageSeconds: 600, staleAfterSeconds: 7200, lastPollAt: AT, lastPollStatus: 'ok',
}
const variable = (code: string, unit = 'm/s', direction: string | null = null): StationVariable => ({ code, name: code, unit, direction })
const value = (variable: string, v: number, observedAt = AT, direction: string | null = null): LatestValue =>
  ({ variable, unit: '', direction, value: v, observedAt })

describe('buildReadings', () => {
  it('shows wind in whole knots and the direction it blows from', () => {
    const { wind } = buildReadings(
      [variable('wind_speed_avg'), variable('wind_speed_max'), variable('wind_direction', 'deg', 'from')],
      [value('wind_speed_avg', 9), value('wind_speed_max', 12.7), value('wind_direction', 240, AT, 'from')],
      fresh,
    )
    expect(wind?.speed).toMatchObject({ state: 'value', text: '17 kn' })
    expect(wind?.gust).toMatchObject({ state: 'value', text: '25 kn' })
    expect(wind?.direction).toMatchObject({ state: 'value', text: 'WSW 240°', directionNote: 'from' })
  })

  it('marks a variable the station has but the latest response lacks as no recent data', () => {
    const { groups } = buildReadings(
      [variable('air_temperature', 'degC'), variable('sea_surface_temperature', 'degC')],
      [value('air_temperature', 2.1)],
      fresh,
    )
    const rows = groups.flatMap((g) => g.rows)
    expect(rows.find((r) => r.code === 'air_temperature')?.reading).toMatchObject({ state: 'value', text: '2.1 °C' })
    expect(rows.find((r) => r.code === 'sea_surface_temperature')?.reading).toEqual({ state: 'no-recent-data', lastObservedAt: null })
  })

  it('marks a value that stopped long before the station newest reading as no recent data, keeping its time', () => {
    const old = '2026-12-09T09:00:00Z' // 3 h 27 min before AT, past the 2 h limit
    const edge = '2026-12-09T10:26:40Z' // exactly 2 h before: still current
    const { groups } = buildReadings(
      [variable('wave_height_max', 'm'), variable('wave_height_significant', 'm')],
      [value('wave_height_max', 0.4, old), value('wave_height_significant', 0.2, edge)],
      fresh,
    )
    const [sea] = groups
    expect(sea.rows[0].reading).toMatchObject({ state: 'value', text: '0.2 m' })
    expect(sea.rows[1].reading).toEqual({ state: 'no-recent-data', lastObservedAt: old })
  })

  it('keeps a stale station last values: the badge, not each row, says the station is behind', () => {
    const stale = { ...fresh, status: 'stale', lastObservationAt: '2026-12-01T00:00:00Z' }
    const { groups } = buildReadings([variable('air_temperature', 'degC')], [value('air_temperature', 4, '2026-12-01T00:00:00Z')], stale)
    expect(groups[0].rows[0].reading.state).toBe('value')
  })

  it('labels each direction in its own convention, never flipping it', () => {
    const { groups } = buildReadings(
      [variable('wave_direction', 'deg', 'from'), variable('current_direction_surface', 'deg', 'to')],
      [value('wave_direction', 357, AT, 'from'), value('current_direction_surface', 227, AT, 'to')],
      fresh,
    )
    expect(groups[0].rows.map((r) => r.reading)).toMatchObject([
      { text: 'N 357°', directionNote: 'from' },
      { text: 'SW 227°', directionNote: 'toward' },
    ])
  })

  it('groups air before sea, in card order, and puts unknown variables in Other', () => {
    const { groups } = buildReadings(
      [variable('wave_height_significant', 'm'), variable('air_pressure', 'hPa'), variable('air_temperature', 'degC'), variable('visibility', 'km')],
      [value('visibility', 12)],
      fresh,
    )
    expect(groups.map((g) => [g.title, g.rows.map((r) => r.code)])).toEqual([
      ['Air', ['air_temperature', 'air_pressure']],
      ['Sea', ['wave_height_significant']],
      ['Other', ['visibility']],
    ])
    expect(groups[2].rows[0].reading).toMatchObject({ text: '12 km' })
  })

  it('shows slow currents in knots with two decimals', () => {
    const { groups } = buildReadings([variable('current_speed_surface')], [value('current_speed_surface', 0.026)], fresh)
    expect(groups[0].rows[0].reading).toMatchObject({ text: '0.05 kn' })
  })
})
