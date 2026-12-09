import { describe, expect, it } from 'vitest'
import type { StationVariable } from '../../api/generated'
import { arrowSeriesName, buildChartOption, chartsFor } from './charts'
import { directionArrows, directionLabels, wallClockMs, withGaps } from './series'

const v = (code: string, direction: string | null = null): StationVariable => ({ code, name: code, unit: '', direction })
const BUOY = ['wind_speed_avg', 'wind_speed_max', 'wind_direction', 'air_temperature', 'air_pressure', 'wave_height_significant', 'wave_direction']
  .map((c) => v(c, c === 'wind_direction' ? 'from' : c === 'wave_direction' ? 'to' : null))
const LAND = ['wind_speed_avg', 'wind_direction', 'air_temperature', 'air_pressure', 'relative_humidity'].map((c) => v(c, c === 'wind_direction' ? 'from' : null))

describe('chartsFor', () => {
  it('gives buoys waves, wind with gusts, air temperature and pressure', () => {
    const charts = chartsFor('buoy', BUOY)
    expect(charts.map((c) => c.id)).toEqual(['waves', 'wind', 'air-temperature', 'pressure'])
    expect(charts[1].series.map((s) => s.variable)).toEqual(['wind_speed_avg', 'wind_speed_max'])
    expect(charts[0].arrows?.variable).toBe('wave_direction')
  })

  it('gives land stations wind, temperature, pressure and humidity, without gusts they do not report', () => {
    const charts = chartsFor('land', LAND)
    expect(charts.map((c) => c.id)).toEqual(['wind', 'air-temperature', 'pressure', 'humidity'])
    expect(charts[0].series.map((s) => s.variable)).toEqual(['wind_speed_avg'])
  })

  it('drops a chart whose main variable the station lacks', () => {
    expect(chartsFor('buoy', BUOY.filter((x) => x.code !== 'wave_height_significant')).map((c) => c.id)).not.toContain('waves')
  })
})

describe('buildChartOption', () => {
  const range = { from: '2026-12-09T00:00:00Z', to: '2026-12-09T06:00:00Z' }
  const [, wind] = chartsFor('buoy', BUOY)
  const points = [{ t: '2026-12-09T01:00:00Z', v: 5 }, { t: '2026-12-09T04:00:00Z', v: 6 }]
  const directions = [{ t: '2026-12-09T01:00:00Z', v: 240 }]
  const { data } = withGaps(points, 5_400_000, wind.series[0].transform)
  const option = buildChartOption({
    chart: wind,
    series: [{ spec: wind.series[0], data }],
    arrows: directionArrows(directions, 'from'),
    directionLabels: directionLabels(directions, 'from'),
    arrowName: arrowSeriesName('Wind', 'from'),
    range,
    timeZone: 'America/St_Johns',
  })
  const [line, arrows] = option.series as unknown as [
    { connectNulls: boolean; data: [number, number | null, number][] },
    { name: string; data: { symbolRotate: number; label: string }[] },
  ]

  it('never joins across a gap: nulls stay in the data and connectNulls is off', () => {
    expect(line.connectNulls).toBe(false)
    expect(line.data.map((d) => d[1] === null)).toEqual([false, true, false])
  })

  it('plots Newfoundland wall-clock times and keeps the real instant for the tooltip', () => {
    expect(option.useUTC).toBe(true)
    const t = Date.parse('2026-12-09T01:00:00Z')
    expect(line.data[0][0]).toBe(wallClockMs(t, 'America/St_Johns'))
    expect(line.data[0][2]).toBe(t)
    expect((option.xAxis as { min: number }[])[0].min).toBe(Date.parse('2026-12-08T20:30:00Z'))
  })

  it('draws direction arrows in their own strip, labelled in the source convention', () => {
    expect(arrows.name).toBe('Wind direction (from)')
    expect(arrows.data).toMatchObject([{ symbolRotate: -60, label: 'from WSW 240°' }])
    expect((option.legend as { data: string[] }).data).toEqual(['Wind speed'])
  })

  it('names the direction at the hovered reading in the tooltip', () => {
    const formatter = (option.tooltip as { formatter: (p: unknown[]) => string }).formatter
    const html = formatter([{ seriesType: 'line', seriesName: 'Wind speed', marker: '', value: line.data[0] }])
    expect(html).toContain('Wind speed: <b>10 kn</b>')
    expect(html).toContain('Wind direction (from): <b>from WSW 240°</b>')
    expect(html).toContain('9:30 PM NST')
  })
})
