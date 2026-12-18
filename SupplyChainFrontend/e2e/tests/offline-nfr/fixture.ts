// Own copy of the till.ts fixture: till.ts' terminal picker regex /\bT5\b/ never matches the button text "Till 5T5 · E2E Pharmacy"
// ("5T5" has no word boundary), so every terminal other than a lucky one hangs in the picker. Reported to the lead.
import { Page, test as base, expect } from '@playwright/test';
import { call, login } from '../api';
import { ADMIN, TERMINAL, seed } from '../till';

export async function prepareDevice(page: Page): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 90_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill(ADMIN.email);
        await page.locator('#pos-pw').fill(ADMIN.password);
        await page.getByRole('button', { name: 'Sign in' }).click();
        await expect(picker.or(pin)).toBeVisible({ timeout: 90_000 });
    }
    if (await picker.isVisible()) {
        await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
        await expect(pin).toBeVisible({ timeout: 90_000 });
    }
}

export const test = base.extend<{}, { shared: Page }>({
    shared: [
        async ({ browser }, use) => {
            const s = seed();
            const token = await login(ADMIN.email, ADMIN.password);
            await call('POST', `pos/terminals/${(s.terminals ?? { T1: s.terminal.uuid })[TERMINAL]}/unbind`, {}, token);
            const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
            const page = await ctx.newPage();
            await prepareDevice(page);
            await use(page);
            await ctx.close();
        },
        { scope: 'worker', timeout: 360_000 }
    ],
    page: async ({ shared }, use) => { await use(shared); }
});
export { expect };
