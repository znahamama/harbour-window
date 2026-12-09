import { useQuery } from '@tanstack/react-query'
import { listSourcesOptions, listStationsOptions } from '../api/generated/@tanstack/react-query.gen'

/** Attributions come from /v1/sources, so the footer always matches the licences the API reports. */
export function SiteFooter() {
  const sources = useQuery({ ...listSourcesOptions(), staleTime: 60 * 60_000, refetchInterval: false })
  // Shares the overview's cached station list; only used to name stations in their notices.
  const stations = useQuery(listStationsOptions())
  const stationName = (code: string) => stations.data?.items.find((s) => s.code === code)?.name ?? code

  return (
    <footer className="mt-14 bg-harbour-deep text-shoal/85">
      <div className="mx-auto max-w-6xl px-4 py-10 sm:px-6">
        <div className="rounded-[3px] border border-stale/60 bg-stale/10 px-4 py-3 text-sm leading-relaxed text-shoal">
          <p>
            <strong className="font-condensed font-semibold tracking-[0.12em] text-[#f1c983] uppercase">
              Not for navigation or safety-of-life decisions.
            </strong>{' '}
            Readings come from automated sensors and can be late, missing or wrong. Use official marine forecasts and
            warnings before going on the water.
          </p>
        </div>

        <div className="mt-8 grid gap-8 md:grid-cols-[2fr_1fr]">
          <section aria-labelledby="sources-heading">
            <h2 id="sources-heading" className="font-condensed text-xs font-semibold tracking-[0.18em] text-shoal/60 uppercase">
              Data sources
            </h2>
            {sources.isPending ? (
              <p className="mt-3 text-sm text-shoal/60">Loading attributions…</p>
            ) : sources.isError ? (
              <p className="mt-3 text-sm text-shoal/60">Attributions are unavailable right now.</p>
            ) : (
              <>
                <ul className="mt-3 space-y-4">
                  {sources.data.items.map((source) => (
                    <li key={source.code} className="text-sm leading-relaxed">
                      <p className="font-medium text-chart">{source.name}</p>
                      <p className="text-shoal/75">{source.attribution}</p>
                      <a
                        href={source.licenceUrl}
                        className="text-xs text-shoal underline decoration-shoal/40 underline-offset-2 hover:decoration-shoal"
                        rel="license noreferrer"
                        target="_blank"
                      >
                        {source.licence}
                      </a>
                    </li>
                  ))}
                </ul>
                {sources.data.stationNotices.length > 0 && (
                  <ul className="mt-4 space-y-1 text-xs text-shoal/70">
                    {sources.data.stationNotices.map((n) => (
                      <li key={n.station}>
                        <span className="text-shoal/90">{stationName(n.station)}:</span> {n.notice}
                      </li>
                    ))}
                  </ul>
                )}
              </>
            )}
          </section>

          <section aria-labelledby="api-heading">
            <h2 id="api-heading" className="font-condensed text-xs font-semibold tracking-[0.18em] text-shoal/60 uppercase">
              Open API
            </h2>
            <p className="mt-3 text-sm leading-relaxed text-shoal/75">
              Every number on this page comes from a public, versioned API you can use too.
            </p>
            <p className="mt-2 flex gap-4 text-sm">
              <a href="/docs" className="text-chart underline decoration-shoal/40 underline-offset-2 hover:decoration-chart">
                API docs
              </a>
              <a
                href="/openapi/v1.json"
                className="text-chart underline decoration-shoal/40 underline-offset-2 hover:decoration-chart"
              >
                OpenAPI document
              </a>
            </p>
          </section>
        </div>
      </div>
    </footer>
  )
}
