import { render } from '@testing-library/react'
import { StrictMode } from 'react'
import { beforeEach, describe, expect, it, vi } from 'vitest'

const instances: { setOption: ReturnType<typeof vi.fn>; dispose: ReturnType<typeof vi.fn>; resize: ReturnType<typeof vi.fn> }[] = []
vi.mock('echarts/core', () => ({
  use: vi.fn(),
  init: vi.fn(() => {
    const instance = { setOption: vi.fn(), dispose: vi.fn(), resize: vi.fn() }
    instances.push(instance)
    return instance
  }),
}))

const { useECharts } = await import('./useECharts')

function Chart({ option }: { option: Record<string, unknown> }) {
  const ref = useECharts<HTMLDivElement>(option)
  return <div ref={ref} />
}

describe('useECharts', () => {
  beforeEach(() => {
    instances.length = 0
  })

  it('survives StrictMode: the first chart is disposed, exactly one stays live with the option', () => {
    const option = { series: [] }
    const { unmount } = render(<StrictMode><Chart option={option} /></StrictMode>)

    expect(instances).toHaveLength(2)
    expect(instances[0].dispose).toHaveBeenCalledTimes(1)
    expect(instances[1].dispose).not.toHaveBeenCalled()
    expect(instances[1].setOption).toHaveBeenLastCalledWith(option, { notMerge: true })

    unmount()
    expect(instances[1].dispose).toHaveBeenCalledTimes(1)
  })

  it('applies a new option to the live chart without recreating it', () => {
    const { rerender } = render(<Chart option={{ a: 1 }} />)
    const next = { a: 2 }
    rerender(<Chart option={next} />)

    expect(instances).toHaveLength(1)
    expect(instances[0].setOption).toHaveBeenLastCalledWith(next, { notMerge: true })
  })
})
