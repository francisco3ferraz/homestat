import { defineConfig } from '@playwright/test'

// Runs against an already running stack: docker compose --profile simulator up -d --build
export default defineConfig({
  testDir: 'e2e',
  // The tests share one running home, and some change it, so they take turns.
  workers: 1,
  use: {
    baseURL: process.env.HOMESTAT_URL ?? 'http://localhost:8080',
  },
})
