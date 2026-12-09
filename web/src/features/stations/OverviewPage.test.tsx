import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { createMemoryRouter, RouterProvider } from 'react-router'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { routes } from '../../app/router'
import { NOW } from '../../test/fixtures'
import { server } from '../../test/server'

function renderOverview() {
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={createMemoryRouter(routes, { initialEntries: ['/'] })} />
    </QueryClientProvider>,
  )
}

async function card(name: string) {
  return screen.findByRole('article', { name })
}

describe('OverviewPage', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(NOW)
  })
  afterEach(() => vi.useRealTimers())

  it('shows each station with a freshness badge and its update time in Newfoundland time', async () => {
    renderOverview()

    const holyrood = await card('Holyrood Buoy 2')
    expect(within(holyrood).getByText('Live')).toBeInTheDocument()
    expect(within(holyrood).getByText('8:56 AM NST')).toBeInTheDocument()
    expect(within(holyrood).getByText('· 1 h 3 min ago')).toBeInTheDocument()

    expect(within(await card("St. John's Buoy")).getByText('Stale')).toBeInTheDocument()
    expect(within(await card("St. John's West Climate")).getByText('Offline')).toBeInTheDocument()
    const argentia = await card('Argentia Buoy')
    expect(within(argentia).getByText('No data yet')).toBeInTheDocument()
    expect(within(argentia).getByText('No readings received yet')).toBeInTheDocument()
  })

  it('shows wind in knots with gusts and direction', async () => {
    renderOverview()
    const wind = await within(await card('Holyrood Buoy 2')).findByRole('region', { name: 'Wind' })
    expect(within(wind).getByText('17')).toBeInTheDocument()
    expect(within(wind).getByText('25 kn')).toBeInTheDocument()
    expect(within(wind).getByText('WSW 240°')).toBeInTheDocument()
  })

  it("marks Holyrood's empty sensors as no recent data, value by value", async () => {
    renderOverview()
    const holyrood = await card('Holyrood Buoy 2')
    const sea = await within(holyrood).findByRole('region', { name: 'Sea' })
    const row = (label: string) => within(sea).getByText(label).parentElement!

    for (const label of ['Water temperature', 'Surface current', 'Current direction']) {
      expect(within(row(label)).getByText('No recent data')).toBeInTheDocument()
    }
    expect(within(row('Waves (significant)')).getByText('0.2 m')).toBeInTheDocument()
    expect(within(row('Wave direction')).getByText('toward')).toBeInTheDocument()
    expect(within(sea).getAllByText('No recent data')).toHaveLength(3)
  })

  it("links each card to the station's page", async () => {
    renderOverview()
    const holyrood = await card('Holyrood Buoy 2')
    expect(within(holyrood).getByRole('link', { name: 'Holyrood Buoy 2' })).toHaveAttribute('href', '/stations/holyrood-buoy-2')
    expect(within(holyrood).getByRole('link', { name: /7-day charts/ })).toHaveAttribute('href', '/stations/holyrood-buoy-2')
  })

  it('shows the NAV CANADA notice on CYYT only', async () => {
    renderOverview()
    const notice = 'Observational data provided by NAV CANADA. All rights reserved.'
    expect(within(await card("St. John's International")).getByText(notice)).toBeInTheDocument()
    expect(within(await card("St. John's West Climate")).queryByText(notice)).not.toBeInTheDocument()
  })

  it('puts attributions from /v1/sources and the not-for-navigation notice in the footer', async () => {
    renderOverview()
    const footer = screen.getByRole('contentinfo')
    expect(within(footer).getByText(/Not for navigation or safety-of-life decisions/i)).toBeInTheDocument()
    expect(await within(footer).findByText('SmartAtlantic ERDDAP')).toBeInTheDocument()
    expect(within(footer).getByRole('link', { name: 'CC BY 4.0' })).toHaveAttribute('href', 'https://creativecommons.org/licenses/by/4.0/')
    expect(within(footer).getByRole('link', { name: 'ECCC Data Server End-use Licence' })).toBeInTheDocument()
    expect(within(footer).getByText(/Data Source: Environment and Climate Change Canada/)).toBeInTheDocument()
    expect(await within(footer).findByText("St. John's International:")).toBeInTheDocument()
  })

  it('says so when the API cannot be reached', async () => {
    server.use(http.get('*/v1/stations', () => HttpResponse.json({ title: 'Service Unavailable', status: 503 }, { status: 503 })))
    renderOverview()
    expect(await screen.findByText(/can.t reach its API/)).toBeInTheDocument()
  })
})
