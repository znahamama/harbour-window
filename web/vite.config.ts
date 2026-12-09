import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vitest/config'

// In development, /v1 goes to the live API through CloudFront (override with HW_API_ORIGIN), so the
// site runs against real data with the same relative URLs it uses in production.
const apiOrigin = process.env.HW_API_ORIGIN ?? 'https://d1uc3bnsk2jxgl.cloudfront.net'

export default defineConfig({
  plugins: [react(), tailwindcss()],
  // The station page's lazy chunk is mostly ECharts (~540 kB, 184 kB gzipped); the overview chunk is
  // ~385 kB. Warn only above that, so a real regression still shows.
  build: { chunkSizeWarningLimit: 600 },
  server: {
    proxy: {
      '/v1': { target: apiOrigin, changeOrigin: true },
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
  },
})
