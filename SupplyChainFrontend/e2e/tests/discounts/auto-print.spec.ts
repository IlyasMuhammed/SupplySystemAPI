import { expect, fresh, tap, test } from '../shelf-cart/sc';

// Counts window.print() calls (the real print dialog / silent kiosk print is a hardware matter).
test.beforeEach(async ({ page }) => {
    await page.addInitScript(() => {
        (window as any).__prints = 0;
        window.print = () => { (window as any).__prints++; };
    });
    await fresh(page);
    // the shared page already exists, so install the counter in the live document too
    await page.evaluate(() => { (window as any).__prints = 0; window.print = () => { (window as any).__prints++; }; });
});
const prints = (page) => page.evaluate(() => (window as any).__prints as number);

/** Settings -> tick/untick "Print automatically" -> back to the till (no reload: the cart and device stay as they are). */
async function setAuto(page, on: boolean) {
    await page.getByRole('link', { name: 'Settings' }).click();
    const box = page.getByTestId('settings-auto-print');
    await box.setChecked(on);
    await expect(box).toBeChecked({ checked: on });
    await page.getByRole('link', { name: 'Sell' }).click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
}

test('PR-01 auto-print off: a completed sale does not print by itself, the button does', async ({ page }) => {
    await setAuto(page, false);
    await tap(page, 'D3');
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
    await page.waitForTimeout(1500);
    expect(await prints(page)).toBe(0);
    await page.getByTestId('receipt-print').click();
    expect(await prints(page)).toBe(1);
    await page.getByTestId('receipt-new').click();
});

test('PR-02 auto-print on: prints once when the sale completes', async ({ page }) => {
    await setAuto(page, true);
    await tap(page, 'D3');
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
    await expect.poll(() => prints(page), { timeout: 10_000 }).toBe(1);
    await page.waitForTimeout(1500);
    expect(await prints(page)).toBe(1);
    await page.getByTestId('receipt-print').click(); // the button prints one more copy on demand
    expect(await prints(page)).toBe(2);
    await page.getByTestId('receipt-new').click();
    await setAuto(page, false);
});
