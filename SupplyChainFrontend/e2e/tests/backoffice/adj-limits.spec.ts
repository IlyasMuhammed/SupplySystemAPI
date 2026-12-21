import { test, expect, bo } from './portal';
import { as, okr, batches } from './bo-api';
import { pickFrom } from './ui';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(240_000);
const adjCount = async () => (okr(await as('admin', 'GET', 'stock-adjustments?pageSize=200'), 'adj list').data as any[]).filter(a => a.variantId === d.products.P4.variantId).length;

async function openAdj(page) {
    await page.goto('/portal/pages/inventory/stock-adjustments');
    const picker = page.locator('app-product-variant-picker p-dropdown').first();
    await expect(picker).toBeVisible({ timeout: 60_000 });
    await picker.locator('.p-select-label').click();
    await page.getByRole('searchbox').first().fill('BO Flagyl');
    await page.getByRole('option').filter({ hasText: 'BO Flagyl' }).first().click({ timeout: 60_000 });
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=warehouseId]'), 'WH-MAIN');
}
const label = (page, name: string) => page.locator(`p-dropdown[formcontrolname=${name}] .p-select-label`);

test('ADJ-01 the available stock is shown, and a new type replaces the old reason', async ({ page }) => {
    const held = await batches('P4');
    const total = held.reduce((a, b) => a + b.quantity, 0);
    await openAdj(page);
    await expect(page.getByTestId('adj-available')).toHaveText(String(total), { timeout: 30_000 });
    await expect(page.getByTestId('adj-batches')).toBeVisible();

    await pickFrom(page, page.locator('p-dropdown[formcontrolname=adjType]'), 'Damage');
    await expect(label(page, 'reason')).toContainText('Damage');          // the reason that the type implies

    await pickFrom(page, page.locator('p-dropdown[formcontrolname=adjType]'), 'Write-off');
    await expect(label(page, 'reason')).toContainText('Select reason');   // the old reason is not carried over

    await pickFrom(page, page.locator('p-dropdown[formcontrolname=adjType]'), 'Count');
    await expect(label(page, 'reason')).toContainText('Count Variance');
});

test('ADJ-02 a write-off cannot remove more than the batch holds', async ({ page }) => {
    const batch = (await batches('P4')).find(b => b.quantity > 0)!;
    const before = await adjCount();
    await openAdj(page);
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=adjType]'), 'Write-off');
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=reason]'), 'Expiry');
    await page.getByTestId('adj-batch').fill(batch.batchNumber);
    const qty = page.locator('p-inputnumber[formcontrolname=qtyAdjusted] input');
    await qty.fill(String(batch.quantity + 1)); await qty.blur();       // typed as a positive "how many to remove"
    await expect(page.getByTestId('adj-qty-problem')).toContainText(`Only ${batch.quantity}`);
    await page.getByRole('button', { name: 'Record Adjustment' }).click();
    await page.waitForTimeout(3000);
    expect(await adjCount()).toBe(before);                               // nothing was recorded

    await qty.fill(String(batch.quantity)); await qty.blur();
    await expect(page.getByTestId('adj-qty-problem')).toHaveCount(0);
});
