import { defineConfig } from '@playwright/test'

// Runs against an already running stack: docker compose --profile simulator up -d --build
// A <select> inside its <label> takes its selected option into its accessible name ("Device Living room"), and
// getByLabel also matches any aria-label containing the text (a chart about "the Device's clock"), so pick a labelled
// select by role and name prefix: getByRole('combobox', { name: /^Device/ }).
export default defineConfig({
  testDir: 'e2e',
  // The tests share one running home, and some change it, so they take turns.
  workers: 1,
  use: {
    baseURL: process.env.HOMESTAT_URL ?? 'http://localhost:8080',
  },
})
