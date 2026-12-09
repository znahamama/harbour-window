import { describe, expect, it } from 'vitest'
import { directionArrows, directionLabel, gapThresholdMs, hourlyRange, wallClockMs, withGaps } from './series'

const NST = 'America/St_Johns'
const p = (t: string, v: number) => ({ t, v })

describe('hourlyRange', () => {
  it('ends at the next whole UTC hour and starts 168 hours earlier', () => {
    expect(hourlyRange(new Date('2026-12-09T13:30:12.345Z'))).toEqual({ from: '2026-12-02T14:00:00Z', to: '2026-12-09T14:00:00Z' })
  })

  it('moves on at the hour, not before', () => {
    expect(hourlyRange(new Date('2026-12-09T13:59:59.999Z')).to).toBe('2026-12-09T14:00:00Z')
    expect(hourlyRange(new Date('2026-12-09T14:00:00Z')).to).toBe('2026-12-09T15:00:00Z')
  })
})

describe('withGaps', () => {
  const hourly = gapThresholdMs(3600)

  it('breaks the line with a null at a missed hourly report', () => {
    const { data, gaps } = withGaps([p('2026-12-09T10:00:00Z', 1), p('2026-12-09T12:00:00Z', 2)], hourly)
    expect(gaps).toBe(1)
    expect(data).toEqual([
      { t: Date.parse('2026-12-09T10:00:00Z'), v: 1 },
      { t: Date.parse('2026-12-09T11:00:00Z'), v: null },
      { t: Date.parse('2026-12-09T12:00:00Z'), v: 2 },
    ])
  })

  it('does not break at jitter in report times (62 or 85 minutes apart)', () => {
    const { data, gaps } = withGaps(
      [p('2026-12-09T10:00:00Z', 1), p('2026-12-09T11:02:00Z', 2), p('2026-12-09T12:27:00Z', 3)],
      hourly,
    )
    expect(gaps).toBe(0)
    expect(data.every((d) => d.v !== null)).toBe(true)
  })

  it('puts one break in a long outage and applies the transform to values only', () => {
    const { data, gaps } = withGaps([p('2026-12-01T00:00:00Z', 1), p('2026-12-04T00:00:00Z', 2)], hourly, (v) => v * 10)
    expect(gaps).toBe(1)
    expect(data.map((d) => d.v)).toEqual([10, null, 20])
  })
})

describe('wallClockMs', () => {
  it('shifts by −3:30 in NST and −2:30 in NDT, so midnight there is midnight on the chart', () => {
    expect(new Date(wallClockMs(Date.parse('2026-12-09T03:30:00Z'), NST)).toISOString()).toBe('2026-12-09T00:00:00.000Z')
    expect(new Date(wallClockMs(Date.parse('2026-07-09T02:30:00Z'), NST)).toISOString()).toBe('2026-07-09T00:00:00.000Z')
  })
})

describe('direction arrows', () => {
  it('labels each reading in the source convention, never flipped', () => {
    expect(directionLabel(240, 'from')).toBe('from WSW 240°')
    expect(directionLabel(357, 'to')).toBe('toward N 357°')
    expect(directionLabel(90, null)).toBe('E 90°')
  })

  it('points a "from" arrow downwind and a "toward" arrow along its bearing', () => {
    const [from] = directionArrows([p('2026-12-09T12:00:00Z', 240)], 'from')
    const [toward] = directionArrows([p('2026-12-09T12:00:00Z', 60)], 'to')
    // ECharts rotates counterclockwise; both travel toward 060°.
    expect(from.rotate).toBe(-60)
    expect(toward.rotate).toBe(-60)
    expect(from.label).toBe('from WSW 240°')
    expect(toward.label).toBe('toward ENE 60°')
  })

  it('keeps one arrow per 6-hour block', () => {
    const hourly = Array.from({ length: 24 }, (_, h) => p(`2026-12-09T${String(h).padStart(2, '0')}:00:00Z`, h * 10))
    expect(directionArrows(hourly, 'from').map((a) => new Date(a.t).getUTCHours())).toEqual([0, 6, 12, 18])
  })
})
