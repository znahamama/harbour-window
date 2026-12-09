import { describe, expect, it } from 'vitest'
import { compassPoint, formatAge, formatPosition, formatStationTime, toKnots } from './format'

const NST = 'America/St_Johns'

describe('toKnots', () => {
  it('converts metres per second at 3600/1852', () => {
    expect(toKnots(1852 / 3600)).toBeCloseTo(1, 10)
    expect(toKnots(9)).toBeCloseTo(17.49, 2)
  })
})

describe('compassPoint', () => {
  it.each([
    [0, 'N'], [11.24, 'N'], [11.25, 'NNE'], [240, 'WSW'], [262, 'W'], [348.75, 'N'], [359, 'N'], [360, 'N'], [-90, 'W'],
  ])('%s° is %s', (deg, point) => expect(compassPoint(deg)).toBe(point))
})

describe('formatStationTime', () => {
  const now = new Date('2026-12-09T21:00:00Z')

  it('gives "4:56 PM NST" for today in Newfoundland', () => {
    expect(formatStationTime('2026-12-09T20:26:40Z', NST, now)).toBe('4:56 PM NST')
  })

  it('uses NDT in summer', () => {
    expect(formatStationTime('2026-07-09T20:26:40Z', NST, new Date('2026-07-09T21:00:00Z'))).toBe('5:56 PM NDT')
  })

  it('puts the date first when the reading is not from today there', () => {
    expect(formatStationTime('2026-12-03T20:26:40Z', NST, now)).toBe('Dec 3, 4:56 PM NST')
  })

  it('judges "today" in the station time zone, not UTC', () => {
    // 02:00 UTC on the 10th is still the evening of the 9th in St. John's.
    expect(formatStationTime('2026-12-09T23:00:00Z', NST, new Date('2026-12-10T02:00:00Z'))).toBe('7:30 PM NST')
  })
})

describe('formatAge', () => {
  const now = new Date('2026-12-09T13:30:00Z')
  it.each([
    ['2026-12-09T13:29:31Z', 'just now'],
    ['2026-12-09T13:31:00Z', 'just now'],
    ['2026-12-09T12:52:00Z', '38 min ago'],
    ['2026-12-09T11:30:00Z', '2 h ago'],
    ['2026-12-09T12:11:40Z', '1 h 18 min ago'],
    ['2026-12-08T13:00:00Z', '1 day ago'],
    ['2026-12-06T13:00:00Z', '3 days ago'],
  ])('%s is %s', (iso, text) => expect(formatAge(iso, now)).toBe(text))
})

describe('formatPosition', () => {
  it('labels hemispheres like a chart', () => {
    expect(formatPosition(47.461835, -53.108107)).toBe('47.46°N 53.11°W')
  })
})
