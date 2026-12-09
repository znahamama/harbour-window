// Display formatting. The API speaks SI units and UTC; the page speaks knots and the station's local time.

const KNOTS_PER_METRE_PER_SECOND = 3600 / 1852

export function toKnots(metresPerSecond: number): number {
  return metresPerSecond * KNOTS_PER_METRE_PER_SECOND
}

const COMPASS_POINTS = [
  'N', 'NNE', 'NE', 'ENE', 'E', 'ESE', 'SE', 'SSE',
  'S', 'SSW', 'SW', 'WSW', 'W', 'WNW', 'NW', 'NNW',
] as const

/** The nearest of the 16 compass points, for a bearing in degrees clockwise from true north. */
export function compassPoint(degrees: number): (typeof COMPASS_POINTS)[number] {
  const normalized = ((degrees % 360) + 360) % 360
  return COMPASS_POINTS[Math.round(normalized / 22.5) % 16]
}

function dayKey(date: Date, timeZone: string): string {
  return new Intl.DateTimeFormat('en-CA', { timeZone, year: 'numeric', month: '2-digit', day: '2-digit' }).format(date)
}

/**
 * "4:56 PM NST" in the station's time zone, with the date in front when it is not today there
 * ("Dec 3, 4:56 PM NST"). en-US gives the "PM" style; en-CA knows Newfoundland's abbreviations
 * (en-US would print "GMT-3:30").
 */
export function formatStationTime(iso: string, timeZone: string, now: Date = new Date()): string {
  const date = new Date(iso)
  const time = new Intl.DateTimeFormat('en-US', { timeZone, hour: 'numeric', minute: '2-digit' }).format(date)
  const zone = new Intl.DateTimeFormat('en-CA', { timeZone, timeZoneName: 'short' })
    .formatToParts(date)
    .find((part) => part.type === 'timeZoneName')?.value
  const clock = zone ? `${time} ${zone}` : time
  if (dayKey(date, timeZone) === dayKey(now, timeZone)) {
    return clock
  }

  const day = new Intl.DateTimeFormat('en-US', { timeZone, month: 'short', day: 'numeric' }).format(date)
  return `${day}, ${clock}`
}

/** "just now", "38 min ago", "2 h 5 min ago", "3 days ago". */
export function formatAge(iso: string, now: Date = new Date()): string {
  const minutes = Math.max(0, Math.floor((now.getTime() - new Date(iso).getTime()) / 60_000))
  if (minutes < 1) {
    return 'just now'
  }

  if (minutes < 60) {
    return `${minutes} min ago`
  }

  const hours = Math.floor(minutes / 60)
  if (hours < 24) {
    const rest = minutes % 60
    return rest === 0 ? `${hours} h ago` : `${hours} h ${rest} min ago`
  }

  const days = Math.floor(hours / 24)
  return days === 1 ? '1 day ago' : `${days} days ago`
}

/** "2 h" or "45 min": for "stale after" explanations. */
export function formatDuration(seconds: number): string {
  const minutes = Math.round(seconds / 60)
  if (minutes < 60) {
    return `${minutes} min`
  }

  const hours = minutes / 60
  return Number.isInteger(hours) ? `${hours} h` : `${hours.toFixed(1)} h`
}

/** Coordinates the way a chart labels them: 47.46°N 53.11°W. */
export function formatPosition(latitude: number, longitude: number): string {
  const lat = `${Math.abs(latitude).toFixed(2)}°${latitude >= 0 ? 'N' : 'S'}`
  const lon = `${Math.abs(longitude).toFixed(2)}°${longitude >= 0 ? 'E' : 'W'}`
  return `${lat} ${lon}`
}
