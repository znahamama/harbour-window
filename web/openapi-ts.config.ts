import { defineConfig } from '@hey-api/openapi-ts'

// The client is generated from the committed contract and committed itself (the generator is pre-1.0).
// Regenerate with `npm run generate:api` after the API changes.
export default defineConfig({
  input: '../contracts/openapi.v1.json',
  output: 'src/api/generated',
  plugins: [
    '@hey-api/client-fetch',
    { name: '@tanstack/react-query', queryOptions: true },
  ],
})
