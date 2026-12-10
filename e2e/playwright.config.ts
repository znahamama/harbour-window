import { defineConfig, devices } from '@playwright/test'

// SITE_URL is the CloudFront URL (a repo variable in CI). The smoke test only reads the live site.
const baseURL = process.env.SITE_URL
if (!baseURL) {
  throw new Error('Set SITE_URL to the site to test, e.g. https://d1uc3bnsk2jxgl.cloudfront.net')
}

export default defineConfig({
  testDir: 'tests',
  timeout: 60_000,
  expect: { timeout: 20_000 },
  // A deploy just finished: allow one retry for a cold cache or a task still settling.
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
})
