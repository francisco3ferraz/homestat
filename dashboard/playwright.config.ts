import { defineConfig } from '@playwright/test'
import { adminSession } from './e2e/admin.ts'

// Runs against an already running stack with the simulator and the console Notifier; scripts/e2e.sh starts one.
// The "log in" project logs in once and saves the session; every other test starts with it, unless it says otherwise.
// A <select> inside its <label> takes its selected option into its accessible name ("Device Living room"), and
// getByLabel also matches any aria-label containing the text (a chart about "the Device's clock"), so pick a labelled
// select by role and name prefix: getByRole('combobox', { name: /^Device/ }).
export default defineConfig({
  testDir: 'e2e',
  // The tests share one running home, and some change it, so they take turns.
  workers: 1,
  // CI uploads the HTML report of a failed run, with its traces.
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: process.env.HOMESTAT_URL ?? 'http://localhost:8080',
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'log in', testMatch: /\.setup\.ts$/ },
    { name: 'dashboard', dependencies: ['log in'], use: { storageState: adminSession } },
  ],
})
