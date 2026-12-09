import { useQuery } from '@tanstack/react-query'
import type { ReactNode } from 'react'
import { listSourcesOptions, listStationsOptions } from '../../api/generated/@tanstack/react-query.gen'
import { formatStationTime } from '../../lib/format'
import { useNow } from '../../lib/useNow'
import { StationCard } from './StationCard'

const SECTIONS = [
  { kind: 'buoy', title: 'On the water', blurb: 'Moored buoys: wind, waves, water and current.' },
  { kind: 'land', title: 'Ashore', blurb: 'Land weather stations: wind, temperature and humidity.' },
] as const

export function OverviewPage() {
  const now = useNow()
  const stations = useQuery(listStationsOptions())
  const sources = useQuery({ ...listSourcesOptions(), staleTime: 60 * 60_000, refetchInterval: false })
  const sourceNames = new Map(sources.data?.items.map((s) => [s.code, s.name]))

  if (stations.isPending) {
    return (
      <div className="grid gap-5 py-8 md:grid-cols-2" aria-busy="true" aria-label="Loading stations">
        {Array.from({ length: 4 }, (_, i) => (
          <div key={i} className="h-80 animate-pulse rounded-[3px] border border-rule bg-chart" />
        ))}
      </div>
    )
  }

  if (stations.isError) {
    return (
      <div className="my-10 rounded-[3px] border border-offline/30 bg-offline-wash px-5 py-4 text-sm text-ink" role="alert">
        <p className="font-medium">Harbour Window can&apos;t reach its API right now.</p>
        <p className="mt-1 text-ink-soft">
          The readings will appear when it&apos;s back.{' '}
          <button type="button" onClick={() => void stations.refetch()} className="font-medium text-sounding underline underline-offset-2">
            Try again
          </button>
        </p>
      </div>
    )
  }

  const items = stations.data.items
  const lastPoll = newest(items.map((s) => s.freshness.lastPollAt))
  const timeZone = items[0]?.timeZone ?? 'America/St_Johns'
  const other = items.filter((s) => !SECTIONS.some((section) => section.kind === s.kind))

  return (
    <div className="pt-7 pb-2">
      <div className="flex flex-wrap items-end justify-between gap-x-6 gap-y-1">
        <h2 className="font-condensed text-2xl font-semibold text-ink">Conditions now</h2>
        {lastPoll && (
          <p className="text-sm text-ink-soft">
            Sources checked{' '}
            <time dateTime={lastPoll} className="font-medium text-ink tabular">
              {formatStationTime(lastPoll, timeZone, now)}
            </time>{' '}
            <span className="text-ink-faint">· every 15 minutes</span>
          </p>
        )}
      </div>

      {SECTIONS.map((section) => {
        const group = items.filter((s) => s.kind === section.kind)
        return group.length === 0 ? null : (
          <StationSection key={section.kind} title={section.title} blurb={section.blurb}>
            {group.map((station) => (
              <StationCard key={station.code} station={station} sourceName={sourceNames.get(station.source)} now={now} />
            ))}
          </StationSection>
        )
      })}
      {other.length > 0 && (
        <StationSection title="Other stations">
          {other.map((station) => (
            <StationCard key={station.code} station={station} sourceName={sourceNames.get(station.source)} now={now} />
          ))}
        </StationSection>
      )}
    </div>
  )
}

function StationSection({ title, blurb, children }: { title: string; blurb?: string; children: ReactNode }) {
  return (
    <section className="mt-7" aria-label={title}>
      <div className="flex items-baseline gap-3 border-b border-ink/15 pb-1.5">
        <h3 className="font-condensed text-xs font-semibold tracking-[0.2em] text-sounding uppercase">{title}</h3>
        {blurb && <p className="hidden text-xs text-ink-faint sm:block">{blurb}</p>}
      </div>
      <div className="mt-4 grid items-start gap-5 md:grid-cols-2">{children}</div>
    </section>
  )
}

function newest(times: (string | null)[]): string | null {
  return times.reduce<string | null>((best, t) => (t && (!best || Date.parse(t) > Date.parse(best)) ? t : best), null)
}
