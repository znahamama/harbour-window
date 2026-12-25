import { screen, within } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { NOW } from '../../test/fixtures'
import { renderAt } from '../../test/render'
// The route loads this module lazily, and it brings in ECharts. Importing it here loads it before any test
// starts; otherwise the first test's findBy timeout has to cover the import as well as the page's data.
import './StationPage'

async function chart(title: RegExp) {
  return screen.findByRole('figure', { name: title })
}

describe('StationPage', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(NOW)
  })
  afterEach(() => vi.useRealTimers())

  it('charts the buoy set: waves, wind, air temperature and pressure', async () => {
    renderAt('/stations/holyrood-buoy-2')
    expect(await screen.findByRole('heading', { level: 2, name: 'Holyrood Buoy 2' })).toBeInTheDocument()
    const titles = (await screen.findAllByRole('figure')).map((f) => within(f).getByRole('heading').textContent)
    expect(titles).toEqual(['Significant wave height (m)', 'Wind (kn)', 'Air temperature (°C)', 'Air pressure (hPa)'])
  })

  it('charts the land set: wind, temperature, pressure and humidity', async () => {
    renderAt('/stations/st-johns-international')
    await screen.findByRole('heading', { level: 2, name: "St. John's International" })
    const titles = (await screen.findAllByRole('figure')).map((f) => within(f).getByRole('heading').textContent)
    expect(titles).toEqual(['Wind (kn)', 'Air temperature (°C)', 'Air pressure (hPa)', 'Humidity (%)'])
  })

  it('reports the gap where readings are missing', async () => {
    renderAt('/stations/holyrood-buoy-2')
    const waves = await chart(/Significant wave height/)
    // 168 hourly slots minus the 6-hour hole.
    expect(await within(waves).findByText('162 readings')).toBeInTheDocument()
    expect(within(waves).getByText('1 gap: the line breaks where readings are missing')).toBeInTheDocument()
  })

  it('reports no gaps for an unbroken series', async () => {
    renderAt('/stations/st-johns-international')
    const wind = await chart(/^Wind/)
    expect(await within(wind).findByText('no gaps')).toBeInTheDocument()
  })

  it('labels wave and wind direction arrows "from" at Holyrood', async () => {
    renderAt('/stations/holyrood-buoy-2')
    expect(await within(await chart(/Significant wave height/)).findByText('Wave direction (from)')).toBeInTheDocument()
    expect(await within(await chart(/^Wind/)).findByText('Wind direction (from)')).toBeInTheDocument()

    const latest = await screen.findByRole('region', { name: 'Latest readings' })
    const waveRow = (await within(latest).findByText('Wave direction')).parentElement!
    expect(within(waveRow).getByText('from')).toBeInTheDocument()
    expect(within(latest).getByText('WSW 240°').parentElement).toHaveTextContent('from WSW 240°')
  })

  it('shows no banner for a live station, and per-value "no recent data" for its stopped sensors', async () => {
    renderAt('/stations/holyrood-buoy-2')
    const latest = await screen.findByRole('region', { name: 'Latest readings' })
    expect(await within(latest).findAllByText('No recent data')).toHaveLength(3)
    expect(screen.queryByRole('region', { name: 'Station status' })).not.toBeInTheDocument()
  })

  it.each([
    ['st-johns-buoy', 'stale', 'Readings are behind', /usually reports every 1 h/],
    ['st-johns-west-climate', 'offline', 'Station offline', /sent nothing for more than 3 days/],
    ['argentia-buoy', 'unknown', 'No readings yet', /has not received a reading/],
  ])('shows the %s banner as %s', async (code, status, title, body) => {
    renderAt(`/stations/${code}`)
    const banner = await screen.findByRole('region', { name: 'Station status' })
    expect(banner).toHaveAttribute('data-status', status)
    expect(within(banner).getByText(title)).toBeInTheDocument()
    expect(within(banner).getByText(body)).toBeInTheDocument()
  })

  it('shows the NAV CANADA notice on CYYT', async () => {
    renderAt('/stations/st-johns-international')
    expect(await screen.findByText('Observational data provided by NAV CANADA. All rights reserved.', { selector: 'main span' })).toBeInTheDocument()
  })

  it('says so for a station that does not exist', async () => {
    renderAt('/stations/nowhere')
    expect(await screen.findByRole('heading', { name: 'No such station' })).toBeInTheDocument()
  })
})
