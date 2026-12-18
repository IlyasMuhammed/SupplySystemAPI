
import { search } from '../till';
import { call, fresh, expect, test, SC, adminToken, cartIsEmpty, line, nameOf, s, syncTill, tile, toastText } from './sc';

test.beforeEach(async ({ page }) => fresh(page));

test('C-01 search by brand shows price and the salt line', async ({ page }) => {
    await search(page, 'Panadol');
    await expect(tile(page, 'D1')).toBeVisible();
    await expect(tile(page, 'D1')).toContainText('Paracetamol 500 mg · Tablet');
    await expect(tile(page, 'D1')).toContainText('50.00');
    await search(page, 'SC Zedol Eco');
    await expect(tile(page, 'SCD')).toContainText('Scedol 500 mg · Tablet');
    await expect(tile(page, 'SCD')).toContainText('30.00');
});

test('C-02 search by salt lists every make', async ({ page }) => {
    await search(page, 'paracetamol');
    for (const k of ['D1', 'D6a', 'D6b']) await expect(tile(page, k)).toBeVisible();
    await expect(tile(page, 'D3')).toHaveCount(0);
    await search(page, 'scedol');
    for (const k of ['SCA', 'SCB', 'SCC', 'SCD', 'SCE']) await expect(tile(page, k)).toBeVisible();
    await expect(tile(page, 'SCF')).toHaveCount(0);
});

test('C-03 salbutamol and albuterol both find the inhaler', async ({ page }) => {
    for (const q of ['salbutamol', 'albuterol']) {
        await search(page, q);
        await expect(tile(page, 'D7')).toBeVisible();
    }
});

test('C-04 salt plus strength narrows to that strength', async ({ page }) => {
    test.fixme(!process.env.SC_RECHECK, 'APP BUG #1: search never looks at strength/form, so "paracetamol 500" finds nothing (run with SC_RECHECK=1 to re-test after the fix)');
    await search(page, 'scedol 500');
    await expect(tile(page, 'SCA')).toBeVisible();
    await expect(tile(page, 'SCE')).toHaveCount(0); // the 650 mg make
    await search(page, 'paracetamol 500');
    await expect(tile(page, 'D1')).toBeVisible();
    await expect(tile(page, 'D4')).toHaveCount(0); // Calpol syrup is 120 mg/5 ml
});

test('C-05 partial and upper-case text still finds it', async ({ page }) => {
    for (const q of ['parace', 'PANADOL', 'PANAD', 'panadol 500']) {
        await search(page, q);
        await expect(tile(page, 'D1')).toBeVisible();
    }
});

test('C-06 hardware-style barcode adds the item once', async ({ page }) => {
    await page.keyboard.type(s.products.D8.barcode, { delay: 5 });
    await page.keyboard.press('Enter');
    await expect(line(page, 'D8')).toBeVisible();
    await expect(page.getByTestId('pos-item-count')).toHaveText('1');
    // the search box must not be left holding the digits
    await expect(page.getByPlaceholder(/Search name, SKU/)).toHaveValue('');
});

test('C-06b scanning the same barcode twice makes quantity 2 on one line', async ({ page }) => {
    for (let i = 0; i < 2; i++) {
        await page.keyboard.type(SC.SCP.barcode, { delay: 5 });
        await page.keyboard.press('Enter');
        await expect(page.getByTestId('pos-item-count')).toHaveText(String(i + 1));
    }
    await expect(page.locator('[data-testid^="pos-line-PRD-"]')).toHaveCount(1);
});

test('C-07 unknown barcode: clear message, cart unchanged', async ({ page }) => {
    await page.keyboard.type('0000000000', { delay: 5 });
    await page.keyboard.press('Enter');
    await expect(page.getByText(/No product with barcode/i)).toBeVisible();
    await cartIsEmpty(page);
});

test('C-08 barcode typed in the search box + Enter: valid adds, invalid rejected', async ({ page }) => {
    const box = page.getByPlaceholder(/Search name, SKU/);
    await box.fill('0000000009');
    await box.press('Enter');
    await expect(page.getByText(/No product with barcode or SKU "0000000009"/)).toBeVisible();
    await cartIsEmpty(page);
    await box.fill(SC.SCP.barcode);
    await box.press('Enter');
    await expect(line(page, 'SCP')).toBeVisible();
});

test('C-08b camera scan dialog (only on browsers with BarcodeDetector)', async ({ page }) => {
    const cam = page.getByTestId('pos-camera');
    test.skip(!(await cam.isVisible()), 'No BarcodeDetector in this Chrome build: the camera button is (correctly) hidden');
    await cam.click();
    await expect(page.getByText(/Scan a barcode/)).toBeVisible();
    await expect(page.getByText(/camera could not be opened/i)).toBeVisible(); // headless: no camera
});

test('C-09 clear search brings the full list back', async ({ page }) => {
    await search(page, 'zzzzqq');
    await expect(page.getByText(/Nothing matches/)).toBeVisible();
    await page.getByTestId('pos-search-clear').click();
    await expect(page.getByPlaceholder(/Search name, SKU/)).toHaveValue('');
    await page.getByRole('tab', { name: 'All' }).click();
    await expect(tile(page, 'D3')).toBeVisible();
    await expect(tile(page, 'SCA')).toBeVisible();
});

test('C-11 a product switched off for POS is not offered after sync', async ({ page }) => {
    await search(page, nameOf('SCV'));
    await expect(tile(page, 'SCV')).toBeVisible();
    const t = await adminToken();
    const v = SC.SCV;
    const patch = (on: boolean) => call('PATCH', `variants/${v.variantUuid}`, { variantName: v.name, barcode: v.barcode, purchasePrice: v.price / 2, sellingPrice: v.price, isDefault: true, isAvailableForRetail: on, isAvailableForPos: on, isAvailableForMirMiv: true }, t);
    try {
        const r = await patch(false);
        expect(r.status, JSON.stringify(r.body)).toBeLessThan(300);
        await syncTill(page);
        await search(page, nameOf('SCV'));
        await expect(tile(page, 'SCV')).toHaveCount(0, { timeout: 30_000 });
    } finally {
        await patch(true);
        await syncTill(page);
    }
    await search(page, nameOf('SCV'));
    await expect(tile(page, 'SCV')).toBeVisible({ timeout: 30_000 });
});

test('C-12 category chips filter the grid', async ({ page }) => {
    const chips = page.getByRole('tab');
    const n = await chips.count();
    expect(n).toBeGreaterThanOrEqual(3); // Favourites, All, at least one category
    await page.getByRole('tab', { name: 'All' }).click();
    const all = await page.locator('[data-testid^="pos-tile-"]').count();
    expect(all).toBeGreaterThan(5);
    // the catalogue has one category ("Finished Goods"): picking it must show the same products, not an empty page
    await chips.nth(2).click();
    expect(await page.locator('[data-testid^="pos-tile-"]').count()).toBeGreaterThan(0);
});

test('C-10 large catalogue (5,000+): SKIPPED here, see report', async () => {
    test.skip(true, 'Needs a 5,000 item catalogue; not seeded in the shared E2E org');
});
