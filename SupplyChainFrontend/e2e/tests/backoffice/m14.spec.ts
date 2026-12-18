import { test, expect, bo, day } from './portal';
import { as, okr, adjust, batches, qtyOf } from './bo-api';
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(420_000);
const SF = __dirname + '/bo-state-m14.json';
const st: any = existsSync(SF) ? JSON.parse(readFileSync(SF, 'utf8')) : {};
const SQL = 'np:\\\\.\\pipe\\LOCALDB#C60E3FDF\\tsql\\query';

test('setup: P6 near-expiry batch (8 @ +20d) and an expired batch (5, back-dated; own rows only)', async () => {
    if (st.done) return;
    await adjust('P6', 'wh1', 8, 'BO-NEAR', day(20));
    await adjust('P6', 'wh1', 5, 'BO-OLD', day(2));
    const q = `SET NOCOUNT ON; UPDATE inventory.InventoryItems SET ExpiryDate='${day(-15)}' WHERE VariantId=${d.products.P6.variantId} AND BatchNumber='BO-OLD' AND OrganizationId='29f7ed7f-79a0-4de7-8f37-9ca5078337fd'; SELECT @@ROWCOUNT`;
    const out = execFileSync('sqlcmd', ['-S', SQL, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', q]).toString().trim();
    expect(out).toBe('1');
    st.done = true; writeFileSync(SF, JSON.stringify(st));
});

test('M-14 expiry report (API): expired / near expiry classified, values right, seeded D1 too', async () => {
    const r = okr(await as('admin', 'GET', 'pharmacy/expiry-stock?days=90'), 'expiry');
    const rows = r.rows as any[];
    const mine = rows.filter(x => x.productName.startsWith('BO Aspirin'));
    const old = mine.find(x => x.batchNumber === 'BO-OLD'), near = mine.find(x => x.batchNumber === 'BO-NEAR');
    console.log('M-14 rows', JSON.stringify(mine));
    expect(old.daysLeft).toBeLessThan(0); expect(old.quantity).toBe(5); expect(old.value).toBeCloseTo(50, 2);
    expect(near.daysLeft).toBeGreaterThan(15); expect(near.daysLeft).toBeLessThanOrEqual(21); expect(near.quantity).toBe(8); expect(near.value).toBeCloseTo(80, 2);
    // seeded D1: B-OLD expired, B-NEAR within 30d, B-FAR (400d) not listed
    const d1 = rows.filter(x => x.productName.startsWith('Panadol 500'));
    expect(d1.find(x => x.batchNumber === 'B-OLD')?.daysLeft).toBeLessThan(0);
    expect(d1.find(x => x.batchNumber === 'B-NEAR')?.daysLeft).toBeGreaterThan(0);
    expect(d1.find(x => x.batchNumber === 'B-FAR')).toBeUndefined();
    const expOnly = okr(await as('admin', 'GET', 'pharmacy/expiry-stock?days=0'), 'expiry0').rows as any[];
    expect(expOnly.find(x => x.batchNumber === 'BO-OLD')).toBeTruthy();
    expect(expOnly.find(x => x.batchNumber === 'BO-NEAR')).toBeUndefined();
    const d30 = okr(await as('admin', 'GET', 'pharmacy/expiry-stock?days=30'), 'expiry30').rows as any[];
    expect(d30.find(x => x.batchNumber === 'BO-NEAR')).toBeTruthy();
    // report totals = sum of expired rows (our own and others' included)
    const sumExp = rows.filter(x => x.daysLeft < 0).reduce((s, x) => s + x.value, 0);
    expect(r.expiredValue).toBeCloseTo(sumExp, 2);
});

test('M-14 expiry report page: filters work and tags show', async ({ page }) => {
    await page.goto('/portal/pages/inventory/expiry-stock');
    const row = (b: string) => page.locator('tbody tr').filter({ hasText: b });
    await expect(row('BO-NEAR')).toBeVisible({ timeout: 90_000 });
    await expect(row('BO-OLD')).toContainText('Expired');
    await expect(row('BO-NEAR')).toContainText(/\b(19|20|21) days/);
    await expect(row('BO-NEAR')).toContainText('8');
    await expect(row('BO-OLD')).toContainText('50.00');
    // filter: expired only
    await page.getByTestId('expiry-range').locator('.p-select-label').click();
    await page.getByRole('option', { name: 'Expired only' }).click();
    await expect(row('BO-OLD')).toBeVisible({ timeout: 60_000 });
    await expect(row('BO-NEAR')).toHaveCount(0);
    await page.getByTestId('expiry-range').locator('.p-select-label').click();
    await page.getByRole('option', { name: 'Next 30 days' }).click();
    await expect(row('BO-NEAR')).toBeVisible({ timeout: 60_000 });
});
