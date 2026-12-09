import { LineChart, ScatterChart } from 'echarts/charts'
import { GridComponent, LegendComponent, TooltipComponent } from 'echarts/components'
import { init, use as registerParts, type EChartsCoreOption, type EChartsType } from 'echarts/core'
import { SVGRenderer } from 'echarts/renderers'
import { useEffect, useRef } from 'react'

// Only what the charts use, so the bundle carries no unused chart types. SVG keeps lines crisp at any
// zoom; each chart has a few hundred points, well within what SVG handles.
registerParts([LineChart, ScatterChart, GridComponent, LegendComponent, TooltipComponent, SVGRenderer])

/**
 * Renders an ECharts option into the returned ref's element.
 *
 * The chart is created in an effect and disposed in that effect's cleanup, never during render. Under
 * StrictMode, React mounts, cleans up and mounts again: the first instance is disposed before the second is
 * created, so exactly one chart is live and none leaks. The option effect, declared after it, runs after it
 * on every mount (StrictMode's second one included) and applies each new option to the live chart.
 */
export function useECharts<T extends HTMLElement>(option: EChartsCoreOption) {
  const ref = useRef<T>(null)
  const chart = useRef<EChartsType | null>(null)

  useEffect(() => {
    const element = ref.current
    if (!element) {
      return
    }

    const instance = init(element, null, { renderer: 'svg' })
    chart.current = instance

    const observer = typeof ResizeObserver === 'undefined' ? null : new ResizeObserver(() => instance.resize())
    observer?.observe(element)

    return () => {
      observer?.disconnect()
      instance.dispose()
      if (chart.current === instance) {
        chart.current = null
      }
    }
  }, [])

  useEffect(() => {
    chart.current?.setOption(option, { notMerge: true })
  }, [option])

  return ref
}
