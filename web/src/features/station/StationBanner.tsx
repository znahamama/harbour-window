import type { Freshness } from '../../api/generated'
import { formatAge, formatDuration, formatStationTime } from '../../lib/format'
import { freshnessStatus } from '../stations/freshness'

interface Props {
  name: string
  freshness: Freshness
  expectedIntervalSeconds: number
  timeZone: string
  now: Date
}

/** A banner when the station is behind (stale), silent for days (offline) or has never reported. Live: none. */
export function StationBanner({ name, freshness, expectedIntervalSeconds, timeZone, now }: Props) {
  const status = freshnessStatus(freshness)
  if (status === 'live') {
    return null
  }

  const last = freshness.lastObservationAt
  const when = last ? `${formatStationTime(last, timeZone, now)} (${formatAge(last, now)})` : null
  const content = {
    stale: {
      tone: 'border-stale/40 bg-stale-wash text-ink [--accent:var(--color-stale)]',
      title: 'Readings are behind',
      body: `The newest reading from ${name} is from ${when}. It usually reports every ${formatDuration(expectedIntervalSeconds)}, so conditions may have changed since.`,
    },
    offline: {
      tone: 'border-offline/40 bg-offline-wash text-ink [--accent:var(--color-offline)]',
      title: 'Station offline',
      body: `${name} has sent nothing for more than 3 days; the newest reading is from ${when}. The values below are history, not current conditions.`,
    },
    unknown: {
      tone: 'border-unknown/30 bg-unknown-wash text-ink [--accent:var(--color-unknown)]',
      title: 'No readings yet',
      body: `Harbour Window has not received a reading from ${name} yet.`,
    },
  }[status]

  return (
    <section
      aria-label="Station status"
      data-status={status}
      className={`mt-4 rounded-[3px] border border-l-4 border-l-(--accent) px-4 py-3 text-sm leading-relaxed ${content.tone}`}
    >
      <p className="font-condensed font-semibold tracking-[0.12em] text-(--accent) uppercase">{content.title}</p>
      <p className="mt-0.5 text-ink-soft">{content.body}</p>
    </section>
  )
}
