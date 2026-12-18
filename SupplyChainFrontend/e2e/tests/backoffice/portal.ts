import { Page, expect, test as base, Browser } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
export { expect };
export const PW = 'E2e@Pharma2026';
export const bo = () => JSON.parse(readFileSync(resolve(__dirname, 'bo-data.json'), 'utf8'));
export const day = (n: number) => { const x = new Date(); x.setUTCDate(x.getUTCDate() + n); return x.toISOString().slice(0, 10); };
export const ddmmyy = (iso: string) => { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y.slice(2)}`; };

export async function portalLogin(page: Page, email = 'admin@e2epharmacy.test', password = PW) {
    await page.goto('/auth/login');
    await page.locator('#email1').fill(email);
    await page.locator('#password1 input, input#password1').first().fill(password);
    await page.getByRole('button', { name: 'Sign In' }).click();
    await expect(page).toHaveURL(/\/portal\//, { timeout: 120_000 });
}
/** One logged-in portal page per worker (own context, not the till device). */
export const test = base.extend<{}, { portal: Page }>({
    portal: [async ({ browser }, use) => {
        const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, ignoreHTTPSErrors: true });
        const page = await ctx.newPage();
        await portalLogin(page);
        await use(page);
        await ctx.close();
    }, { scope: 'worker' }],
    page: async ({ portal }, use) => { await use(portal); }
});

/** An extra logged-in portal page for another user (own context). */
export async function pageFor(browser: Browser, email: string): Promise<Page> {
    const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, ignoreHTTPSErrors: true });
    const page = await ctx.newPage();
    await portalLogin(page, email);
    return page;
}
