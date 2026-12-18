import { expect, test } from '@playwright/test';

const API = process.env.E2E_API_URL ?? 'https://localhost:52800/api';

test.describe('Access without signing in', () => {
    test('A-11 /pos/sell signed out does not show the till', async ({ page }) => {
        await page.goto('/pos/sell');
        await page.waitForLoadState('networkidle');
        await expect(page.getByTestId('pos-sell')).toHaveCount(0);
        await expect(page.getByTestId('pos-cart')).toHaveCount(0);
        console.log('landed on', page.url());
    });

    test('N-03 POS API without a token is 401', async ({ request }) => {
        for (const path of ['pos/stores', 'pos/orders', 'pos/customers/lookup?phone=03001234567', 'inventory/stock']) {
            const r = await request.get(`${API}/${path}`);
            expect([401, 404], `${path} -> ${r.status()}`).toContain(r.status());
            expect(r.status(), path).not.toBe(200);
        }
    });

    test('N-03b POS API with a garbage token is 401', async ({ request }) => {
        const r = await request.get(`${API}/pos/stores`, { headers: { Authorization: 'Bearer not-a-token' } });
        expect(r.status()).toBe(401);
    });

    test('A-06 wrong portal password is refused', async ({ request }) => {
        const r = await request.post(`${API}/auth/login`, { data: { email: 'nobody@sms.local', password: 'Wrong@12345' } });
        expect(r.status()).toBeGreaterThanOrEqual(400);
    });
});
