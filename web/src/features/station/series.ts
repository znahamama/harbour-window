import type { ObservationPoint } from '../../api/generated'
import { compassPoint } from '../../lib/format'
import { directionNote } from '../stations/readings'

// Pure helpers behind the station charts, kept apart from ECharts so they are tested directly.

const HOUR = 3_600_000
export const RANGE_HOURS = 7 * 24

/**
 * The 7-day window, snapped to whole UTC hours as the API requires: `to` is the next hour boundary (so the
 * newest readings are included), `from` is 168 hours earlier. It moves only once an hour, so its query key
 * and CloudFront's cache key stay the same for the whole hour.
 */
export function hourlyRange(now: Date): { from: string; to: string } {
  const to = Math.floor(now.getTime() / HOUR) * HOUR + HOUR
  const from = to - RANGE_HOURS * HOUR
  return { from: toIsoHour(from), to: toIsoHour(to) }
}

function toIsoHour(ms: number): string {
  return new Date(ms).toISOString().replace('.000Z', 'Z')
}

/**
 * Readings further apart than this are a gap. One and a half intervals tolerates the jitter in report times
 * (a 62-minute step at an hourly station) but breaks the line at a single missed report.
 */
export function gapThresholdMs(expectedIntervalSeconds: number): number {
  return expectedIntervalSeconds * 1500
}

export interface Plotted {
  t: number
  v: number | null
}

/**
 * Points in time order, with a null between any two readings further apart than `maxGapMs`. ECharts breaks
 * a line at a null, so a gap is drawn as a gap and never joined across.
 */
export function withGaps(points: ObservationPoint[], maxGapMs: number, transform: (v: number) => number = (v) => v): { data: Plotted[]; gaps: number } {
  const data: Plotted[] = []
  let gaps = 0
  let previous: number | null = null
  for (const point of points) {
    const t = Date.parse(point.t)
    if (previous !== null && t - previous > maxGapMs) {
      data.push({ t: previous + (t - previous) / 2, v: null })
      gaps++
    }

    data.push({ t, v: transform(point.v) })
    previous = t
  }

  return { data, gaps }
}

const offsetFormatters = new Map<string, Intl.DateTimeFormat>()

/**
 * The station's wall-clock time as if it were UTC: the instant plus the zone's offset at that instant
 * (−3:30 in NST, −2:30 in NDT). ECharts has no time zone option, so charts plot these values with
 * `useUTC: true`, which puts ticks and labels on Newfoundland hours and midnights in any browser.
 */
export function wallClockMs(ms: number, timeZone: string): number {
  let formatter = offsetFormatters.get(timeZone)
  if (!formatter) {
    formatter = new Intl.DateTimeFormat('en-US', {
      timeZone, hourCycle: 'h23', year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric', second: 'numeric',
    })
    offsetFormatters.set(timeZone, formatter)
  }

  const parts = Object.fromEntries(formatter.formatToParts(new Date(ms)).map((p) => [p.type, p.value]))
  const wall = Date.UTC(+parts.year, +parts.month - 1, +parts.day, +parts.hour, +parts.minute, +parts.second)
  return wall + (ms % 1000)
}

export interface Arrow {
  t: number
  /** ECharts symbolRotate: degrees counterclockwise, for an arrow drawn pointing up (north). */
  rotate: number
  /** "from WSW 240°" or "toward N 357°", exactly as the source labels the direction. */
  label: string
}

/** "from WSW 240°" or "toward N 357°": a direction reading in the source's own convention. */
export function directionLabel(degrees: number, convention: string | null): string {
  const note = directionNote(convention)
  const bearing = `${compassPoint(degrees)} ${Math.round(degrees)}°`
  return note ? `${note} ${bearing}` : bearing
}

/**
 * One arrow every `everyHours` (the first direction reading in each block), for the strip above a chart.
 * Arrows always point the way the wind or water is going; the label keeps the source's own convention, so
 * a "from 240°" wind and a "toward 60°" wave both point north-east and say which they are.
 */
export function directionArrows(directions: ObservationPoint[], convention: string | null, everyHours = 6): Arrow[] {
  const seen = new Set<number>()
  const arrows: Arrow[] = []
  for (const d of directions) {
    const t = Date.parse(d.t)
    const block = Math.floor(t / (everyHours * HOUR))
    if (seen.has(block)) {
      continue
    }

    seen.add(block)
    const travel = convention === 'from' ? (d.v + 180) % 360 : d.v
    arrows.push({ t, rotate: -travel, label: directionLabel(d.v, convention) })
  }

  return arrows
}

/** Every direction reading by time, so the tooltip can name the direction at the hovered reading. */
export function directionLabels(directions: ObservationPoint[], convention: string | null): Map<number, string> {
  return new Map(directions.map((d) => [Date.parse(d.t), directionLabel(d.v, convention)]))
}
