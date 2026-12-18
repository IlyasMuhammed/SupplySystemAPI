import { Page, test as base, expect } from '@playwright/test';
import { call, login } from './api';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';

export interface Seed { [k: string]: any }
export const seed = (): Seed => JSON.parse(readFileSync(resolve(__dirname, '..', 'seed.json'), 'utf8'));

export const TERMINAL = process.env.E2E_TERMINAL ?? 'T1';
export const ADMIN = { email: 'admin@e2epharmacy.test', password: 'E2e@Pharma2026' };

/** Signs the device in, binds terminal T1 and lands on the PIN pad (or beyond when already bound). */
export async function prepareDevice(page: Page, who = ADMIN): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 90_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill(who.email);
        await page.locator('#pos-pw').fill(who.password);
        await page.getByRole('button', { name: 'Sign in' }).click();
        await expect(picker.or(pin)).toBeVisible({ timeout: 90_000 });
    }
    if (await picker.isVisible()) {
        await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
        await expect(pin).toBeVisible({ timeout: 60_000 });
    }
}

export async function enterPin(page: Page, pin: string): Promise<void> {
    for (const d of pin) await page.getByTestId(`pin-key-${d}`).click();
    await page.getByTestId('pin-submit').click();
}

/** Device ready → PIN → shift screen or till. */
export async function signInWithPin(page: Page, pin: string): Promise<void> {
    await prepareDevice(page);
    await enterPin(page, pin);
    await expect(page.getByTestId('pos-shift').or(page.getByTestId('pos-sell'))).toBeVisible({ timeout: 90_000 });
}

export async function ensureOpenShift(page: Page, float = 5000): Promise<void> {
    // A page reload locks the till, so only navigate inside the app.
    const sell = page.getByTestId('pos-sell');
    if (await sell.isVisible()) return;
    const open = page.getByTestId('shift-open');
    await expect(open.or(sell)).toBeVisible({ timeout: 90_000 });
    if (await open.isVisible()) {
        await page.getByTestId('shift-float').fill(String(float));
        await open.click();
    }
    await expect(sell).toBeVisible({ timeout: 90_000 });
}

export async function search(page: Page, text: string): Promise<void> {
    const box = page.getByPlaceholder(/Search name, SKU/);
    await box.fill(text);
}

export async function tile(page: Page, sku: string) {
    return page.getByTestId(`pos-tile-${sku}`);
}

export const toast = (page: Page) => page.locator('.p-toast-message, .p-toast');

/** One till device per worker (a new browser context would look like a new device and T1 is bound to one). */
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
        { scope: 'worker' }
    ],
    page: async ({ shared }, use) => {
        await use(shared);
    }
});
export { expect };

/** Start of every till test: PIN if locked, shift open, empty cart, search cleared. */
export async function fresh(page: Page, who: 'admin' | 'cashier' = 'admin'): Promise<void> {
    const s = seed();
    const pin = page.getByTestId('pos-pin');
    const sell = page.getByTestId('pos-sell');
    await expect(pin.or(sell).or(page.getByTestId('shift-open'))).toBeVisible({ timeout: 90_000 });
    if (await pin.isVisible()) await enterPin(page, s.users[who].pin);
    await ensureOpenShift(page);
    await page.getByTestId('pos-sell').waitFor();
    for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) {
        await page.getByTestId('pos-clear').click();
        await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined);
    }
    await page.keyboard.press('Escape');
    const box = page.getByPlaceholder(/Search name, SKU/);
    await box.fill('');
}

/** Search and tap the tile of a product (by its seed key, e.g. 'D3'). */
export async function addProduct(page: Page, key: string): Promise<void> {
    const p = seed().products[key];
    await search(page, p.name);
    await page.getByTestId(`pos-tile-${p.sku}`).click();
}

export const money = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
