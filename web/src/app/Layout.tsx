import { Link, Outlet, ScrollRestoration } from 'react-router'
import { SiteFooter } from './SiteFooter'

export function Layout() {
  return (
    <div className="flex min-h-svh flex-col">
      <header className="contours bg-harbour text-chart">
        <div className="mx-auto flex max-w-6xl items-center gap-3 px-4 pt-6 pb-5 sm:px-6">
          <Mark />
          <div>
            <h1 className="font-condensed text-[1.7rem] leading-none font-semibold tracking-tight">
              <Link to="/" className="focus-visible:outline-chart">Harbour Window</Link>
            </h1>
            <p className="mt-1 text-sm text-shoal/80">Live sea and weather around St. John&apos;s and Conception Bay</p>
          </div>
        </div>
        <p className="border-t border-white/10 bg-harbour-deep/60 px-4 py-1.5 text-center font-condensed text-[11px] font-medium tracking-[0.14em] text-[#f1c983] uppercase">
          Not for navigation or safety-of-life decisions
        </p>
      </header>
      <main className="mx-auto w-full max-w-6xl flex-1 px-4 sm:px-6">
        <Outlet />
      </main>
      <SiteFooter />
      <ScrollRestoration />
    </div>
  )
}

/** A window frame over two swells: the site's mark (also the favicon). */
function Mark() {
  return (
    <svg viewBox="0 0 32 32" className="size-10 shrink-0" aria-hidden="true">
      <rect x="2" y="2" width="28" height="28" rx="3" className="fill-chart/10 stroke-chart/70" strokeWidth="1.5" />
      <line x1="16" y1="2.5" x2="16" y2="14" className="stroke-chart/70" strokeWidth="1.5" />
      <line x1="2.5" y1="14" x2="29.5" y2="14" className="stroke-chart/70" strokeWidth="1.5" />
      <path d="M4 20.5c3 0 3-2.5 6-2.5s3 2.5 6 2.5 3-2.5 6-2.5 3 2.5 6 2.5" className="fill-none stroke-[#8fc1d4]" strokeWidth="1.8" strokeLinecap="round" />
      <path d="M4 26c3 0 3-2.5 6-2.5s3 2.5 6 2.5 3-2.5 6-2.5 3 2.5 6 2.5" className="fill-none stroke-[#8fc1d4]/60" strokeWidth="1.8" strokeLinecap="round" />
    </svg>
  )
}
