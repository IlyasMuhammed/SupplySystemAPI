// Loose-unit sales (a strip / tablet out of a pack). Run on terminal T7:  E2E_TERMINAL=T7 npx playwright test tests/loose-units
// Needs the API restarted with the Pharmacy_LooseUnits migration. Product D1 (Panadol, pack price 50.00) is set to 10 strips a pack.
import { call, login } from '../api';
import { ADMIN, expect, fresh, search, seed, test } from '../till';

const s = seed();
const D1 = s.products.D1;
const D2 = s.products.D2;
let token = '';

async function setLoose(productUuid: string, units: number | null, label = 'strip', price: number | null = null) {
    const r = await call('PUT', `pos/products/${productUuid}/settings`, {
        isWeighable: false, isFavorite: false, sortOrder: 0, isPosActive: true,
        looseUnitsPerPack: units, looseUnitLabel: units ? label : null, loosePrice: price
    }, token);
    expect(r.status).toBe(200);
}
async function packsOnShelf(productUuid: string): Promise<number> {
    const r = await call('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${s.warehouse.uuid}`, undefined, token);
    return (r.body.result?.batches ?? []).reduce((a: number, b: any) => a + b.quantity, 0);
}
async function tillSale(units: number | null, qty: number, unitPrice: number) {
    const pin = await call('POST', 'pos/auth/pin', { terminalUuid: s.terminals.T7, pin: s.users.admin.pin }, token);
    const tok = pin.body.result.accessToken;
    const shift = (await call('GET', `pos/terminals/${s.terminals.T7}/shifts/current`, undefined, tok)).body.result;
    const subtotal = qty * unitPrice;
    const total = Math.round(subtotal * 1.18 * 100) / 100;
    const localId = `LU-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`;
    return call('POST', 'pos/orders/sync', {
        localId, terminalUuid: s.terminals.T7, shiftUuid: shift.uuid, isOffline: false, createdAtLocal: new Date().toISOString(),
        lines: [{ localLineId: `${localId}-1`, variantUuid: D1.variantUuid, quantity: qty, ...(units ? { unitsPerPack: units } : {}), unitPrice, discountType: 'NONE', discountValue: 0 }],
        orderDiscountType: 'NONE', orderDiscountValue: 0,
        payments: [{ localId: `${localId}-p`, method: 'CASH', amount: total, changeGiven: 0 }], offlineCredit: false,
        clientTotals: { subtotal, discountAmount: 0, taxTotal: Math.round(subtotal * 0.18 * 100) / 100, grandTotal: total }
    }, tok);
}

test.beforeAll(async () => {
    token = await login(ADMIN.email, ADMIN.password);
    await setLoose(D1.productUuid, 10, 'strip');
});
test.afterAll(async () => {
    await setLoose(D1.productUuid, null);
});

test.beforeEach(async ({ page }) => fresh(page)); // opens the shift on the terminal

test('LU-01 server: 3 strips cost 3 x 5.00 and take 0.3 of a pack from the batches', async ({ page: _p }) => {
    const before = await packsOnShelf(D1.productUuid);
    const r = await tillSale(10, 3, 5);
    expect(r.status).toBe(200);
    expect(r.body.result.success).toBeTruthy();
    const after = await packsOnShelf(D1.productUuid);
    expect(Math.round((before - after) * 10000) / 10000).toBe(0.3);
    const order = (await call('GET', `pos/orders/${r.body.result.orderUuid}`, undefined, token)).body.result;
    expect(order.lines[0]).toMatchObject({ quantity: 3, unitsPerPack: 10, unitLabel: 'strip', unitPrice: 5 });
});

test('LU-02 server: a loose sale of a product not set up for it is refused', async () => {
    const pin = await call('POST', 'pos/auth/pin', { terminalUuid: s.terminals.T7, pin: s.users.admin.pin }, token);
    const tok = pin.body.result.accessToken;
    const shift = (await call('GET', `pos/terminals/${s.terminals.T7}/shifts/current`, undefined, tok)).body.result;
    const localId = `LU-${Date.now()}-x`;
    const r = await call('POST', 'pos/orders/sync', {
        localId, terminalUuid: s.terminals.T7, shiftUuid: shift.uuid, isOffline: false, createdAtLocal: new Date().toISOString(),
        lines: [{ localLineId: 'a', variantUuid: D2.variantUuid, quantity: 2, unitsPerPack: 10, unitPrice: 1, discountType: 'NONE', discountValue: 0 }],
        orderDiscountType: 'NONE', orderDiscountValue: 0, payments: [{ localId: `${localId}-p`, method: 'CASH', amount: 2.36, changeGiven: 0 }], offlineCredit: false
    }, tok);
    expect(r.status === 400 || r.body?.result?.success === false).toBeTruthy();
});

test.describe('till', () => {
    test('LU-03 the tile offers one strip at 5.00 and the cart line says strips', async ({ page }) => {
        // a till that has not synced the setting yet cannot show the button
        await page.getByRole('link', { name: 'Settings' }).click();
        await page.getByTestId('settings-full-sync').click();
        await page.waitForTimeout(1500);
        await expect(page.getByTestId('settings-full-sync')).toBeEnabled({ timeout: 120_000 });
        await page.getByRole('link', { name: 'Sell' }).click();
        await search(page, D1.name);
        const loose = page.getByTestId(`pos-loose-${D1.sku}`);
        await expect(loose).toContainText('strip');
        await expect(loose).toContainText('5.00');
        await loose.click();
        await loose.click();
        const line = page.getByTestId(`pos-line-${D1.sku}`);
        await expect(line).toContainText('strips');
        await expect(line).toContainText('5.00');
        await expect(line.getByRole('button', { name: 'Quantity' })).toHaveText('2');
        // a whole pack is its own line, at the pack price
        await page.getByTestId(`pos-tile-${D1.sku}`).click({ position: { x: 20, y: 20 } });
        await expect(page.getByTestId(`pos-line-${D1.sku}`)).toHaveCount(2);
    });
});
