import { defineConfig, devices } from "@playwright/test";

import { hostPort, previewPort } from "./e2e-host/ports.ts";

// End-to-end tests against the real host (`pnpm run test:e2e:host`): the production build,
// served by `vite preview`, proxies /api, /bff and the OIDC callbacks to Grant.Host, which the
// global setup starts on a migrated PostgreSQL in a container, signing users in with a fake
// OpenID Connect provider. Needs Docker and the .NET SDK. Each test makes its own users and
// databases, so the tests run in parallel on one host.

export default defineConfig({
  testDir: "./e2e-host",
  outputDir: "./test-results-host",
  fullyParallel: true,
  forbidOnly: Boolean(process.env.CI),
  retries: process.env.CI ? 2 : 0,
  reporter: process.env.CI
    ? [
        ["github"],
        ["html", { open: "never", outputFolder: "playwright-report-host" }],
      ]
    : "list",
  globalSetup: "./e2e-host/stack.ts",
  use: {
    baseURL: `http://localhost:${String(previewPort)}`,
    trace: "on-first-retry",
  },
  projects: [{ name: "host", use: { ...devices["Desktop Chrome"] } }],
  webServer: {
    command: `pnpm run build && pnpm exec vite preview --port ${String(previewPort)} --strictPort`,
    port: previewPort,
    reuseExistingServer: false,
    env: { services__host__http__0: `http://127.0.0.1:${String(hostPort)}` },
  },
});
