import { Link } from 'react-router'
import type { StationSummary } from '../../api/generated'
import { formatAge, formatPosition, formatStationTime } from '../../lib/format'
import { FreshnessBadge } from './FreshnessBadge'
import { KIND_LABEL } from './labels'
import { LatestPanel } from './LatestPanel'

interface Props {
  station: StationSummary
  sourceName: string | undefined
  now: Date
}

export function StationCard({ station, sourceName, now }: Props) {
  const { freshness } = station
  const headingId = `station-${station.code}`

  return (
    <article
      aria-labelledby={headingId}
      className="@container flex flex-col overflow-hidden rounded-[3px] border border-rule bg-chart shadow-[0_1px_0_rgb(14_42_59/0.05),0_8px_24px_-18px_rgb(14_42_59/0.35)]"
    >
      <header className="border-b border-rule px-4 pt-4 pb-3 sm:px-5">
        <div className="flex items-start justify-between gap-3">
          <div className="min-w-0">
            <p className="font-condensed text-[11px] font-medium tracking-[0.16em] text-ink-faint uppercase">
              {KIND_LABEL[station.kind] ?? station.kind}
              <span aria-hidden="true"> · </span>
              <span className="tabular">{formatPosition(station.latitude, station.longitude)}</span>
            </p>
            <h4 id={headingId} className="mt-0.5 font-condensed text-[1.35rem] leading-tight font-semibold text-ink">
              <Link to={`/stations/${station.code}`} className="hover:text-sounding hover:underline hover:underline-offset-4">
                {station.name}
              </Link>
            </h4>
          </div>
          <FreshnessBadge freshness={freshness} now={now} />
        </div>
        <p className="mt-1.5 text-sm text-ink-soft">
          {freshness.lastObservationAt ? (
            <>
              Updated{' '}
              <time dateTime={freshness.lastObservationAt} className="font-medium text-ink tabular">
                {formatStationTime(freshness.lastObservationAt, station.timeZone, now)}
              </time>
              <span className="text-ink-faint"> · {formatAge(freshness.lastObservationAt, now)}</span>
            </>
          ) : (
            'No readings received yet'
          )}
        </p>
      </header>

      <div className="flex-1">
        <LatestPanel code={station.code} timeZone={station.timeZone} now={now} />
      </div>

      {station.notice && (
        <p className="mx-4 mb-4 flex gap-2 border-l-2 border-sounding bg-shoal/60 px-3 py-2 text-xs leading-relaxed text-ink-soft sm:mx-5">
          <span className="font-condensed font-semibold tracking-[0.12em] text-sounding uppercase">Notice</span>
          <span>{station.notice}</span>
        </p>
      )}

      <footer className="flex items-center justify-between gap-3 border-t border-dashed border-rule px-4 py-2.5 text-xs text-ink-faint sm:px-5">
        <span>Source: {sourceName ?? station.source}</span>
        <Link
          to={`/stations/${station.code}`}
          className="shrink-0 font-medium text-sounding underline decoration-sounding/30 underline-offset-2 hover:decoration-sounding"
        >
          7-day charts<span className="sr-only"> for {station.name}</span> →
        </Link>
      </footer>
    </article>
  )
}

