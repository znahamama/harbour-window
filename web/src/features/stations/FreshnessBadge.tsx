import type { Freshness } from '../../api/generated'
import { freshnessExplanation, freshnessStatus, type Status } from './freshness'

const STYLES: Record<Status, { label: string; badge: string; dot: string }> = {
  live: { label: 'Live', badge: 'bg-live-wash text-live ring-live/25', dot: 'bg-live' },
  stale: { label: 'Stale', badge: 'bg-stale-wash text-stale ring-stale/30', dot: 'bg-stale' },
  offline: { label: 'Offline', badge: 'bg-offline-wash text-offline ring-offline/30', dot: 'border-2 border-offline bg-transparent' },
  unknown: { label: 'No data yet', badge: 'bg-unknown-wash text-unknown ring-unknown/25', dot: 'border-2 border-unknown bg-transparent' },
}

export function FreshnessBadge({ freshness, now }: { freshness: Freshness; now: Date }) {
  const status = freshnessStatus(freshness)
  const style = STYLES[status]
  const explanation = freshnessExplanation(freshness, now)
  return (
    <span
      className={`inline-flex shrink-0 items-center gap-1.5 rounded-full px-2.5 py-1 font-condensed text-xs font-semibold tracking-[0.08em] uppercase ring-1 ring-inset ${style.badge}`}
      title={explanation}
      data-status={status}
    >
      <span className="relative flex size-2" aria-hidden="true">
        {status === 'live' && (
          <span className="absolute inline-flex size-full rounded-full bg-live opacity-60 motion-safe:animate-ping" />
        )}
        <span className={`relative inline-flex size-2 rounded-full ${style.dot}`} />
      </span>
      {style.label}
      <span className="sr-only">. {explanation}</span>
    </span>
  )
}
