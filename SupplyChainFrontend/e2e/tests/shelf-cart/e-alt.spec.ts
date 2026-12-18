
import { fresh, cartIsEmpty, expect, line, nameOf, qtyBtn, s, tap, tile, test } from './sc';
import { SC } from './sc';

test.beforeEach(async ({ page }) => fresh(page));

const dlg = (page) => page.getByTestId('pos-alternatives-dialog');
const alt = (page, k: string) => page.getByTestId(`pos-alternative-${SC[k]?.sku ?? s.products[k].sku}`);

test('E-01 / D-10a out-of-stock brand: dialog opens with the reason, in stock first, cheapest first', async ({ page }) => {
    await tap(page, 'SCB'); // out of stock make of Scedol 500 mg Tablet
    await expect(dlg(page)).toBeVisible();
    await expect(dlg(page)).toContainText(/out of stock/i);
    await expect(dlg(page)).toContainText('Scedol 500 mg · Tablet');
    const names = await dlg(page).locator('button strong').allInnerTexts();
    expect(names.length).toBe(3);
    expect(names[0]).toContain('Zedol Eco'); // 30
    expect(names[1]).toContain('Zedol Plus'); // 45
    expect(names[2]).toContain('SC Zedol 500 mg'); // 50
    await expect(dlg(page).locator('button').filter({ hasText: '30.00' }).first()).toBeVisible();
    await cartIsEmpty(page);
});

test('E-05 a different strength (650 mg) is never offered for the 500 mg medicine', async ({ page }) => {
    await tap(page, 'SCB');
    await expect(dlg(page)).toBeVisible();
    await expect(alt(page, 'SCE')).toHaveCount(0);
    if (await dlg(page).getByTestId('pos-alternatives-all').count()) await dlg(page).getByTestId('pos-alternatives-all').click();
    await expect(alt(page, 'SCE')).toHaveCount(0);
});

test('E-02 default list is in stock only; "show all" reveals the out-of-stock makes, disabled', async ({ page }) => {
    await tap(page, 'SCA'); // in stock: open its alternatives from the cart line
    await line(page, 'SCA').getByTestId('pos-alternatives').click();
    await expect(dlg(page)).toBeVisible();
    await expect(alt(page, 'SCD')).toBeVisible();
    await expect(alt(page, 'SCC')).toBeVisible();
    await expect(alt(page, 'SCB')).toHaveCount(0); // out of stock, hidden
    await dlg(page).getByTestId('pos-alternatives-all').click();
    await expect(alt(page, 'SCB')).toBeVisible();
    await expect(alt(page, 'SCB')).toBeDisabled();
    await expect(alt(page, 'SCB')).toContainText(/0 in stock/);
});

test('E-03 / D-10k pick an in-stock alternative: added at its own price, cart holds only that', async ({ page }) => {
    await tap(page, 'SCB');
    await alt(page, 'SCD').click();
    await expect(dlg(page)).toBeHidden();
    await expect(line(page, 'SCD')).toBeVisible();
    await expect(line(page, 'SCD')).toContainText('30.00');
    await expect(line(page, 'SCB')).toHaveCount(0);
    await expect(page.getByTestId('pos-grand-total')).toContainText('35.40'); // 30 + 18%
});

test('E-03b swapping a cart line keeps its quantity and replaces the line', async ({ page }) => {
    await tap(page, 'SCA');
    await line(page, 'SCA').getByTestId('pos-plus').click();
    await line(page, 'SCA').getByTestId('pos-plus').click();
    await expect(qtyBtn(page, 'SCA')).toHaveText('3');
    await line(page, 'SCA').getByTestId('pos-alternatives').click();
    await alt(page, 'SCD').click();
    await expect(line(page, 'SCA')).toHaveCount(0);
    await expect(qtyBtn(page, 'SCD')).toHaveText('3');
});

test('E-04 medicine with a unique salt: no alternatives message, no crash', async ({ page }) => {
    await tap(page, 'SCZ'); // never received, unique salt "Scnever"
    await expect(page.getByText(/out of stock\./i).first()).toBeVisible();
    await expect(dlg(page)).toBeVisible();
    await expect(dlg(page)).toContainText(/No other medicine with the same salt, strength and form/i);
    await cartIsEmpty(page);
    await page.keyboard.press('Escape');
    // an in-stock unique medicine has no swap control on its line
    await tap(page, 'SCF');
    await expect(line(page, 'SCF')).toBeVisible();
    await expect(line(page, 'SCF').getByTestId('pos-alternatives')).toHaveCount(0);
});

test('E-06 non-medicine item shows no Alternatives control', async ({ page }) => {
    await tap(page, 'D8');
    await expect(line(page, 'D8')).toBeVisible();
    await expect(line(page, 'D8').getByTestId('pos-alternatives')).toHaveCount(0);
    await tap(page, 'SCP');
    await expect(line(page, 'SCP').getByTestId('pos-alternatives')).toHaveCount(0);
});

test('E-01b seeded paracetamol group (read-only): Abidol (out) offers Calpol 500 before Panadol', async ({ page }) => {
    await tap(page, 'D6b');
    await expect(dlg(page)).toBeVisible();
    const names = await dlg(page).locator('button strong').allInnerTexts();
    expect(names[0]).toContain('Calpol 500');
    expect(names.some(n => n.includes('Panadol'))).toBe(true);
    await expect(alt(page, 'D4')).toHaveCount(0); // syrup, different form
});
