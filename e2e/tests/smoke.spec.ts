import { expect, test } from '@playwright/test'

// docs/plan.md: the live site loads, shows at least 4 station cards each with a badge, and opens a
// station page whose chart renders. Any failed request or console error also fails the test.
test('overview lists the stations and a station page draws its charts', async ({ page }) => {
  const problems: string[] = []
  page.on('console', (m) => m.type() === 'error' && problems.push(`console: ${m.text()}`))
  page.on('pageerror', (e) => problems.push(`page error: ${e.message}`))
  page.on('requestfailed', (r) => {
    // ERR_ABORTED is the page cancelling its own fetch: leaving the overview mid-load cancels the
    // remaining station requests. Server failures still show as HTTP errors or other network errors.
    if (r.failure()?.errorText !== 'net::ERR_ABORTED') problems.push(`request failed: ${r.url()} ${r.failure()?.errorText}`)
  })
  page.on('response', (r) => r.status() >= 400 && problems.push(`HTTP ${r.status()}: ${r.url()}`))

  await page.goto('/')
  const cards = page.locator('article')
  await expect(cards.first()).toBeVisible()
  expect(await cards.count()).toBeGreaterThanOrEqual(4)
  for (const card of await cards.all()) {
    await expect(card.locator('[data-status]')).toHaveCount(1)
  }

  // Follow the first card's link, as a visitor would (client-side routing).
  const link = cards.first().getByRole('heading').getByRole('link')
  const name = (await link.textContent())?.trim() ?? ''
  await link.click()
  await expect(page).toHaveURL(/\/stations\/[a-z0-9-]+$/)
  await expect(page.getByRole('heading', { level: 2, name })).toBeVisible()

  // ECharts draws into an SVG inside each chart's figure; the arrow legend icon is aria-hidden.
  const chartSvg = page.locator('figure svg:not([aria-hidden="true"])').first()
  await expect(chartSvg).toBeVisible()
  expect(await chartSvg.locator('path').count()).toBeGreaterThan(10)

  // A direct visit to a station route works too (the SPA-routing CloudFront Function).
  const direct = await page.goto(page.url())
  expect(direct?.status()).toBe(200)
  await expect(page.getByRole('heading', { level: 2, name })).toBeVisible()

  expect(problems).toEqual([])
})

// A problem's `type` is a relative reference (RFC 9457) that should open its section of /docs. The ids
// come from Scalar, so this catches an upgrade that renames them.
test('a problem type resolves to its heading in the API docs', async ({ page, request }) => {
  const url = '/v1/stations/nowhere'
  const response = await request.get(url)
  expect(response.status()).toBe(404)
  const { type } = await response.json()
  expect(type).toBe('/docs#v1/description/unknown-station')

  await page.goto(new URL(type, response.url()).href)
  const id = decodeURIComponent(new URL(page.url()).hash.slice(1))
  await expect(page.locator(`h3[id="${id}"]`)).toBeVisible()
  await expect(page.locator(`h3[id="${id}"]`)).toHaveText('unknown-station')
})
