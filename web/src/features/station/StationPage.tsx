import { useQuery } from '@tanstack/react-query'
import { useMemo } from 'react'
import { Link, useParams } from 'react-router'
import { getLatestOptions, getStationOptions } from '../../api/generated/@tanstack/react-query.gen'
import { formatAge, formatPosition, formatStationTime } from '../../lib/format'
import { useNow } from '../../lib/useNow'
import { FreshnessBadge } from '../stations/FreshnessBadge'
import { KIND_LABEL } from '../stations/labels'
import { LatestPanel } from '../stations/LatestPanel'
import { chartsFor } from './charts'
import { hourlyRange } from './series'
import { StationBanner } from './StationBanner'
import { StationChart } from './StationChart'

export function StationPage() {
  const { code = '' } = useParams()
  const now = useNow()
  const path = { path: { code } }
  const detail = useQuery({ ...getStationOptions(path), staleTime: 60 * 60_000, refetchInterval: false })
  // /latest refreshes every minute and carries the freshest freshness; the detail's copy is the fallback.
  const latest = useQuery(getLatestOptions(path))
  const hour = Math.floor(now.getTime() / 3_600_000)
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const range = useMemo(() => hourlyRange(now), [hour])

  if (detail.isPending) {
    return <div className="mt-8 h-40 animate-pulse rounded-[3px] border border-rule bg-chart" aria-label="Loading station" />
  }

  if (detail.isError) {
    const missing = (detail.error as { status?: number } | null)?.status === 404
    return (
      <div className="py-12">
        <BackLink />
        <h2 className="mt-4 font-condensed text-2xl font-semibold">{missing ? 'No such station' : 'Station unavailable'}</h2>
        <p className="mt-2 text-ink-soft">
          {missing ? `Harbour Window has no station called "${code}".` : "Harbour Window can't reach its API right now."}
        </p>
      </div>
    )
  }

  const station = detail.data
  const freshness = latest.data?.freshness ?? station.freshness
  const charts = chartsFor(station.kind, station.variables)
  const source = latest.data?.source

  return (
    <div className="pt-6 pb-2">
      <BackLink />

      <header className="mt-3 flex flex-wrap items-start justify-between gap-x-4 gap-y-2">
        <div className="min-w-0">
          <p className="font-condensed text-[11px] font-medium tracking-[0.16em] text-ink-faint uppercase">
            {KIND_LABEL[station.kind] ?? station.kind}
            <span aria-hidden="true"> · </span>
            <span className="tabular">{formatPosition(station.latitude, station.longitude)}</span>
          </p>
          <h2 className="font-condensed text-3xl leading-tight font-semibold text-ink">{station.name}</h2>
          <p className="mt-1 text-sm text-ink-soft">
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
        </div>
        <FreshnessBadge freshness={freshness} now={now} />
      </header>

      <StationBanner
        name={station.name}
        freshness={freshness}
        expectedIntervalSeconds={station.expectedIntervalSeconds}
        timeZone={station.timeZone}
        now={now}
      />

      {station.notice && (
        <p className="mt-4 flex gap-2 border-l-2 border-sounding bg-shoal/60 px-3 py-2 text-sm leading-relaxed text-ink-soft">
          <span className="font-condensed font-semibold tracking-[0.12em] text-sounding uppercase">Notice</span>
          <span>{station.notice}</span>
        </p>
      )}

      <div className="mt-6 grid items-start gap-6 lg:grid-cols-[minmax(0,22rem)_minmax(0,1fr)]">
        <section aria-labelledby="latest-heading" className="@container overflow-hidden rounded-[3px] border border-rule bg-chart lg:sticky lg:top-4">
          <h3 id="latest-heading" className="border-b border-rule px-4 py-2.5 font-condensed text-xs font-semibold tracking-[0.2em] text-sounding uppercase sm:px-5">
            Latest readings
          </h3>
          <LatestPanel code={station.code} timeZone={station.timeZone} now={now} />
        </section>

        <section aria-labelledby="history-heading">
          <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b border-ink/15 pb-1.5">
            <h3 id="history-heading" className="font-condensed text-xs font-semibold tracking-[0.2em] text-sounding uppercase">
              Last 7 days
            </h3>
            <p className="text-xs text-ink-faint">
              {formatStationTime(range.from, station.timeZone, now)} to now · times in Newfoundland time
            </p>
          </div>
          <div className="mt-4 grid gap-4 xl:grid-cols-2">
            {charts.map((chart) => (
              <StationChart
                key={chart.id}
                code={station.code}
                chart={chart}
                variables={station.variables}
                expectedIntervalSeconds={station.expectedIntervalSeconds}
                range={range}
                timeZone={station.timeZone}
              />
            ))}
          </div>
        </section>
      </div>

      {source && (
        <p className="mt-6 text-xs leading-relaxed text-ink-faint">
          {source.attribution}{' '}
          <a href={source.licenceUrl} rel="license noreferrer" target="_blank" className="text-sounding underline underline-offset-2">
            {source.licence}
          </a>
        </p>
      )}
    </div>
  )
}

function BackLink() {
  return (
    <Link to="/" className="text-sm font-medium text-sounding underline decoration-sounding/30 underline-offset-2 hover:decoration-sounding">
      ← All stations
    </Link>
  )
}
