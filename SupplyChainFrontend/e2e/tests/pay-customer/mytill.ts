// Own copy of the till fixture: till.ts matches the terminal button with /\bT3\b/, but the accessible name is "Till 3T3 · ..."
// so there is no word boundary before T3 and the picker click times out. Reported to the lead.
import { Page, test as base, expect } from '@playwright/test';
import { call, login } from '../api';
import { ADMIN, TERMINAL, seed } from '../till';

export async function prepareDevice(page: Page): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 200_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill(ADMIN.email);
        await page.locator('#pos-pw').fill(ADMIN.password);
        // the API is sometimes overloaded ("The server could not be reached"): retry the sign-in a few times
        for (let i = 0; i < 5; i++) {
            await page.getByRole('button', { name: 'Sign in' }).click();
            try { await expect(picker.or(pin)).toBeVisible({ timeout: 120_000 }); break; } catch (e) { if (i === 4) throw e; }
        }
    }
    if (await picker.isVisible()) {
        await picker.getByRole('button', { name: new RegExp(`T${TERMINAL.replace(/\D/g, '')}\\b`) }).first().click();
        await expect(pin).toBeVisible({ timeout: 200_000 });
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
        { scope: 'worker' }
    ],
    page: async ({ shared }, use) => { await use(shared); }
});
export { expect };
