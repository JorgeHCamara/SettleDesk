import { defineConfig, devices } from '@playwright/test';

// Runs against a stack that is already up (make up). The main flow uploads INV-8841 and
// realizes the CTR-1042 delivery, so it needs a fresh database: run `make reset` first.
// A slow machine can give the pipeline more time: SETTLEDESK_PIPELINE_TIMEOUT_MS (see main-flow.spec.ts).
const pipelineTimeout = Number(process.env.SETTLEDESK_PIPELINE_TIMEOUT_MS ?? 150_000);

export default defineConfig({
  testDir: '.',
  timeout: pipelineTimeout + 30_000 + (pipelineTimeout > 150_000 ? 90_000 : 0),
  expect: { timeout: 15_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  outputDir: 'test-results',
  use: {
    baseURL: process.env.SETTLEDESK_URL ?? 'http://localhost',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
});
