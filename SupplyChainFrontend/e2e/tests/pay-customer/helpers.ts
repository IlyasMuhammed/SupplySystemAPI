import { Page, expect } from '@playwright/test';
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { resolve } from 'node:path';
import { call as rawCall, login as rawLogin } from '../api';
/** API is sometimes very slow (header timeouts): retry a few times. */
export async function call(m: string, p: string, b?: unknown, t?: string) { let e: any; for (let i = 0; i < 4; i++) { try { return await rawCall(m, p, b, t); } catch (x) { e = x; } } throw e; }
export async function login(a: string, b: string) { let e: any; for (let i = 0; i < 4; i++) { try { return await rawLogin(a, b); } catch (x) { e = x; } } throw e; }
import { seed, toast } from '../till';

export const STATE_FILE = resolve(__dirname, 'state.json');
export const state = (): any => JSON.parse(readFileSync(STATE_FILE, 'utf8'));
const ok = (r: { status: number; body: any }, what: string) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result ?? r.body; };
const day = (n: number) => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
export const adminToken = () => login('admin@e2epharmacy.test', 'E2e@Pharma2026');
export const randPhone = () => '039997' + String(Math.floor(Math.random() * 1e5)).padStart(5, '0');
export const money = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

export const PRODUCTS = [
    { key: 'PY1', name: 'PY Alpha 100', price: 100, qty: 3000 },
    { key: 'PY2', name: 'PY Beta 500', price: 500, qty: 3000 },
    { key: 'PY3', name: 'PY Gamma 250', price: 250, qty: 3000 },
    { key: 'PY4', name: 'PY Delta 1000', price: 1000, qty: 3000 }
];

/** Creates PY products + stock and customers once (idempotent), writes state.json. */
export async function setupData(): Promise<any> {
    const s = seed();
    const t = await adminToken();
    const api = (m: string, p: string, b?: unknown) => call(m, p, b, t);
    const st: any = existsSync(STATE_FILE) ? state() : { products: {}, customers: {} };
    const cats = ok(await api('GET', 'product-categories'), 'cats');
    const categoryId = (cats.find((c: any) => c.code === 'FG') ?? cats[0]).id;
    for (const p of PRODUCTS) {
        if (st.products[p.key]) continue;
        const barcode = '8969' + String(Math.floor(Math.random() * 1e9)).padStart(9, '0');
        const found = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'find').data.find((x: any) => x.name === p.name);
        let id = found?.id;
        if (!id) {
            id = ok(await api('POST', 'products', {
                name: p.name, categoryId, sellingPrice: p.price, purchasePrice: 10, barcode,
                medicine: { genericName: 'PYgeneric' + p.key, strength: '10 mg', dosageForm: 'Tablet' },
                variants: [{ variantName: p.name, barcode, purchasePrice: 10, sellingPrice: p.price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }]
            }), 'create ' + p.name).id;
        }
        const d = ok(await api('GET', `products/${id}`), 'detail');
        const v = d.variants[0];
        const r = ok(await api('POST', 'stock-adjustments', { variantId: v.id, warehouseId: s.warehouse.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: p.qty, unitCost: 10, batchNumber: 'PY-' + p.key, expiryDate: day(500) }), 'receive');
        if (r.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${r.uuid}/approve`), 'approve');
        st.products[p.key] = { id, name: p.name, sku: v.sku, variantUuid: v.uuid, productUuid: d.uuid, price: p.price, barcode: v.barcode ?? barcode };
    }
    const custs = [
        { key: 'credit', name: 'E2E PY Credit Cust', phone: '03999700001', limit: 1000, credit: true },
        { key: 'nocredit', name: 'E2E PY Plain Cust', phone: '03999700002', limit: 0, credit: false },
        { key: 'email', name: 'E2E PY Mail Cust', phone: '03999700003', limit: 0, credit: false }
    ];
    for (const c of custs) {
        if (st.customers[c.key]) continue;
        const l = ok(await api('GET', `customers?search=${encodeURIComponent(c.name)}&pageSize=10`), 'cust list').data.find((x: any) => x.name === c.name);
        const uuid = l?.uuid ?? ok(await api('POST', 'customers', { name: c.name, customerType: 'INDIVIDUAL', mobile: c.phone, phone: c.phone, creditLimit: c.limit || null, email: c.key === 'email' ? 'py.mail@e2e.test' : undefined }), 'create ' + c.name);
        if (c.credit) ok(await api('PUT', `pos/customers/${uuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }), 'credit settings');
        st.customers[c.key] = { uuid, name: c.name, phone: c.phone, limit: c.limit };
    }
    writeFileSync(STATE_FILE, JSON.stringify(st, null, 2));
    return st;
}

/** Server-side verification of the order behind a receipt number. */
export async function serverOrder(receiptNo: string): Promise<any> {
    const t = await adminToken();
    const terminalUuid = seed().terminals[process.env.E2E_TERMINAL ?? 'T3'];
    for (let i = 0; i < 12; i++) {
        const l = await call('GET', `pos/orders?terminalUuid=${terminalUuid}&search=${encodeURIComponent(receiptNo)}&pageSize=5`, undefined, t);
        const row = (l.body.result?.data ?? l.body.result?.items ?? []).find((x: any) => x.orderNumber === receiptNo);
        if (row) return ok(await call('GET', `pos/orders/${row.uuid}`, undefined, t), 'order');
        await new Promise(r => setTimeout(r, 5000));
    }
    throw new Error('order not on server: ' + receiptNo);
}

export async function stockOf(productKey: string): Promise<number> {
    const t = await adminToken();
    const p = state().products[productKey];
    const r = await call('GET', `pharmacy/batches?productUuid=${p.productUuid}&warehouseUuid=${seed().warehouse.uuid}`, undefined, t);
    const rows: any[] = Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? []);
    return rows.reduce((a, x) => a + Number(x.quantity ?? x.qtyOnHand ?? x.onHand ?? 0), 0);
}

/** On the receipt page: waits for sync, loads the server order and checks totals + posting. */
export async function verifyReceipt(page: Page, expectedTotal?: number): Promise<any> {
    await expect(page.getByTestId('receipt-paper')).toBeVisible();
    await expect(page.getByTestId('receipt-sync')).toHaveText(/Synced/, { timeout: 120_000 });
    const no = (await page.getByTestId('receipt-number').innerText()).trim();
    const tillTotal = parseMoney(await page.getByTestId('receipt-total').innerText());
    if (expectedTotal !== undefined) expect(tillTotal).toBeCloseTo(expectedTotal, 2);
    let o = await serverOrder(no);
    // posting to stock and finance runs after the sync: allow it up to 2 minutes
    for (let i = 0; i < 24 && !(o.stockPosted && o.financePosted) && !o.postingError; i++) { await new Promise(r => setTimeout(r, 5000)); o = await serverOrder(no); }
    expect(Number(o.grandTotal)).toBeCloseTo(tillTotal, 2);
    expect(o.stockPosted, 'stockPosted').toBe(true);
    expect(o.financePosted, 'financePosted').toBe(true);
    expect(o.postingError ?? null).toBeNull();
    return o;
}

export async function addPy(page: Page, key: string, qty = 1): Promise<void> {
    const p = state().products[key];
    await page.getByPlaceholder(/Search name, SKU/).fill(p.name);
    const tile = page.getByTestId(`pos-tile-${p.sku}`);
    await tile.click();
    for (let i = 1; i < qty; i++) await page.getByTestId(`pos-line-${p.sku}`).getByTestId('pos-plus').click();
    await expect(page.getByTestId(`pos-line-${p.sku}`)).toBeVisible();
}

export async function goPay(page: Page): Promise<void> {
    await page.getByTestId('pos-pay').click();
    await expect(page.getByTestId('pos-payment')).toBeVisible();
}

export const parseMoney = (t: string) => parseFloat(t.replace(/[^\d.\-]/g, ''));

export async function openCustomer(page: Page): Promise<void> {
    await page.getByTestId('pos-customer').click();
    await expect(page.getByTestId('pos-customer-search')).toBeVisible();
}
export async function typeCustomer(page: Page, q: string): Promise<void> {
    await page.getByTestId('pos-customer-search').fill(q);
}
export { toast };

/** Like till.ts `fresh`, but first leaves a receipt page if the previous test ended there. */
let lastPin = 0;
/** The cashier access token lapses after ~10 min of use (see N-08 note in results): lock and sign in again when it is old. */
export async function repin(page: Page): Promise<void> {
    if (await page.getByTestId('pos-pin').isVisible().catch(() => false)) return;
    await page.getByRole('button', { name: /Lock/ }).click();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 60_000 });
}

export async function freshTill(page: Page, check = true): Promise<void> {
    const { fresh } = await import('../till');
    const pinPad = page.getByTestId('pos-pin');
    if (lastPin && Date.now() - lastPin > 6 * 60_000 && !(await pinPad.isVisible().catch(() => false)) && (await page.getByTestId('pos-sell').isVisible().catch(() => false))) await repin(page);
    await expect(pinPad.or(page.getByTestId('pos-sell')).or(page.getByTestId('shift-open')).or(page.getByTestId('receipt-new')).or(page.getByTestId('pos-payment'))).toBeVisible({ timeout: 200_000 });
    for (let attempt = 0; attempt < 3 && (await pinPad.isVisible().catch(() => false)); attempt++) {
        await page.getByTestId('pin-clear').click();
        for (const d of '4321') await page.getByTestId('pin-key-' + d).click();
        await expect(page.locator('[data-testid="pin-dots"] span.f')).toHaveCount(4);
        await page.getByTestId('pin-submit').click();
        lastPin = Date.now();
        await page.waitForTimeout(2000);
        await page.getByTestId('pos-sell').or(page.getByTestId('shift-open')).or(page.getByText(/Wrong PIN/)).first().waitFor({ timeout: 200_000 });
    }
    const rn = page.getByTestId('receipt-new');
    if (await rn.isVisible().catch(() => false)) await rn.click();
    else if (await page.getByTestId('pos-payment').isVisible().catch(() => false)) await page.getByRole('link', { name: /Cart/ }).click();
    else if (await page.getByTestId('pos-return-lookup').or(page.getByTestId('pos-return-items')).or(page.getByTestId('pos-return-refund')).isVisible().catch(() => false)) await page.getByRole('link', { name: /Sell/ }).first().click().catch(() => undefined);
    await fresh(page);
    // After a slow/failed first sync the till shows "last refreshed never" and falls back to cash-only: run a full sync.
    const stale = page.getByText(/last refreshed never/);
    if (await stale.isVisible().catch(() => false)) {
        for (let i = 0; i < 3 && (await stale.isVisible().catch(() => false)); i++) {
            await page.locator('a[href="/pos/settings"]').click();
            await page.getByTestId('settings-full-sync').click();
            await expect(stale).toBeHidden({ timeout: 240_000 }).catch(() => undefined);
            await page.getByRole('link', { name: /Sell/ }).first().click();
            await page.getByTestId('pos-sell').waitFor();
        }
        await fresh(page);
    }
    if (check) await ensureOnlineSession(page);
}

/** A PIN sign-in that timed out silently falls back to an OFFLINE session (no cashier token): lock and sign in again until we have a real one. */
export async function ensureOnlineSession(page: Page): Promise<void> {
    for (let i = 0; i < 4; i++) {
        const has = await page.evaluate(() => !!sessionStorage.getItem('sms-pos.cashier.tokens'));
        if (has) return;
        console.log('NOTE: cashier session has no token (offline PIN fallback) - signing in again, try', i + 1);
        await repin(page);
        await freshTill(page, false);
    }
}

