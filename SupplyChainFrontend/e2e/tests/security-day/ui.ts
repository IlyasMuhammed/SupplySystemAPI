// Till UI helpers of the SE area (own file; the shared ones stay untouched).
import { Page } from '@playwright/test';
import { enterPin, expect, search, seed } from '../till';
import { adminTok, call, ok, pinResponse, r2, SeProduct } from './se';

export const TAX = 0.18;
export const money = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
/** Order total of lines [price, qty] at 18% exclusive tax, rounded per cart like the till (subtotal, then tax). */
export const withTax = (net: number): number => r2(net + r2(net * TAX));

/**
 * PIN pad -> sign in as `who`. The API is slow here: the till's 12 s PIN call times out and it silently falls back to an OFFLINE PIN
 * check (no cashier token, and a plain 'Wrong PIN' while its staff cache is still empty). Detect both and retry until it is an
 * online sign-in (see APP finding SE-A1 in the results).
 */
export async function pinIn(page: Page, who: 'admin' | 'cashier'): Promise<void> {
    const pin = page.getByTestId('pos-pin');
    const sell = page.getByTestId('pos-sell');
    const shift = page.getByTestId('pos-shift');
    for (let attempt = 0; attempt < 8; attempt++) {
        await expect(pin.or(sell).or(shift).or(page.getByTestId('pos-topbar')).first()).toBeVisible({ timeout: 180_000 });
        if (!(await pin.isVisible()) && !(await sell.isVisible()) && !(await shift.isVisible())) await page.getByRole('link', { name: 'Sell' }).first().click();
        if (await pin.isVisible()) {
            // Slow API: the till's own PIN call gives up after 12 s. From the 2nd attempt on, fetch the real server answer here (no
            // timeout) and hand it to the till's request, so the till gets a genuine online session.
            let replay = false;
            if (attempt >= 1) {
                const real = await pinResponse(who);
                await page.route('**/api/pos/auth/pin', route => route.fulfill({ status: 200, contentType: 'application/json', headers: { 'access-control-allow-origin': new URL(page.url()).origin, 'access-control-allow-headers': '*' }, body: JSON.stringify(real) }));
                replay = true;
            }
            await enterPin(page, seed().users[who].pin);
            const landed = await sell.or(shift).waitFor({ timeout: 60_000 }).then(() => true, () => false);
            if (replay) await page.unroute('**/api/pos/auth/pin');
            if (!landed) { console.log('pinIn: no sign-in yet (slow API / empty staff cache), retrying'); await page.waitForTimeout(5000); if (await page.getByTestId('pin-clear').isVisible()) await page.getByTestId('pin-clear').click(); continue; }
        }
        if (await page.evaluate(() => !!sessionStorage.getItem('sms-pos.cashier.tokens'))) return;
        console.log('pinIn: offline-style sign-in (no cashier token), locking and retrying');
        await page.getByTestId('pos-lock').click();
    }
    throw new Error('could not get an online PIN sign-in after 8 tries');
}

/** The till shows 'last refreshed never' until its first sync finishes: until then every item looks out of stock. */
export async function waitSynced(page: Page): Promise<void> {
    const banner = page.getByText(/last refreshed never/i);
    for (let i = 0; i < 3 && (await banner.isVisible().catch(() => false)); i++) {
        await syncNow(page);
        await page.waitForTimeout(3000);
    }
}

/** Make sure a shift is open on the current terminal (supervisor only) and land on the sell screen. */
export async function openShiftAndSell(page: Page, float = 5000): Promise<void> {
    const sell = page.getByTestId('pos-sell');
    if (await sell.isVisible()) { await waitSynced(page); return; }
    const open = page.getByTestId('shift-open');
    await expect(open.or(sell)).toBeVisible({ timeout: 90_000 });
    for (let attempt = 0; attempt < 5 && !(await sell.isVisible()); attempt++) {
        if (await open.isVisible()) {
            await page.getByTestId('shift-float').fill(String(float));
            await open.click();
        }
        if (await sell.waitFor({ timeout: 60_000 }).then(() => true, () => false)) break;
        // 'The server could not be reached' = the till holds an offline-style session (no cashier token): lock and PIN in again
        console.log('openShift: attempt ' + attempt + ' failed (offline-style session / slow API), re-signing in');
        await page.getByTestId('pos-lock').click();
        await pinIn(page, 'admin');
        await expect(open.or(sell)).toBeVisible({ timeout: 90_000 });
    }
    await expect(sell).toBeVisible({ timeout: 30_000 });
    await waitSynced(page);
}

export async function goTo(page: Page, name: 'Sell' | 'Shift' | 'History'): Promise<void> {
    await page.keyboard.press('Escape'); // an order-detail / customer dialog left open would cover the top bar
    await page.keyboard.press('Escape');
    await page.getByRole('link', { name }).first().click();
}

export async function emptyCart(page: Page): Promise<void> {
    await page.keyboard.press('Escape');
    for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) {
        await page.getByTestId('pos-clear').click();
        await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined);
    }
}

export const line = (page: Page, p: SeProduct) => page.getByTestId(`pos-line-${p.sku}`);

/** Search by name and tap the tile (the refusal toast, if any, is left to the caller). */
export async function tap(page: Page, p: SeProduct): Promise<void> {
    await search(page, p.name);
    await page.getByTestId(`pos-tile-${p.sku}`).click();
}

export async function addToCart(page: Page, p: SeProduct, qty = 1): Promise<void> {
    await tap(page, p);
    await expect(line(page, p)).toBeVisible();
    if (qty > 1) await setQty(page, p, qty);
}

export async function setQty(page: Page, p: SeProduct, qty: number): Promise<void> {
    await line(page, p).getByRole('button', { name: 'Quantity' }).click();
    await page.locator('p-dialog input[type=number]').fill(String(qty));
    await page.getByRole('button', { name: 'OK' }).click();
    await expect(line(page, p).getByRole('button', { name: 'Quantity' })).toHaveText(String(qty));
}

export interface Sale { number: string; total: string; localId: string; }

/** Waits for the receipt page and reads its number, total and local id. */
export async function readReceipt(page: Page): Promise<Sale> {
    await expect(page.getByTestId('receipt-number')).toBeVisible({ timeout: 120_000 });
    const number = (await page.getByTestId('receipt-number').innerText()).trim();
    const total = (await page.getByTestId('receipt-total').innerText()).trim();
    const localId = decodeURIComponent(new URL(page.url()).pathname.split('/').pop()!);
    return { number, total, localId };
}

export async function cashExact(page: Page): Promise<Sale> {
    await page.getByTestId('pos-quick-cash').click();
    return readReceipt(page);
}

export async function cardExact(page: Page, ref = 'SE-CARD-1'): Promise<Sale> {
    await page.getByTestId('pos-pay').click();
    await page.getByTestId('pay-method-CARD').click();
    await page.getByTestId('pay-ref').fill(ref);
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    return readReceipt(page);
}

/** Cash tendered above the total; asserts the change shown. */
export async function cashTender(page: Page, tender: number, expectChange: number): Promise<Sale> {
    await page.getByTestId('pos-pay').click();
    await page.getByTestId('pay-method-CASH').click();
    await page.getByTestId('pay-amount').fill(String(tender));
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-change')).toContainText(money(expectChange));
    await page.getByTestId('pay-confirm').click();
    return readReceipt(page);
}

export async function newSale(page: Page): Promise<void> {
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
}

/** The synced server order for a sale (polls until the till has pushed it). */
export async function serverOrder(sale: Sale, timeoutMs = 180_000): Promise<any> {
    const t = await adminTok();
    const end = Date.now() + timeoutMs;
    let last: any;
    while (Date.now() < end) {
        last = await call('GET', `pos/orders/by-local/${encodeURIComponent(sale.localId)}`, undefined, t);
        if (last.status === 200 && last.body?.result?.orderNumber) return last.body.result;
        await new Promise(r => setTimeout(r, 4000));
    }
    throw new Error(`order ${sale.number} (${sale.localId}) never reached the server: ${last?.status} ${JSON.stringify(last?.body).slice(0, 200)}`);
}

export async function currentShift(): Promise<any | null> {
    const r = await call('GET', `pos/terminals/${seed().terminals[process.env.E2E_TERMINAL ?? 'T8']}/shifts/current`, undefined, await adminTok());
    return r.status === 200 ? (r.body.result ?? null) : null;
}

export async function shiftSummary(uuid: string): Promise<any> {
    return ok(await call('GET', `pos/shifts/${uuid}/summary`, undefined, await adminTok()), 'shift summary');
}

/** Settings page -> Sync now, then back to the selling screen (cart stays). */
export async function syncNow(page: Page): Promise<void> {
    await page.keyboard.press('Escape');
    await page.getByRole('link', { name: 'Settings' }).click();
    await expect(page.getByTestId('pos-settings')).toBeVisible();
    await page.getByTestId('settings-sync').click();
    await page.waitForTimeout(4000);
    await expect(page.getByTestId('settings-sync')).toBeEnabled({ timeout: 120_000 });
    await goTo(page, 'Sell');
    await expect(page.getByTestId('pos-sell')).toBeVisible();
}

/** History page: open the detail of a synced order by its number. */
export async function openHistoryOrder(page: Page, orderNumber: string): Promise<void> {
    await goTo(page, 'History');
    await expect(page.getByTestId('pos-history')).toBeVisible();
    const search = page.getByPlaceholder('Order no. or customer');
    await search.fill(orderNumber);
    await search.press('Enter');
    const row = page.getByTestId('history-server').locator('tr', { hasText: orderNumber });
    await expect(row).toBeVisible({ timeout: 120_000 });
    const dlg = page.getByRole('dialog').filter({ hasText: orderNumber }).first();
    for (let i = 0; i < 4; i++) {
        await row.click();
        if (await dlg.waitFor({ timeout: 40_000 }).then(() => true, () => false)) return; // slow API: 'The server could not be reached' -> retry
        await page.keyboard.press('Escape');
    }
    await expect(dlg).toBeVisible({ timeout: 30_000 });
}

export async function voidOrderFromHistory(page: Page, orderNumber: string, reason: string): Promise<void> {
    await openHistoryOrder(page, orderNumber);
    await page.getByTestId('detail-void').click();
    await page.getByTestId('void-reason').fill(reason);
    await page.getByTestId('void-confirm').click();
    await expect(page.getByTestId('history-server').locator('tr', { hasText: orderNumber })).toContainText(/Voided/i, { timeout: 120_000 });
}

/** Return `qty` of a product from a synced sale (history detail -> Return items -> first reason -> cash refund). */
export async function returnFromHistory(page: Page, orderNumber: string, p: SeProduct, qty: number, method = 'CASH'): Promise<{ number: string; refund: string }> {
    await openHistoryOrder(page, orderNumber);
    await page.getByTestId('detail-return').click();
    await expect(page.getByTestId('pos-return-items')).toBeVisible({ timeout: 90_000 });
    for (let i = 0; i < qty; i++) await page.getByTestId(`ret-plus-${p.sku}`).click();
    await expect(page.getByTestId(`ret-qty-${p.sku}`)).toHaveText(String(qty));
    await page.locator('[data-testid^="ret-reason-"]').first().click();
    const refund = (await page.getByTestId('ret-refund').innerText()).trim();
    await page.getByTestId('ret-next').click();
    await expect(page.getByTestId('pos-return-refund')).toBeVisible({ timeout: 60_000 });
    const m = page.getByTestId(`refund-method-${method}`);
    if (await m.count()) await m.click();
    await page.getByTestId('refund-confirm').click();
    await expect(page.getByTestId('ret-receipt-number')).toBeVisible({ timeout: 120_000 });
    const number = (await page.getByTestId('ret-receipt-number').innerText()).trim();
    return { number, refund };
}

/** Customer dialog: type, pick the first match whose text contains `name`. */
export async function pickCustomer(page: Page, query: string, name: string): Promise<void> {
    await page.getByTestId('pos-customer').click();
    await page.getByTestId('pos-customer-search').fill(query);
    const hit = page.getByRole('dialog').locator('button', { hasText: name }).first();
    await expect(hit).toBeVisible({ timeout: 60_000 });
    await hit.click();
    await expect(page.getByTestId('pos-customer')).toContainText(name);
}

export async function lockTo(page: Page, who: 'admin' | 'cashier'): Promise<void> {
    await page.getByTestId('pos-lock').click();
    await pinIn(page, who);
}

/** Quantity of a SE product the till would currently allow, read from the refusal text of an over-large quantity. */
export const refusal = (page: Page) => page.locator('.p-toast-message, .p-toast, p-dialog');
