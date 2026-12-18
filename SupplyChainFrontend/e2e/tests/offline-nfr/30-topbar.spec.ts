import { Page } from '@playwright/test';
import { fresh } from '../till';
import { expect, test } from './fixture';
import { backToSell } from './helpers';

test.beforeEach(async ({ page }) => {
    await page.context().setOffline(false);
    if (await page.getByTestId('receipt-new').isVisible().catch(() => false)) await page.getByTestId('receipt-new').click();
    if (await page.getByTestId('pos-settings').isVisible().catch(() => false)) await backToSell(page);
    await fresh(page);
    await expect(page.getByTestId('pos-stale')).toHaveCount(0, { timeout: 240_000 });
});
test.afterEach(async ({ page }) => { await page.setViewportSize({ width: 1280, height: 800 }); });

async function clipped(page: Page): Promise<string[]> {
    return page.evaluate(() => {
        const vw = window.innerWidth;
        const out: string[] = [];
        for (const el of Array.from(document.querySelectorAll('[data-testid=pos-topbar] nav a, [data-testid=pos-topbar] nav button')) as HTMLElement[]) {
            const r = el.getBoundingClientRect();
            if (r.right > vw + 1 || r.left < -1) out.push(`${el.getAttribute('aria-label')} right=${Math.round(r.right)} (viewport ${vw})`);
        }
        return out;
    });
}

for (const [w, h] of [[1024, 768], [768, 1024], [820, 1180], [390, 844]] as const) {
    test(`P-01b top bar: Sell/Shift/History/Settings/Lock all inside the viewport at ${w}x${h}`, async ({ page }) => {
        await page.setViewportSize({ width: w, height: h });
        await page.waitForTimeout(300);
        const bad = await clipped(page);
        console.log(`P-01b ${w}x${h} clipped:`, JSON.stringify(bad));
        expect(bad).toEqual([]);
    });
}
