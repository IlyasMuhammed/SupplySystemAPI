import { expect, fresh, test } from '../shelf-cart/sc';

test('ST-01 settings shows whether the till data is protected, and Check again works', async ({ page }) => {
    await fresh(page);
    await page.getByRole('link', { name: 'Settings' }).click();
    const status = page.getByTestId('storage-status');
    await expect(status).toBeVisible();
    await expect(status).not.toHaveText('Checking…', { timeout: 30_000 });
    await page.getByTestId('storage-check').click();
    await expect(status).toContainText(/Protected|not protected|cannot report/);
    console.log('STORAGE:', await status.innerText());
});
