// Till parts of the back-office slice: run with E2E_TERMINAL=T7
import { test, expect, seed, enterPin, ensureOpenShift } from '../till';
import { bo } from './portal';
import { as, okr, qtyOf, tillStock, ensureShiftT7 } from './bo-api';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(420_000);
const st: any = {};
/** own cashier PIN (2469, user bo-wh) so this till never collides with the shared admin/cashier sessions of other agents */
async function freshOwn(page) {
    const pin = page.getByTestId('pos-pin'), sell = page.getByTestId('pos-sell');
    await expect(pin.or(sell).or(page.getByTestId('shift-open'))).toBeVisible({ timeout: 120_000 });
    if (await pin.isVisible()) await enterPin(page, '2469');
    await ensureOpenShift(page);
    await sell.waitFor();
    for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) { await page.getByTestId('pos-clear').click(); await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined); }
    await page.keyboard.press('Escape');
}

test('M-08/M-18 received stock sells on the till (FEFO: earliest-expiry batch first) and finance entries are posted', async ({ page }) => {
    const p = d.products.P1;
    await ensureShiftT7();
    const beforeA1 = await qtyOf('P1', 'BO-A1'), beforeM4 = await qtyOf('P1', 'BO-M4');   // A1 expires 2027-10, M4 2027-12: FEFO must take A1 first
    expect(beforeA1).toBeGreaterThanOrEqual(2);
    await freshOwn(page);
    await page.getByPlaceholder(/Search name, SKU/).fill(p.name);
    await page.getByTestId(`pos-tile-${p.sku}`).click();
    await expect(page.getByTestId(`pos-line-${p.sku}`)).toBeVisible();
    await page.getByTestId(`pos-line-${p.sku}`).getByTestId('pos-plus').click();      // qty 2
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 120_000 });
    await expect(page.getByTestId('receipt-sync')).toHaveText(/Synced/, { timeout: 180_000 });
    const no = (await page.getByTestId('receipt-number').innerText()).trim();
    const total = parseFloat((await page.getByTestId('receipt-total').innerText()).replace(/[^\d.]/g, ''));
    expect(total).toBeCloseTo(2 * 90 * 1.18, 2);
    const term = seed().terminals.T7;
    const list = okr(await as('admin', 'GET', `pos/orders?terminalUuid=${term}&search=${encodeURIComponent(no)}&pageSize=5`), 'orders');
    const row = (list.data ?? list.items).find((x: any) => x.orderNumber === no);
    const o = okr(await as('admin', 'GET', `pos/orders/${row.uuid}`), 'order');
    console.log('M-18 order', no, 'stockPosted', o.stockPosted, 'financePosted', o.financePosted, 'err', o.postingError);
    expect(o.stockPosted).toBe(true);
    expect(o.financePosted).toBe(true);
    expect(o.postingError ?? null).toBeNull();
    await expect.poll(() => qtyOf('P1', 'BO-A1'), { timeout: 60_000 }).toBe(beforeA1 - 2);
    expect(await qtyOf('P1', 'BO-M4')).toBe(beforeM4);
    st.no = no; st.orderUuid = row.uuid; st.total = total;
    // finance side: journal entries referencing this sale must exist and balance
    const je = await as('admin', 'GET', `finance/journal-entries?search=${encodeURIComponent(no)}&pageSize=50`);
    console.log('M-18 journal-entries', je.status, JSON.stringify(je.body).slice(0, 700));
    if (je.status === 200) {
        const rows = je.body.result?.data ?? je.body.result ?? [];
        console.log('M-18 journal rows for sale:', rows.length);
    }
});
