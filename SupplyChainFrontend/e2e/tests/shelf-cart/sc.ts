import { Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { call as rawCall, login as rawLogin } from '../api';

/** The shared API drops/times out requests under load: retry network-level failures (never a normal HTTP answer). */
export async function call(method: string, path: string, body?: unknown, token?: string) {
    let last: unknown;
    for (let i = 0; i < 5; i++) {
        try { return await rawCall(method, path, body, token); } catch (e) { last = e; await new Promise(r => setTimeout(r, 5000 * (i + 1))); }
    }
    throw last;
}
async function login(email: string, password: string): Promise<string> {
    for (let i = 0; i < 5; i++) {
        try { return await rawLogin(email, password); } catch (e) { if (i === 4) throw e; await new Promise(r => setTimeout(r, 5000 * (i + 1))); }
    }
    throw new Error('unreachable');
}
import { TERMINAL, enterPin, seed } from '../till';

export interface ScProduct { id: number; name: string; sku: string; productUuid: string; variantId: number; variantUuid: string; barcode: string; price: number }
export const SC: Record<string, ScProduct> = JSON.parse(readFileSync(resolve(__dirname, 'sc-seed.json'), 'utf8')).products;
export const s = seed();
export const terminalUuid: string = (s.terminals ?? { T1: s.terminal.uuid })[TERMINAL];
export const warehouseUuid: string = s.warehouse.uuid;

let adminCache: { t: string; at: number } | null = null;
export async function adminToken(): Promise<string> {
    if (!adminCache || Date.now() - adminCache.at > 8 * 60_000) adminCache = { t: await login('admin@e2epharmacy.test', 'E2e@Pharma2026'), at: Date.now() };
    return adminCache.t;
}
const pinCache = new Map<string, { t: string; at: number }>();
export async function tillToken(pin = '4321'): Promise<string> {
    const c = pinCache.get(pin);
    if (c && Date.now() - c.at < 8 * 60_000) return c.t;
    const r = await call('POST', 'pos/auth/pin', { terminalUuid, pin }, await adminToken());
    if (r.status !== 200) throw new Error(`pin sign-in ${r.status} ${JSON.stringify(r.body).slice(0, 200)}`);
    pinCache.set(pin, { t: r.body.result.accessToken, at: Date.now() });
    return r.body.result.accessToken;
}
export async function currentShift(tok: string): Promise<any> {
    const r = await call('GET', `pos/terminals/${terminalUuid}/shifts/current`, undefined, tok);
    return r.body?.result ?? null;
}
/** Batch -> quantity of an SC product, straight from the back office. */
export async function batchQty(key: string): Promise<Record<string, number>> {
    const t = await adminToken();
    const r = await call('GET', `pharmacy/batches?productUuid=${SC[key].productUuid}&warehouseUuid=${warehouseUuid}`, undefined, t);
    const out: Record<string, number> = {};
    for (const b of r.body.result?.batches ?? []) out[b.batchNumber] = b.quantity;
    // a batch that is used up disappears from the list: read it as 0
    return new Proxy(out, { get: (t, k) => (typeof k === 'string' ? (t[k] ?? 0) : undefined) });
}
/** Sends an order straight to the server, the way an offline/stale till would. Exclusive 18% tax on the lines. */
export async function replayOrder(lines: { key: string; qty: number; price?: number }[], opts: { offline?: boolean } = {}) {
    const tok = await tillToken('4321');
    const shift = await currentShift(tok);
    const subtotal = lines.reduce((a, l) => a + (l.price ?? SC[l.key].price) * l.qty, 0);
    const total = Math.round(subtotal * 1.18 * 100) / 100;
    const localId = `sc-replay-${Date.now()}-${Math.random().toString(16).slice(2, 8)}`;
    const body = {
        localId, terminalUuid, shiftUuid: shift.uuid, sessionUuid: null, sessionLocalId: null, offlineNumber: null,
        createdAtLocal: new Date().toISOString(), isOffline: !!opts.offline, customerUuid: null,
        lines: lines.map((l, i) => ({ localLineId: `${localId}-${i}`, variantUuid: SC[l.key].variantUuid, quantity: l.qty, unitPrice: l.price ?? SC[l.key].price, discountType: 'NONE', discountValue: 0, barcode: null, note: null })),
        orderDiscountType: 'NONE', orderDiscountValue: 0, note: null,
        payments: [{ localId: `${localId}-p`, method: 'CASH', amount: total, changeGiven: 0, reference: null }],
        offlineCredit: false, clientTotals: { subtotal, discountAmount: 0, taxTotal: Math.round(subtotal * 0.18 * 100) / 100, grandTotal: total }
    };
    const r = await call('POST', 'pos/orders/sync', body, tok);
    return { status: r.status, body: r.body, localId, tok };
}
export async function orderOf(tok: string, uuid: string) {
    return (await call('GET', `pos/orders/${uuid}`, undefined, tok)).body.result;
}

// ── till helpers ────────────────────────────────────────────────────────────
export const tile = (page: Page, k: string) => page.getByTestId(`pos-tile-${SC[k]?.sku ?? s.products[k].sku}`);
export const line = (page: Page, k: string) => page.getByTestId(`pos-line-${SC[k]?.sku ?? s.products[k].sku}`);
export const qtyBtn = (page: Page, k: string) => line(page, k).getByRole('button', { name: 'Quantity' });
export const nameOf = (k: string) => SC[k]?.name ?? s.products[k].name;
export const toastText = (page: Page) => page.locator('.p-toast-message, .p-toast');

export async function find(page: Page, k: string) {
    await page.getByPlaceholder(/Search name, SKU/).fill(nameOf(k));
    return tile(page, k);
}
/** Search + tap. */
export async function tap(page: Page, k: string) {
    await (await find(page, k)).click();
}
export async function setQty(page: Page, k: string, n: number) {
    await qtyBtn(page, k).click();
    await page.locator('p-dialog input[type=number]').fill(String(n));
    await page.getByRole('button', { name: 'OK' }).click();
}
export const cartIsEmpty = (page: Page) => expect(page.getByTestId('pos-cart')).toContainText('Tap a product');

/** Quick-cash the current cart and return the local id of the sale (from the receipt URL). Leaves the till on a fresh sell screen. */
export async function sellCashExact(page: Page): Promise<string> {
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
    const id = decodeURIComponent(page.url().split('/receipt/')[1].split(/[?#]/)[0]);
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
    return id;
}
export async function serverOrderByLocal(localId: string, tries = 20) {
    const tok = await tillToken('4321');
    for (let i = 0; i < tries; i++) {
        const r = await call('GET', `pos/orders/by-local/${encodeURIComponent(localId)}`, undefined, tok);
        if (r.status === 200 && r.body.result) return { order: r.body.result, tok };
        await new Promise(res => setTimeout(res, 3000));
    }
    throw new Error('order never reached the server: ' + localId);
}
/** Settings -> Sync now (or Full sync) -> back to the till (the cart is kept: it lives in a service, not on the page). */
export async function syncTill(page: Page, full = false) {
    await page.getByRole('link', { name: 'Settings' }).click();
    const btn = page.getByTestId(full ? 'settings-full-sync' : 'settings-sync');
    await btn.click();
    await page.waitForTimeout(1500);
    await expect(btn).toBeEnabled({ timeout: 120_000 });
    await page.getByRole('link', { name: 'Sell' }).click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
}
export async function reSignIn(page: Page, who: 'admin' | 'cashier') {
    await enterPin(page, s.users[who].pin);
}

// ── own till fixture ────────────────────────────────────────────────────────
// till.ts picks the terminal button with /\bT2\b/, but the button's accessible name is "Till 2T2 · E2E Pharmacy Use"
// (no space between "2" and "T2"), so there is no word boundary and the pick times out for every terminal but none matched.
import { test as base, expect as baseExpect } from '@playwright/test';
async function prepareDeviceSc(page: Page): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 200_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill('admin@e2epharmacy.test');
        await page.locator('#pos-pw').fill('E2e@Pharma2026');
        await page.getByRole('button', { name: 'Sign in' }).click();
        await expect(picker.or(pin)).toBeVisible({ timeout: 200_000 });
    }
    if (await picker.isVisible()) {
        await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
        await expect(pin).toBeVisible({ timeout: 60_000 });
    }
}
export const test = base.extend<{}, { shared: Page }>({
    shared: [
        async ({ browser }, use) => {
            const token = await adminToken();
            await call('POST', `pos/terminals/${terminalUuid}/unbind`, {}, token);
            const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
            const page = await ctx.newPage();
            for (let attempt = 1; ; attempt++) {
                try { await prepareDeviceSc(page); break; } catch (e) { if (attempt >= 3) throw e; await call('POST', `pos/terminals/${terminalUuid}/unbind`, {}, await adminToken()).catch(() => undefined); }
            }
            await use(page);
            await ctx.close();
        },
        { scope: 'worker', timeout: 1_500_000 }
    ],
    page: async ({ shared }, use) => { await use(shared); }
});
/** The API is slow when 7 agents share it (a login took 111 s once): generous assertion timeout. */
export const expect = baseExpect.configure({ timeout: 120_000 });
/** Start of every till test (own copy of till.ts fresh(): same steps, waits sized for a saturated API). */
export async function fresh(page: Page, who: 'admin' | 'cashier' = 'admin'): Promise<void> {
    test.setTimeout(900_000);
    const L = { timeout: 300_000 };
    const pin = page.getByTestId('pos-pin');
    const sell = page.getByTestId('pos-sell');
    const open = page.getByTestId('shift-open');
    await expect(pin.or(sell).or(open)).toBeVisible(L);
    for (let attempt = 0; attempt < 4 && (await pin.isVisible()); attempt++) {
        await page.getByRole('button', { name: 'Clear' }).click().catch(() => undefined);
        await enterPin(page, s.users[who].pin);
        // sign-in takes long on a busy API; a 'Wrong PIN' answer (seen after a re-bind) just means: type it again
        await expect(open.or(sell).or(page.getByText(/Wrong PIN/))).toBeVisible(L);
    }
    await expect(open.or(sell)).toBeVisible(L);
    if (!(await sell.isVisible())) {
        await page.getByTestId('shift-float').fill('5000');
        await open.click();
    }
    await expect(sell).toBeVisible(L);
    // a leftover modal (Alternatives, quantity, discount...) would swallow every click below
    await page.keyboard.press('Escape');
    await page.waitForTimeout(300);
    for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) {
        await page.getByTestId('pos-clear').click();
        await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined);
    }
    await page.keyboard.press('Escape');
    await page.getByPlaceholder(/Search name, SKU/).fill('');
}
