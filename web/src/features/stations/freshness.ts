import type { Freshness } from '../../api/generated'
import { formatAge, formatDuration } from '../../lib/format'

export type Status = 'live' | 'stale' | 'offline' | 'unknown'

export function freshnessStatus(freshness: Freshness): Status {
  const status = freshness.status
  return status === 'live' || status === 'stale' || status === 'offline' ? status : 'unknown'
}

/** What the badge means, in words: also its tooltip and its accessible description. */
export function freshnessExplanation(freshness: Freshness, now: Date): string {
  const limit = formatDuration(freshness.staleAfterSeconds)
  if (!freshness.lastObservationAt) {
    return 'No reading has been received from this station yet.'
  }

  const age = formatAge(freshness.lastObservationAt, now)
  switch (freshnessStatus(freshness)) {
    case 'live':
      return `Newest reading ${age}. Live means a reading within the last ${limit}.`
    case 'stale':
      return `Newest reading ${age}: older than ${limit}, so it may not match conditions now.`
    case 'offline':
      return `Newest reading ${age}. The station has sent nothing for more than 3 days.`
    default:
      return `Newest reading ${age}.`
  }
}
