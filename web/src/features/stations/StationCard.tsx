import { useQuery } from '@tanstack/react-query'
import { getLatestOptions, getStationOptions } from '../../api/generated/@tanstack/react-query.gen'
import type { StationSummary } from '../../api/generated'
import { formatAge, formatPosition, formatStationTime, toKnots } from '../../lib/format'
import { FreshnessBadge } from './FreshnessBadge'
import { buildReadings, type Reading, type Row, type Wind } from './readings'
import { WindDial } from './WindDial'

const KIND_LABEL: Record<string, string> = { buoy: 'Buoy', land: 'Land station' }

interface Props {
  station: StationSummary
  sourceName: string | undefined
  now: Date
}

export function StationCard({ station, sourceName, now }: Props) {
  const path = { path: { code: station.code } }
  // The variable list changes only with the catalogue: an hour is plenty.
  const detail = useQuery({ ...getStationOptions(path), staleTime: 60 * 60_000, refetchInterval: false })
  const latest = useQuery(getLatestOptions(path))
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
              {station.name}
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
        {latest.isPending || detail.isPending ? (
          <CardSkeleton />
        ) : latest.isError || detail.isError ? (
          <div className="px-4 py-6 text-sm text-ink-soft sm:px-5" role="alert">
            Couldn&apos;t load this station&apos;s readings.{' '}
            <button
              type="button"
              className="font-medium text-sounding underline underline-offset-2"
              onClick={() => {
                void latest.refetch()
                void detail.refetch()
              }}
            >
              Try again
            </button>
          </div>
        ) : (
          <Readings
            {...buildReadings(detail.data.variables, latest.data.values, latest.data.freshness)}
            timeZone={station.timeZone}
            now={now}
          />
        )}
      </div>

      {station.notice && (
        <p className="mx-4 mb-4 flex gap-2 border-l-2 border-sounding bg-shoal/60 px-3 py-2 text-xs leading-relaxed text-ink-soft sm:mx-5">
          <span className="font-condensed font-semibold tracking-[0.12em] text-sounding uppercase">Notice</span>
          <span>{station.notice}</span>
        </p>
      )}

      <footer className="border-t border-dashed border-rule px-4 py-2.5 text-xs text-ink-faint sm:px-5">
        Source: {sourceName ?? station.source}
      </footer>
    </article>
  )
}

function Readings({ wind, groups, timeZone, now }: ReturnType<typeof buildReadings> & { timeZone: string; now: Date }) {
  return (
    <>
      {wind && <WindPanel wind={wind} timeZone={timeZone} now={now} />}
      <div className={`grid gap-x-6 px-4 pb-4 sm:px-5 ${groups.length > 1 ? '@md:grid-cols-2' : ''}`}>
        {groups.map((group) => (
          <section key={group.title} aria-label={group.title} className="mt-3">
            <h5 className="font-condensed text-[11px] font-semibold tracking-[0.18em] text-sounding uppercase">
              {group.title}
            </h5>
            {/* A lone group (land stations) spreads its rows over two columns instead of leaving one empty. */}
            <dl className={`mt-1 ${groups.length === 1 ? '@md:grid @md:grid-cols-2 @md:gap-x-6' : ''}`}>
              {group.rows.map((row) => (
                <ReadingRow key={row.code} row={row} timeZone={timeZone} now={now} />
              ))}
            </dl>
          </section>
        ))}
      </div>
    </>
  )
}

function WindPanel({ wind, timeZone, now }: { wind: Wind; timeZone: string; now: Date }) {
  const speed = wind.speed
  const direction = wind.direction?.state === 'value' ? wind.direction : null
  return (
    <section aria-label="Wind" className="flex items-center gap-4 border-b border-rule bg-shoal/35 px-4 py-3.5 sm:px-5">
      <div className="min-w-0 flex-1">
        <h5 className="font-condensed text-[11px] font-semibold tracking-[0.18em] text-sounding uppercase">Wind</h5>
        {speed.state === 'value' ? (
          <p className="mt-0.5 flex items-baseline gap-1.5 font-condensed text-ink">
            <span className="text-[2.6rem] leading-none font-semibold tabular">{Math.round(toKnots(speed.value))}</span>
            <span className="text-lg font-medium text-ink-soft">kn</span>
          </p>
        ) : (
          <NoRecentData reading={speed} timeZone={timeZone} now={now} className="mt-1" />
        )}
        <p className="mt-1 text-sm text-ink-soft">
          {wind.gust &&
            (wind.gust.state === 'value' ? (
              <span>
                Gusts <span className="font-medium text-ink tabular">{wind.gust.text}</span>
              </span>
            ) : (
              <span className="italic">Gusts: no recent data</span>
            ))}
          {wind.gust && wind.direction && <span aria-hidden="true"> · </span>}
          {wind.direction &&
            (direction ? (
              <span>
                from <span className="font-medium text-ink tabular">{direction.text}</span>
              </span>
            ) : (
              <span className="italic">Direction: no recent data</span>
            ))}
        </p>
      </div>
      <WindDial fromDegrees={direction ? direction.value : null} />
    </section>
  )
}

function ReadingRow({ row, timeZone, now }: { row: Row; timeZone: string; now: Date }) {
  const { reading } = row
  return (
    <div className="flex items-baseline justify-between gap-3 border-b border-dotted border-rule py-1.5 last:border-b-0">
      <dt className="text-sm text-ink-soft">{row.label}</dt>
      <dd className="text-right">
        {reading.state === 'value' ? (
          <span className="font-condensed text-base font-semibold text-ink tabular">
            {reading.directionNote && (
              <span className="mr-1 font-sans text-xs font-normal text-ink-faint">{reading.directionNote}</span>
            )}
            {reading.text}
          </span>
        ) : (
          <NoRecentData reading={reading} timeZone={timeZone} now={now} />
        )}
      </dd>
    </div>
  )
}

function NoRecentData({
  reading,
  timeZone,
  now,
  className = '',
}: {
  reading: Extract<Reading, { state: 'no-recent-data' }>
  timeZone: string
  now: Date
  className?: string
}) {
  const last = reading.lastObservedAt ? `Last reading ${formatStationTime(reading.lastObservedAt, timeZone, now)}` : undefined
  return (
    <span
      className={`inline-flex flex-col items-end text-xs leading-tight ${className}`}
      title={last ?? 'This sensor has sent no readings recently.'}
    >
      <span className="rounded-sm bg-[repeating-linear-gradient(135deg,var(--color-unknown-wash)_0_4px,transparent_4px_8px)] px-1.5 py-0.5 font-medium text-unknown italic ring-1 ring-rule ring-inset">
        No recent data
      </span>
      {last && <span className="mt-0.5 text-ink-faint">{last}</span>}
    </span>
  )
}

function CardSkeleton() {
  return (
    <div className="animate-pulse space-y-3 px-4 py-4 sm:px-5" aria-hidden="true">
      <div className="h-10 w-28 rounded-sm bg-shoal" />
      {Array.from({ length: 5 }, (_, i) => (
        <div key={i} className="h-4 rounded-sm bg-shoal/70" />
      ))}
    </div>
  )
}
