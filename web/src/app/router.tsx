import { createBrowserRouter } from 'react-router'
import { OverviewPage } from '../features/stations/OverviewPage'
import { Layout } from './Layout'
import { NotFoundPage } from './NotFoundPage'

export const routes = [
  {
    Component: Layout,
    children: [
      { index: true, Component: OverviewPage },
      { path: '*', Component: NotFoundPage },
    ],
  },
]

export const router = createBrowserRouter(routes)
