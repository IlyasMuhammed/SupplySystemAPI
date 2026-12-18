import { Page, expect } from '@playwright/test';
import { search } from '../till';

export const BASE = 'sms-pos';

/** Raw IndexedDB access to the till's Dexie database (read/modify rows in tests). */
export async function dbAll(page: Page, table: string): Promise<any[]> {
    return page.evaluate(([name, tbl]) => new Promise<any[]>((res, rej) => {
        const open = indexedDB.open(name);
        open.onerror = () => rej(open.error);
        open.onsuccess = () => {
            const db = open.result;
            const r = db.transaction(tbl, 'readonly').objectStore(tbl).getAll();
            r.onsuccess = () => { db.close(); res(r.result); };
            r.onerror = () => { db.close(); rej(r.error); };
        };
    }), [BASE, table]);
}

/** Applies `patch` (a JS function source taking the row and returning the new row) to a row. */
export async function dbModify(page: Page, table: string, key: string, patch: string): Promise<void> {
    await page.evaluate(([name, tbl, k, src]) => new Promise<void>((res, rej) => {
        const fn = new Function('row', src) as (r: any) => any;
        const open = indexedDB.open(name);
        open.onerror = () => rej(open.error);
        open.onsuccess = () => {
            const db = open.result;
            const tx = db.transaction(tbl, 'readwrite');
            const store = tx.objectStore(tbl);
            const g = store.get(k);
            g.onsuccess = () => { store.put(fn(g.result) ?? g.result); };
            tx.oncomplete = () => { db.close(); res(); };
            tx.onerror = () => { db.close(); rej(tx.error); };
        };
    }), [BASE, table, key, patch]);
}

export const dbConfig = async (page: Page, key: string) => (await dbAll(page, 'config')).find(r => r.key === key)?.value;
export const localOrders = (page: Page) => dbAll(page, 'orders');

export async function goOffline(page: Page): Promise<void> {
    await page.context().setOffline(true);
    await expect(page.getByTestId('pos-online')).toContainText('Offline', { timeout: 30_000 });
}
export async function goOnline(page: Page): Promise<void> {
    await page.context().setOffline(false);
    await expect(page.getByTestId('pos-online')).toContainText('Online', { timeout: 60_000 });
}
export async function drained(page: Page, timeout = 120_000): Promise<void> {
    await expect(page.getByTestId('pos-queue')).toHaveCount(0, { timeout });
}

export async function addTile(page: Page, p: { name: string; sku: string }, times = 1): Promise<void> {
    await search(page, p.name);
    for (let i = 0; i < times; i++) await page.getByTestId(`pos-tile-${p.sku}`).click();
}

/** Cash-exact sale of one product from the till; resolves with the receipt number shown. */
export async function sellCash(page: Page, p: { name: string; sku: string }, qty = 1): Promise<string> {
    await addTile(page, p, qty);
    await expect(page.getByTestId(`pos-line-${p.sku}`).getByRole('button', { name: 'Quantity' })).toHaveText(String(qty));
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    return (await page.getByTestId('receipt-number').innerText()).trim();
}

export async function newSale(page: Page): Promise<void> {
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
    await page.getByPlaceholder(/Search name, SKU/).fill('');
}

export async function openSettings(page: Page): Promise<void> {
    await page.locator('a[aria-label="Settings"]').click();
    await expect(page.getByTestId('pos-settings')).toBeVisible();
}
export async function backToSell(page: Page): Promise<void> {
    await page.locator('a.pos-btn[href="/pos/sell"]').first().click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
}
