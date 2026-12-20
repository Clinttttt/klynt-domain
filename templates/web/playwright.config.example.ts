import { defineConfig, devices } from '@playwright/test';

// Browser tests (Klynt's docs/stacks/web.md, Browser tests): a few journeys through the real screens, API and database.
// `npm run e2e` first runs ..\dev.ps1 start (the API on a new throwaway database), then Playwright starts the dev server below.
// Copy next to the web app's package.json, with proxy.conf.example.mjs (Angular) and e2e/journeys.spec.ts.
export default defineConfig({
  testDir: 'e2e',
  workers: 1,   // the journeys share one database
  reporter: 'list',
  // channel 'chrome' uses the installed Chrome, so a Playwright update downloads no browser. Without Chrome: delete it and run npx playwright install chromium.
  use: { ...devices['Desktop Chrome'], channel: 'chrome', baseURL: 'http://localhost:4300', screenshot: 'only-on-failure', trace: 'retain-on-failure' },
  webServer: {
    command: 'npx ng serve --port 4300 --proxy-config proxy.conf.mjs',   // Vite (React): 'npx vite --port 4300 --strictPort'
    url: 'http://localhost:4300',
    timeout: 120_000,
  },
});
