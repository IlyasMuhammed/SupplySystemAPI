import { defineConfig } from '@playwright/test';

// Credentials come from the environment only (E2E_ADMIN_EMAIL / E2E_ADMIN_PASSWORD, E2E_PHARM_*), never from files.
export default defineConfig({
    testDir: './tests',
    workers: 1,
    fullyParallel: false,
    timeout: 240_000,
    expect: { timeout: 60_000 },
    reporter: [['list'], ['json', { outputFile: 'results.json' }]],
    use: {
        baseURL: process.env.E2E_BASE_URL ?? 'http://localhost:4200',
        ignoreHTTPSErrors: true,
        channel: 'chrome',
        screenshot: 'only-on-failure',
        trace: 'retain-on-failure',
        viewport: { width: 1280, height: 800 }
    }
});
