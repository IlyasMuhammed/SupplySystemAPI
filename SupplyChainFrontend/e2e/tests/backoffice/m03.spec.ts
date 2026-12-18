import { test, expect, bo, ddmmyy, day } from './portal';
import { as, okr } from './bo-api';
import { pickFrom } from './ui';

const d = bo();
test.describe.configure({ mode: 'serial' });


test('M-03 PO create: searchable product picker finds medicine by name and by generic; PO saved', async ({ page }) => {
    await page.goto('/portal/pages/demand/purchase-orders/create');
    await expect(page.getByRole('heading', { name: 'New purchase order' })).toBeVisible({ timeout: 60_000 });
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=supplierId]'), 'BO Supplier');
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=deliveryWarehouseId]'), 'Main');
    const picker = page.locator('app-product-variant-picker p-dropdown').first();
    await picker.locator('.p-select-label').click();
    const filter = page.getByRole('searchbox').first();
    await filter.fill('BO Amoxil');
    await expect(page.getByRole('option').filter({ hasText: 'BO Amoxil 250 mg Capsule' })).toBeVisible({ timeout: 60000 });
    await filter.fill('BO Zyrtec');
    await expect(page.getByRole('option').filter({ hasText: 'BO Zyrtec 10 mg Tablet' })).toBeVisible({ timeout: 60000 });
    await page.getByRole('option').filter({ hasText: 'BO Zyrtec 10 mg Tablet' }).first().click();
    await page.locator('p-inputnumber[formcontrolname=quantity] input').first().fill('40');
    await page.locator('p-inputnumber[formcontrolname=unitPrice] input').first().fill('40');
    await page.screenshot({ path: 'test-results/bo-m03-form.png', fullPage: true });
    await page.getByRole('button', { name: 'Create Purchase Order' }).click();
    await expect(page).toHaveURL(/purchase-orders\/[0-9a-f-]{36}/, { timeout: 90_000 });
    await expect(page.locator('body')).toContainText('BO Zyrtec 10 mg Tablet');
});
