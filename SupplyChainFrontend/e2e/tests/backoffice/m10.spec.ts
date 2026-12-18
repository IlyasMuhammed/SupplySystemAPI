import { test, expect, bo, day } from './portal';
import { as, okr, adjust, batches, qtyOf, tillStock } from './bo-api';
import { pickFrom } from './ui';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(420_000);
const SF = __dirname + '/bo-state-m10.json';
const st: any = existsSync(SF) ? JSON.parse(readFileSync(SF, 'utf8')) : {};
const save = () => writeFileSync(SF, JSON.stringify(st));
const toast = (p) => p.locator('.p-toast-message');

async function openAdj(page, productText: string) {
    await page.goto('/portal/pages/inventory/stock-adjustments');
    const picker = page.locator('app-product-variant-picker p-dropdown').first();
    await expect(picker).toBeVisible({ timeout: 60_000 });
    await picker.locator('.p-select-label').click();
    await page.getByRole('searchbox').first().fill(productText);
    await page.getByRole('option').filter({ hasText: productText }).first().click({ timeout: 60_000 });
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=warehouseId]'), 'WH-MAIN');
}
async function setQty(page, v: number) { const i = page.locator('p-inputnumber[formcontrolname=qtyAdjusted] input'); await i.fill(String(v)); await i.blur(); }
async function setType(page, type = 'Damage', reason = 'Damage') {
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=adjType]'), type);
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=reason]'), reason);
}
const adjCount = async (pKey: string) => (okr(await as('admin', 'GET', 'stock-adjustments?pageSize=200'), 'adj list').data as any[]).filter(a => a.variantId === d.products[pKey].variantId).length;

test('setup: stock for P4 (BO-ADJ1 x20)', async () => {
    if (st.done) return;
    await adjust('P4', 'wh1', 20, 'BO-ADJ1', day(300));
    st.done = true; save();
});

test('M-10 adjust a batch down by 5 using the searchable product picker', async ({ page }) => {
    expect(await qtyOf('P4', 'BO-ADJ1')).toBe(20);
    await openAdj(page, 'BO Flagyl');                                  // picker is searchable by name
    await expect(page.getByTestId('adj-medicine')).toBeVisible({ timeout: 60_000 });
    await setType(page);
    await setQty(page, -5);
    await page.getByTestId('adj-batch').fill('BO-ADJ1');
    await page.getByRole('button', { name: 'Record Adjustment' }).click();
    await expect.poll(() => qtyOf('P4', 'BO-ADJ1'), { timeout: 90_000 }).toBe(15);
});

test('M-11 an increase needs batch AND expiry', async ({ page }) => {
    const before = await adjCount('P4');
    await openAdj(page, 'BO Flagyl');
    await expect(page.getByTestId('adj-medicine')).toBeVisible({ timeout: 60_000 });
    await setType(page, 'Count', 'Count Variance');
    await setQty(page, 10);
    // 1: no batch, no expiry
    await page.getByRole('button', { name: 'Record Adjustment' }).click();
    await page.waitForTimeout(8000);
    expect(await adjCount('P4')).toBe(before);
    // 2: batch but no expiry
    await page.getByTestId('adj-batch').fill('BO-ADJ2');
    await page.getByRole('button', { name: 'Record Adjustment' }).click();
    await page.waitForTimeout(8000);
    expect(await adjCount('P4')).toBe(before);
    expect(await qtyOf('P4', 'BO-ADJ2')).toBe(0);
    // 3: both -> accepted
    const e = page.getByTestId('adj-expiry').locator('input');
    await e.click(); await e.pressSequentially('30 Dec 2027', { delay: 40 }); await e.press('Enter'); await e.press('Tab');
    await page.getByRole('button', { name: 'Record Adjustment' }).click();
    await expect.poll(() => qtyOf('P4', 'BO-ADJ2'), { timeout: 90_000 }).toBe(10);
    const b = (await batches('P4')).find(x => x.batchNumber === 'BO-ADJ2')!;
    expect(String(b.expiryDate)).toMatch(/^2027-12-(29|30)/);
});

test('M-09 opening stock with batches (two batches loaded) matches the till shelf figures', async () => {
    await adjust('P5', 'wh1', 25, 'BO-OP1', day(200));
    await adjust('P5', 'wh1', 15, 'BO-OP2', day(500));
    const bs = await batches('P5');
    expect(bs.find(b => b.batchNumber === 'BO-OP1')?.quantity).toBe(25);
    expect(bs.find(b => b.batchNumber === 'BO-OP2')?.quantity).toBe(15);
    const items = await tillStock();
    const row = items.find(x => x.variantUuid === d.products.P5.variantUuid);
    console.log('M-09 till row', JSON.stringify(row));
    expect(row).toBeTruthy();
    expect(row.available).toBe(40);
    const tb = Object.fromEntries(row.batches.map(b => [b.batchNumber, b.quantity]));
    expect(tb['BO-OP1']).toBe(25); expect(tb['BO-OP2']).toBe(15);
});
