import { Page, Locator, expect } from '@playwright/test';
/** open a PrimeNG (p-select based) dropdown, retrying while its options are still loading; optionally filter; click option. */
export async function pickFrom(page: Page, dd: Locator, text: string, optionText = text, opts: { exact?: boolean } = {}) {
    const label = dd.locator('.p-select-label').first();
    const option = opts.exact
        ? page.getByRole('option', { name: optionText, exact: true }).first()
        : page.getByRole('option').filter({ hasText: optionText }).first();
    for (let i = 0; i < 8; i++) {
        await expect(page.getByRole('listbox')).toHaveCount(0, { timeout: 10_000 }).catch(() => page.keyboard.press('Escape'));
        await label.click();
        const box = page.getByRole('searchbox').first();
        if (await box.count()) await box.fill(text);
        try { await option.waitFor({ timeout: 8000 }); await option.click(); return; } catch { await page.keyboard.press('Escape'); await page.waitForTimeout(3000); }
    }
    throw new Error('dropdown option not found: ' + optionText);
}
