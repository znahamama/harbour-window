// Records the README's silent walkthrough GIF from the live site:
// overview → Holyrood Buoy 2's station page → /docs → an /observations call in Scalar's client.
//
//   cd e2e && SITE_URL=https://<site> npm run demo
//
// Writes docs/media/demo.gif and docs/media/overview.png. Needs ffmpeg on PATH. Headless video has
// no mouse pointer, so a small cursor is drawn into the page to show where each click lands.
import { execFileSync } from 'node:child_process'
import { mkdtempSync, readdirSync, rmSync, statSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { chromium, type Locator, type Page } from '@playwright/test'

const site = process.env.SITE_URL?.replace(/\/$/, '')
if (!site) throw new Error('Set SITE_URL to the live site, e.g. https://d1uc3bnsk2jxgl.cloudfront.net')

const media = resolve(dirname(fileURLToPath(import.meta.url)), '../../docs/media')
const size = { width: 1280, height: 800 }
const maxGifBytes = 5_000_000

const cursorScript = () => {
  addEventListener('DOMContentLoaded', () => {
    const dot = document.createElement('div')
    dot.style.cssText =
      'position:fixed;z-index:2147483647;pointer-events:none;width:18px;height:18px;margin:-9px 0 0 -9px;' +
      'border-radius:50%;background:rgba(231,111,81,.85);border:2px solid #fff;box-shadow:0 1px 4px rgba(0,0,0,.4);' +
      'left:-40px;top:-40px;transition:transform .12s'
    document.body.appendChild(dot)
    addEventListener('mousemove', (e) => { dot.style.left = `${e.clientX}px`; dot.style.top = `${e.clientY}px` }, true)
    addEventListener('mousedown', () => { dot.style.transform = 'scale(.6)' }, true)
    addEventListener('mouseup', () => { dot.style.transform = '' }, true)
  })
}

let last = { x: size.width / 2, y: size.height / 2 }
async function moveTo(page: Page, target: Locator) {
  await target.scrollIntoViewIfNeeded()
  const box = await target.boundingBox()
  if (!box) throw new Error(`no box for ${target}`)
  const to = { x: box.x + Math.min(box.width / 2, 60), y: box.y + box.height / 2 }
  await page.mouse.move(last.x, last.y)
  await page.mouse.move(to.x, to.y, { steps: 18 })
  last = to
}
async function click(page: Page, target: Locator) {
  await moveTo(page, target)
  await page.waitForTimeout(250)
  await page.mouse.down()
  await page.mouse.up()
}
async function scrollTo(page: Page, top: number) {
  await page.evaluate((y) => window.scrollTo({ top: y, behavior: 'smooth' }), top)
  await page.waitForTimeout(1200)
}

const videoDir = mkdtempSync(join(tmpdir(), 'hw-demo-'))
const browser = await chromium.launch()
const context = await browser.newContext({ viewport: size, recordVideo: { dir: videoDir, size } })
await context.addInitScript(cursorScript)
const page = await context.newPage()
const videoStart = Date.now()

// 1. Overview. Wait until every card has its data before the GIF starts.
await page.goto(`${site}/`)
await page.locator('article [data-status]').nth(3).waitFor()
await page.waitForTimeout(800)
await page.screenshot({ path: join(media, 'overview.png'), fullPage: true })
const trimStart = (Date.now() - videoStart) / 1000
await page.mouse.move(last.x, last.y)
await page.waitForTimeout(2000)

const holyrood = page.locator('article', { hasText: 'Holyrood Buoy 2' })
await moveTo(page, holyrood.getByText('No recent data').first()) // the dead water-temperature sensor
await page.waitForTimeout(1800)
await moveTo(page, holyrood.locator('[data-status]'))
await page.waitForTimeout(1200)

// 2. Holyrood Buoy 2's station page: 7-day charts that break at gaps.
await click(page, holyrood.getByRole('heading').getByRole('link'))
await page.locator('figure svg:not([aria-hidden="true"])').first().waitFor()
await page.waitForTimeout(2500)
await scrollTo(page, 260)
await page.waitForTimeout(2500)
await scrollTo(page, 640)
await page.waitForTimeout(2000)

// 3. /docs, through the footer link a visitor would use.
await click(page, page.getByRole('link', { name: 'API docs' }))
await page.getByRole('link', { name: /time series within the last 31 days/ }).first().waitFor()
await page.waitForTimeout(2500)
await click(page, page.getByRole('link', { name: /time series within the last 31 days/ }).first())
await page.waitForTimeout(2500)

// 4. Run /observations from Scalar's client and show the signed nextCursor.
await click(page, page.locator('button.show-api-client-button', { hasText: '/observations' }))
await page.waitForTimeout(1500)
for (const [row, text] of [['code', 'holyrood-buoy-2'], ['variable', 'wave_height_significant'], ['limit', '3']]) {
  await click(page, page.locator(`tr#${row} [data-placeholder="Value"]`).filter({ visible: true }).first())
  await page.keyboard.type(text, { delay: 45 })
}
await page.waitForTimeout(500)
await click(page, page.getByRole('button', { name: /^Send/ }).filter({ visible: true }).first())
const cursorLine = page.getByText('"nextCursor"').filter({ visible: true }).last()
await page.getByText('200 OK').filter({ visible: true }).first().waitFor()
await page.waitForTimeout(1800)
await moveTo(page, page.getByText('"items"').filter({ visible: true }).last())
await page.mouse.wheel(0, 520)
await page.waitForTimeout(800)
await moveTo(page, cursorLine)
await page.waitForTimeout(3500)

const duration = (Date.now() - videoStart) / 1000 - trimStart
await context.close() // flushes the video
await browser.close()

const video = join(videoDir, readdirSync(videoDir).find((f) => f.endsWith('.webm'))!)
const gif = join(media, 'demo.gif')
for (const [fps, width] of [[10, 960], [8, 880], [8, 800], [6, 800]] as const) {
  execFileSync('ffmpeg', [
    '-y', '-loglevel', 'error', '-ss', trimStart.toFixed(2), '-i', video,
    '-vf', `fps=${fps},scale=${width}:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=96:stats_mode=diff[p];[b][p]paletteuse=dither=bayer:bayer_scale=5:diff_mode=rectangle`,
    '-loop', '0', gif,
  ])
  const bytes = statSync(gif).size
  console.log(`demo.gif: ${duration.toFixed(1)} s, ${fps} fps, ${width}px wide, ${(bytes / 1e6).toFixed(2)} MB`)
  if (bytes <= maxGifBytes) break
}
rmSync(videoDir, { recursive: true, force: true })
if (statSync(gif).size > maxGifBytes) throw new Error('demo.gif is still over 5 MB')
