// Own copy of the till.ts fixture: the terminal picker's accessible name is "Till 8T8 · E2E Pharmacy" (no space), so the
// shared /\bT8\b/ never matches; here the button is found by "T8 ·".
import { Page, test as base } from '@playwright/test';
import { call, login } from '../api';
import { ADMIN, expect, seed } from '../till';

const TERMINAL = process.env.E2E_TERMINAL ?? 'T8';

async function prepareDevice(page: Page): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 240_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill(ADMIN.email);
        await page.locator('#pos-pw').fill(ADMIN.password);
        // A slow API makes the till's 20 s login call fail with 'The server could not be reached': press Sign in again.
        for (let i = 0; i < 8; i++) {
            await page.getByRole('button', { name: 'Sign in' }).click();
            if (await picker.or(pin).waitFor({ timeout: 60_000 }).then(() => true, () => false)) break;
        }
        await expect(picker.or(pin)).toBeVisible({ timeout: 60_000 });
    }
    if (await picker.isVisible()) {
        await picker.getByRole('button', { name: new RegExp(`${TERMINAL}\\s*·`) }).first().click();
        await expect(pin).toBeVisible({ timeout: 180_000 });
    }
}

export const test = base.extend<{}, { shared: Page }>({
    shared: [
        async ({ browser }, use) => {
            const s = seed();
            const token = await login(ADMIN.email, ADMIN.password);
            await call('POST', `pos/terminals/${s.terminals[TERMINAL]}/unbind`, {}, token);
            const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
            const page = await ctx.newPage();
            await prepareDevice(page);
            await use(page);
            await ctx.close();
        },
        { scope: 'worker', timeout: 600_000 }
    ],
    page: async ({ shared }, use) => { await use(shared); }
});
export { expect };
