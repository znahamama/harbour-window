import '@testing-library/jest-dom/vitest'
import { cleanup } from '@testing-library/react'
import { afterAll, afterEach, beforeAll } from 'vitest'
import { client } from '../api/generated/client.gen'
import { server } from './server'

// Node's fetch needs absolute URLs; in the browser the client's relative "/" base is right.
client.setConfig({ baseUrl: 'http://localhost' })

beforeAll(() => server.listen({ onUnhandledFrame: 'error' }))
afterEach(() => {
  cleanup()
  server.resetHandlers()
})
afterAll(() => server.close())
