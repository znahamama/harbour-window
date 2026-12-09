import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { RouterProvider } from 'react-router/dom'
import { router } from './app/router'
import './index.css'

// The API caches /latest and /stations for 60 seconds and ingests every 15 minutes, so polling once a minute
// is as fresh as the data gets.
const queryClient = new QueryClient({
  defaultOptions: {
    queries: { staleTime: 60_000, refetchInterval: 60_000, retry: 2 },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <RouterProvider router={router} />
    </QueryClientProvider>
  </StrictMode>,
)
