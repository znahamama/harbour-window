import { useQuery } from '@tanstack/react-query'
import { getLatestOptions, getStationOptions } from '../../api/generated/@tanstack/react-query.gen'
import { formatStationTime, toKnots } from '../../lib/format'
import { buildReadings, type Reading, type Row, type Wind } from './readings'
import { WindDial } from './WindDial'

/**
 * The newest value of every variable a station has: wind first, then Air and Sea rows, with "No recent data"
 * for sensors that stopped. Used by the overview cards and the station page (same queries, shared cache).
 */
export function LatestPanel({ code, timeZone, now }: { code: string; timeZone: string; now: Date }) {
  const path = { path: { code } }
  // The variable list changes only with the catalogue: an hour is plenty.
  const detail = useQuery({ ...getStationOptions(path), staleTime: 60 * 60_000, refetchInterval: false })
  const latest = useQuery(getLatestOptions(path))

  if (latest.isPending || detail.isPending) {
    return <CardSkeleton />
  }

  if (latest.isError || detail.isError) {
    return (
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
    )
  }

  return (
    <Readings
      {...buildReadings(detail.data.variables, latest.data.values, latest.data.freshness)}
      timeZone={timeZone}
      now={now}
    />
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
