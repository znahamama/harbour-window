import type { EChartsCoreOption } from 'echarts/core'
import { useMemo } from 'react'
import type { StationVariable } from '../../api/generated'
import { useECharts } from '../../lib/useECharts'
import { arrowSeriesName, buildChartOption, conventionOf, type ChartSpec, type PlottedSeries } from './charts'
import { directionArrows, directionLabels, gapThresholdMs, withGaps } from './series'
import { useObservations } from './useObservations'

interface Props {
  code: string
  chart: ChartSpec
  variables: StationVariable[]
  expectedIntervalSeconds: number
  range: { from: string; to: string }
  timeZone: string
}

export function StationChart({ code, chart, variables, expectedIntervalSeconds, range, timeZone }: Props) {
  // Hooks run in a fixed order: a chart has at most two line series and one arrow series.
  const first = useObservations(code, chart.series[0].variable, range)
  const second = useObservations(code, chart.series[1]?.variable ?? '', range, chart.series.length > 1)
  const arrowsQuery = useObservations(code, chart.arrows?.variable ?? '', range, chart.arrows !== undefined)
  const queries = chart.series.length > 1 ? [first, second] : [first]
  const pending = queries.some((q) => q.isPending) || (chart.arrows !== undefined && arrowsQuery.isPending)
  const failed = queries.some((q) => q.isError) || arrowsQuery.isError

  const model = useMemo(() => {
    if (pending || failed) {
      return null
    }

    const maxGap = gapThresholdMs(expectedIntervalSeconds)
    const plotted: (PlottedSeries & { gaps: number; count: number })[] = chart.series.map((spec, i) => {
      const points = queries[i].data ?? []
      const { data, gaps } = withGaps(points, maxGap, spec.transform)
      return { spec, data, gaps, count: points.length }
    })
    const convention = chart.arrows ? conventionOf(variables, chart.arrows.variable) : null
    const directions = chart.arrows ? (arrowsQuery.data ?? []) : []
    const arrows = directionArrows(directions, convention)
    const labels = directionLabels(directions, convention)
    const arrowName = chart.arrows ? arrowSeriesName(chart.arrows.subject, convention) : null
    return { plotted, arrows, labels, arrowName, convention }
    // The query results are the inputs; their data references change only when they refetch.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pending, failed, first.data, second.data, arrowsQuery.data, chart, variables, expectedIntervalSeconds])

  const option = useMemo(
    () =>
      model &&
      buildChartOption({
        chart, series: model.plotted, arrows: model.arrows, directionLabels: model.labels, arrowName: model.arrowName, range, timeZone,
      }),
    [model, chart, range, timeZone],
  )

  const main = model?.plotted[0]
  const headingId = `chart-${chart.id}`
  return (
    <figure aria-labelledby={headingId} className="rounded-[3px] border border-rule bg-chart px-4 pt-3.5 pb-3 sm:px-5">
      <div className="flex items-baseline justify-between gap-3">
        <h3 id={headingId} className="font-condensed text-base font-semibold text-ink">
          {chart.title} <span className="font-sans text-sm font-normal text-ink-faint">({chart.unit})</span>
        </h3>
        {model?.arrowName && model.arrows.length > 0 && (
          <span className="flex items-center gap-1 text-xs text-ink-soft">
            <svg viewBox="0 0 10 14" className="h-3 w-2.5 fill-ink/80" aria-hidden="true">
              <path d="M5 0 L10 7 L6.2 6 L6.2 14 L3.8 14 L3.8 6 L0 7 Z" />
            </svg>
            {model.arrowName}
          </span>
        )}
      </div>

      {pending ? (
        <div className="mt-2 h-52 animate-pulse rounded-sm bg-shoal/60" aria-label="Loading chart" />
      ) : failed ? (
        <p className="mt-2 flex h-52 items-center justify-center text-sm text-ink-soft" role="alert">
          Couldn&apos;t load these readings.
        </p>
      ) : main && main.count === 0 ? (
        <p className="mt-2 flex h-52 items-center justify-center rounded-sm bg-[repeating-linear-gradient(135deg,var(--color-unknown-wash)_0_6px,transparent_6px_12px)] text-sm text-unknown italic">
          No readings in the last 7 days
        </p>
      ) : (
        option && <Chart option={option} />
      )}

      {model && main && main.count > 0 && (
        <figcaption className="mt-1.5 flex flex-wrap gap-x-3 gap-y-0.5 text-xs text-ink-faint">
          <span>{main.count} readings</span>
          <span>
            {main.gaps === 0
              ? 'no gaps'
              : `${main.gaps} ${main.gaps === 1 ? 'gap' : 'gaps'}: the line breaks where readings are missing`}
          </span>
          {model.arrowName && model.arrows.length > 0 && (
            <span>
              Arrows above the chart: {model.arrowName.toLowerCase()}, drawn pointing the way it{' '}
              {chart.arrows?.subject === 'Wind' ? 'blows' : 'travels'}
            </span>
          )}
        </figcaption>
      )}
    </figure>
  )
}

function Chart({ option }: { option: EChartsCoreOption }) {
  const ref = useECharts<HTMLDivElement>(option)
  return <div ref={ref} className="mt-1 h-52 w-full sm:h-56" aria-hidden="true" />
}
