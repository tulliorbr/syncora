import { defineConfig, devices } from '@playwright/test'

// E2E runs against the real stack: the API (serving the built SPA, same origin) + PostgreSQL.
// Locally: `docker compose up -d postgres` (or any Postgres) and `npm run build` first; CI does the same.
const baseURL = process.env.E2E_BASE_URL ?? 'http://localhost:5080'

export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['github'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    locale: 'pt-BR',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: process.env.E2E_BASE_URL
    ? undefined
    : {
        command: 'dotnet run --project ../backend/src/Syncora.Api --no-launch-profile --urls http://localhost:5080',
        url: 'http://localhost:5080/health/ready',
        reuseExistingServer: true,
        timeout: 180_000,
        env: {
          ASPNETCORE_ENVIRONMENT: 'Development',
          RateLimiting__Enabled: 'false',
          ConnectionStrings__Default: process.env.E2E_DB ?? 'Host=localhost;Port=5544;Database=syncora_e2e;Username=syncora;Password=syncora',
        },
      },
})
