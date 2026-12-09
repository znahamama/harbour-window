import type { StationVariable } from '../../api/generated'
import { formatStationTime, toKnots } from '../../lib/format'
import { directionNote } from '../stations/readings'
import { wallClockMs, type Arrow, type Plotted } from './series'

export interface SeriesSpec {
  variable: string
  name: string
  transform?: (v: number) => number
  emphasis: 'primary' | 'secondary'
}

export interface ChartSpec {
  id: string
  title: string
  unit: string
  decimals: number
  /** Charts of amounts that start at nothing (wind, waves) keep zero on the axis; the rest fit the data. */
  zeroBased: boolean
  series: SeriesSpec[]
  arrows?: { variable: string; subject: string }
}

const WIND: ChartSpec = {
  id: 'wind',
  title: 'Wind',
  unit: 'kn',
  decimals: 0,
  zeroBased: true,
  series: [
    { variable: 'wind_speed_avg', name: 'Wind speed', transform: toKnots, emphasis: 'primary' },
    { variable: 'wind_speed_max', name: 'Gusts', transform: toKnots, emphasis: 'secondary' },
  ],
  arrows: { variable: 'wind_direction', subject: 'Wind' },
}
const WAVES: ChartSpec = {
  id: 'waves',
  title: 'Significant wave height',
  unit: 'm',
  decimals: 1,
  zeroBased: true,
  series: [{ variable: 'wave_height_significant', name: 'Significant wave height', emphasis: 'primary' }],
  arrows: { variable: 'wave_direction', subject: 'Wave' },
}
const AIR_TEMPERATURE: ChartSpec = {
  id: 'air-temperature', title: 'Air temperature', unit: '°C', decimals: 1, zeroBased: false,
  series: [{ variable: 'air_temperature', name: 'Air temperature', emphasis: 'primary' }],
}
const PRESSURE: ChartSpec = {
  id: 'pressure', title: 'Air pressure', unit: 'hPa', decimals: 1, zeroBased: false,
  series: [{ variable: 'air_pressure', name: 'Air pressure', emphasis: 'primary' }],
}
const HUMIDITY: ChartSpec = {
  id: 'humidity', title: 'Humidity', unit: '%', decimals: 0, zeroBased: false,
  series: [{ variable: 'relative_humidity', name: 'Humidity', emphasis: 'primary' }],
}

const BY_KIND: Record<string, ChartSpec[]> = {
  buoy: [WAVES, WIND, AIR_TEMPERATURE, PRESSURE],
  land: [WIND, AIR_TEMPERATURE, PRESSURE, HUMIDITY],
}

/**
 * The station's four most useful charts, limited to what it measures: a series or arrows for a variable
 * the station lacks are dropped, and a chart whose main variable it lacks is not shown.
 */
export function chartsFor(kind: string, variables: StationVariable[]): ChartSpec[] {
  const has = new Set(variables.map((v) => v.code))
  return (BY_KIND[kind] ?? [WIND, AIR_TEMPERATURE, PRESSURE])
    .filter((chart) => has.has(chart.series[0].variable))
    .map((chart) => ({
      ...chart,
      series: chart.series.filter((s) => has.has(s.variable)),
      arrows: chart.arrows && has.has(chart.arrows.variable) ? chart.arrows : undefined,
    }))
}

/** The direction convention the station declares for a variable: "from", "to" or null. */
export function conventionOf(variables: StationVariable[], code: string): string | null {
  return variables.find((v) => v.code === code)?.direction ?? null
}

/** "Wind direction (from)": the legend and caption name for an arrow series. */
export function arrowSeriesName(subject: string, convention: string | null): string {
  const note = directionNote(convention)
  return note ? `${subject} direction (${note})` : `${subject} direction`
}

const COLORS = { primary: '#1f5f7a', secondary: '#7fa9bb', arrow: '#0e2a3b', grid: '#e6dfd1', axis: '#7d8f99', ink: '#0e2a3b' }

// An arrow pointing up, for ECharts' `path://` symbols (the symbol is centred and scaled to symbolSize).
const ARROW_PATH = 'path://M5 0 L10 7 L6.2 6 L6.2 14 L3.8 14 L3.8 6 L0 7 Z'
const DAY = 86_400_000
const LEFT = 46
const RIGHT = 14

export interface PlottedSeries {
  spec: SeriesSpec
  data: Plotted[]
}

/**
 * The ECharts option for one chart. Times are plotted as Newfoundland wall-clock values with useUTC, so the
 * daily ticks fall on Newfoundland midnights whatever the browser's zone; tooltips show the real instant.
 * Direction arrows, when the chart has them, sit in their own strip above the plot: one every 6 hours,
 * aligned to the same time axis, so they never hide the line.
 */
export function buildChartOption(args: {
  chart: ChartSpec
  series: PlottedSeries[]
  arrows: Arrow[]
  directionLabels: Map<number, string>
  arrowName: string | null
  range: { from: string; to: string }
  timeZone: string
}) {
  const { chart, series, arrows, directionLabels, arrowName, range, timeZone } = args
  const toPlot = (t: number) => wallClockMs(t, timeZone)
  const format = (v: number) => `${v.toFixed(chart.decimals)} ${chart.unit}`
  const hasArrows = arrows.length > 0 && arrowName !== null
  // The legend names the lines; the arrow strip is labelled in the chart's own header.
  const showLegend = series.length > 1
  const plotTop = (showLegend ? 26 : 10) + (hasArrows ? 26 : 0)
  const min = toPlot(Date.parse(range.from))
  const max = toPlot(Date.parse(range.to))

  const timeAxis = (gridIndex: number, labels: boolean) => ({
    type: 'time',
    gridIndex,
    min,
    max,
    // One tick a day, on Newfoundland midnight (UTC midnight of the shifted values).
    minInterval: DAY,
    maxInterval: DAY,
    axisLine: { show: labels, lineStyle: { color: COLORS.grid } },
    axisTick: { show: false },
    splitLine: { show: labels, lineStyle: { color: COLORS.grid } },
    axisLabel: labels
      ? { fontSize: 11, color: COLORS.ink, fontWeight: 500, formatter: dayLabel }
      : { show: false },
  })

  return {
    useUTC: true,
    animation: false,
    textStyle: { fontFamily: "'IBM Plex Sans', system-ui, sans-serif", color: COLORS.axis },
    legend: {
      show: showLegend,
      top: 0,
      left: LEFT - 4,
      itemWidth: 14,
      itemHeight: 8,
      itemGap: 14,
      data: series.map((s) => s.spec.name),
      textStyle: { fontSize: 11, color: COLORS.axis },
    },
    grid: [
      { left: LEFT, right: RIGHT, top: plotTop, bottom: 22 },
      ...(hasArrows ? [{ left: LEFT, right: RIGHT, top: plotTop - 24, height: 18 }] : []),
    ],
    tooltip: {
      trigger: 'axis',
      axisPointer: { type: 'line', lineStyle: { color: COLORS.axis, type: 'dashed' } },
      formatter: (params: TooltipParam[]) => tooltip(params, timeZone, format, arrowName, directionLabels),
    },
    xAxis: [timeAxis(0, true), ...(hasArrows ? [timeAxis(1, false)] : [])],
    yAxis: [
      {
        type: 'value',
        gridIndex: 0,
        scale: !chart.zeroBased,
        min: chart.zeroBased ? 0 : undefined,
        splitNumber: 4,
        axisLabel: { fontSize: 11, color: COLORS.axis },
        splitLine: { lineStyle: { color: COLORS.grid, type: 'dashed' } },
      },
      ...(hasArrows ? [{ type: 'value', gridIndex: 1, min: 0, max: 1, show: false }] : []),
    ],
    series: [
      ...series.map(({ spec, data }) => ({
        type: 'line',
        name: spec.name,
        xAxisIndex: 0,
        yAxisIndex: 0,
        showSymbol: false,
        connectNulls: false,
        z: spec.emphasis === 'primary' ? 3 : 2,
        lineStyle: { width: spec.emphasis === 'primary' ? 2 : 1.25, color: COLORS[spec.emphasis] },
        itemStyle: { color: COLORS[spec.emphasis] },
        // [plotted time, value, real instant]: the third value lets the tooltip print the true time.
        data: data.map((p) => [toPlot(p.t), p.v, p.t]),
      })),
      ...(hasArrows
        ? [{
            type: 'scatter',
            name: arrowName,
            xAxisIndex: 1,
            yAxisIndex: 1,
            symbol: ARROW_PATH,
            symbolSize: [8, 12],
            silent: true,
            tooltip: { show: false },
            itemStyle: { color: COLORS.arrow, opacity: 0.8 },
            data: arrows.map((a) => ({ value: [toPlot(a.t), 0.5, a.t], symbolRotate: a.rotate, label: a.label })),
          }]
        : []),
    ],
  }
}

interface TooltipParam {
  seriesName: string
  seriesType: string
  marker: string
  value: [number, number | null, number]
}

function tooltip(
  params: TooltipParam[],
  timeZone: string,
  format: (v: number) => string,
  arrowName: string | null,
  directionLabels: Map<number, string>,
): string {
  const lines = params.filter((p) => p.seriesType === 'line' && p.value?.[1] != null)
  if (lines.length === 0) {
    return ''
  }

  const instant = lines[0].value[2]
  const direction = arrowName ? directionLabels.get(instant) : undefined
  return [
    `<b>${formatStationTime(new Date(instant).toISOString(), timeZone)}</b>`,
    ...lines.map((p) => `${p.marker}${p.seriesName}: <b>${format(p.value[1] as number)}</b>`),
    ...(direction ? [`${arrowName}: <b>${direction}</b>`] : []),
  ].join('<br/>')
}

const DAYS = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']

/** "Wed 3". The value is a Newfoundland wall-clock time read with UTC getters. */
function dayLabel(value: number): string {
  const d = new Date(value)
  return `${DAYS[d.getUTCDay()]} ${d.getUTCDate()}`
}
