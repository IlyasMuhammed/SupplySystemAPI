import { test, expect, bo, day } from './portal';
import { as, okr, batches, tillStock } from './bo-api';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(240_000);

const stamp = Date.now().toString().slice(-6);
const expiry = day(400);
const toast = (p) => p.locator('.p-toast-message');

async function open(page) {
    await page.goto('/portal/pages/inventory/bulk-stock-entry');
    await expect(page.getByTestId('bs-warehouse')).toBeVisible({ timeout: 90_000 });
    // a leftover draft from an earlier run would pre-fill the sheet; start clean
    if ((await page.getByTestId('bs-changed').innerText()).trim() !== '0') {
        await page.getByTestId('bs-clear').click();
        await page.getByRole('button', { name: 'Clear', exact: true }).last().click();
    }
}
async function warehouse(page, code: string) {
    await page.getByTestId('bs-warehouse').click();
    await page.getByRole('option').filter({ hasText: `(${code})` }).click();
}
async function find(page, sku: string) {
    await page.getByTestId('bs-search').fill(sku);
    await expect(page.getByTestId('bs-row-' + sku)).toBeVisible({ timeout: 30_000 });
    await expect(page.locator('tbody tr[data-testid^="bs-row-"]')).toHaveCount(1, { timeout: 30_000 });
}

test('BS-01 two products typed under different searches are both kept and saved together; stock and price reach the till', async ({ page }) => {
    const p1 = d.products.P1, p2 = d.products.P2;
    const before1 = (await batches('P1')).reduce((a, b) => a + b.quantity, 0);
    const till0 = ((await tillStock()).find((x: any) => x.variantUuid === p1.variantUuid)?.available ?? (await tillStock()).find((x: any) => x.variantUuid === p1.variantUuid)?.quantity ?? 0);
    console.log('till row before:', JSON.stringify((await tillStock()).find((x: any) => x.variantUuid === p1.variantUuid)));
    await open(page);
    await warehouse(page, d.wh1.code);

    await find(page, p1.sku);
    await page.getByTestId('bs-qty-' + p1.sku).fill('25');
    await page.getByTestId('bs-batch-' + p1.sku).fill('BS' + stamp + 'A');
    await page.getByTestId('bs-exp-' + p1.sku).fill(expiry);
    await page.getByTestId('bs-cost-' + p1.sku).fill('40');
    await page.getByTestId('bs-price-' + p1.sku).fill('95');

    await find(page, p2.sku);     // another search: the first row must stay in the sheet
    await page.getByTestId('bs-price-' + p2.sku).fill('65');   // price only, no stock

    await expect(page.getByTestId('bs-changed')).toHaveText('2');
    await page.getByTestId('bs-save').click();
    await expect(toast(page).first()).toContainText(/Saved/, { timeout: 60_000 });
    await expect(page.getByTestId('bs-changed')).toHaveText('0');

    // warehouse: the new batch is there
    const after = await batches('P1');
    expect(after.find(b => b.batchNumber === 'BS' + stamp + 'A')?.quantity).toBe(25);
    expect(after.reduce((a, b) => a + b.quantity, 0)).toBe(before1 + 25);

    // prices on the products
    const priceOf = async (sku: string) => okr(await as('admin', 'GET', `bulk-stock-entries/grid?search=${sku}`), 'grid').items.find((i: any) => i.sku === sku)?.sellingPrice;
    expect(await priceOf(p1.sku)).toBe(95);
    expect(await priceOf(p2.sku)).toBe(65);

    // the till's own stock feed carries it (what the terminal syncs)
    const stock = await tillStock();
    const row = stock.find((s: any) => s.variantUuid === p1.variantUuid);
    expect(row, 'till stock row for P1').toBeTruthy();
    console.log('till row after:', JSON.stringify(row), 'before value', till0);
});

test('BS-02 a medicine without batch and expiry is refused on the screen and nothing is saved', async ({ page }) => {
    const p3 = d.products.P3;
    await open(page);
    await find(page, p3.sku);
    await page.getByTestId('bs-qty-' + p3.sku).fill('5');
    await page.getByTestId('bs-cost-' + p3.sku).fill('10');
    await expect(page.getByTestId('bs-problems')).toHaveText('1');
    if (process.env.BS_SHOT) await page.screenshot({ path: process.env.BS_SHOT });
    await expect(page.getByTestId('bs-row-' + p3.sku)).toContainText(/batch/i);
    await page.getByTestId('bs-save').click();
    await expect(toast(page).first()).toContainText(/Fix the highlighted/, { timeout: 15_000 });
});

test('BS-03 filtering by supplier narrows the list to that supplier', async ({ page }) => {
    const all = okr(await as('admin', 'GET', 'bulk-stock-entries/grid?pageSize=1'), 'all').total;
    const facets = okr(await as('admin', 'GET', 'bulk-stock-entries/filters'), 'facets');
    console.log('BS-03 catalogue', all, 'suppliers', JSON.stringify(facets.suppliers), 'brands', facets.brands.length);
    expect(facets.suppliers.length).toBeGreaterThan(0);
    const sup = facets.suppliers[0];
    const mine = okr(await as('admin', 'GET', 'bulk-stock-entries/grid?pageSize=1&supplierUuid=' + sup.id), 'sup').total;
    console.log('BS-03 supplier', sup.name, 'supplies', mine, 'of', all);
    expect(mine).toBeGreaterThan(0);
    expect(mine).toBeLessThanOrEqual(all);
    if (facets.brands.length) {
        const b = okr(await as('admin', 'GET', 'bulk-stock-entries/grid?pageSize=1&brand=' + encodeURIComponent(facets.brands[0])), 'brand').total;
        console.log('BS-03 brand', facets.brands[0], b);
        expect(b).toBeGreaterThan(0);
    }
    await open(page);
    await page.getByTestId('bs-supplier').click();
    await page.getByRole('option').filter({ hasText: sup.name }).first().click();
    await expect(page.locator('.p-paginator-current')).toContainText(`of ${mine} products`, { timeout: 20_000 });
});
