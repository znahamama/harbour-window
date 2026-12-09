import { createBrowserRouter } from 'react-router'
import { OverviewPage } from '../features/stations/OverviewPage'
import { Layout } from './Layout'
import { NotFoundPage } from './NotFoundPage'
import { PageShell } from './PageShell'

export const routes = [
  {
    Component: Layout,
    // Shown on a direct visit to /stations/... while its chunk loads.
    HydrateFallback: PageShell,
    children: [
      { index: true, Component: OverviewPage },
      {
        path: 'stations/:code',
        // Loaded on first visit, so the overview does not download ECharts.
        lazy: async () => ({ Component: (await import('../features/station/StationPage')).StationPage }),
      },
      { path: '*', Component: NotFoundPage },
    ],
  },
]

export const router = createBrowserRouter(routes)
