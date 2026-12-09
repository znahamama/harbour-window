import { useQuery } from '@tanstack/react-query'
import { getObservations, type ObservationPoint } from '../../api/generated'

const PAGE_LIMIT = '5000'

/**
 * Every reading of one variable in the range, following `nextCursor` until the API says there is no more.
 * Seven days fit one page at today's rates, but a station that starts reporting every minute must not
 * silently lose its older readings.
 */
export function useObservations(code: string, variable: string, range: { from: string; to: string }, enabled = true) {
  return useQuery({
    queryKey: ['observations', code, variable, range.from, range.to],
    enabled,
    queryFn: async ({ signal }) => {
      const items: ObservationPoint[] = []
      let cursor: string | undefined
      do {
        const { data } = await getObservations({
          path: { code },
          query: cursor ? { variable, cursor, limit: PAGE_LIMIT } : { variable, from: range.from, to: range.to, limit: PAGE_LIMIT },
          signal,
          throwOnError: true,
        })
        items.push(...data.items)
        cursor = data.nextCursor ?? undefined
      } while (cursor)
      return items
    },
  })
}
