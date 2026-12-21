// DRAP maximum retail price (MRP): never sold above it. Run on terminal T6:
//   E2E_TERMINAL=T6 E2E_API_URL=https://localhost:52830/api npx playwright test tests/mrp
// Needs an API built WITH the Pharmacy_Mrp migration (a freshly built instance, not the long-running one). Uses product SCP
// (plain gadget, pack price 75.00, the store is tax-exclusive at 18%, so 75.00 sells at 88.50 with tax). MRP is tax-inclusive, so
// the till/server compare 75.00 x 1.18 with the MRP. Every test puts the MRP back to null afterwards. Data prefix: MRP-.
import { call, fresh, adminToken, replayOrder, SC, s, serverOrderByLocal, terminalUuid, test, expect } from '../shelf-cart/sc';

const P = SC.SCP;

/** The variant as the back office holds it, mapped to the full update body (PATCH api/variants replaces the editable fields). */
async function variantBody(token: string): Promise<any> {
    const r = await call('GET', `products/${P.id}`, undefined, token);
    const v = (r.body.result.variants as any[]).find(x => x.uuid === P.variantUuid);
    return {
        sku: v.sku, variantName: v.variantName, barcode: v.barcode ?? undefined, purchasePrice: v.purchasePrice, sellingPrice: v.sellingPrice,
        weight: v.weightKg ?? undefined, dimensions: v.dimensions ?? undefined, isDefault: v.isDefault,
        isAvailableForRetail: v.isAvailableForRetail, isAvailableForPos: v.isAvailableForPos, isAvailableForMirMiv: v.isAvailableForMirMiv,
        isAvailableForProduction: v.isAvailableForProduction, isAvailableForServices: v.isAvailableForServices,
        reorderPoint: v.reorderPoint ?? undefined, sortOrder: v.sortOrder ?? undefined,
        saleOrderMinQty: v.saleOrderMinQty ?? undefined, saleOrderMaxQty: v.saleOrderMaxQty ?? undefined, mrp: v.mrp ?? undefined
    };
}
async function setMrp(mrp: number | null, sellingPrice?: number) {
    const token = await adminToken();
    const body = await variantBody(token);
    body.mrp = mrp ?? undefined;
    if (sellingPrice !== undefined) body.sellingPrice = sellingPrice;
    return call('PATCH', `variants/${P.variantUuid}`, body, token);
}
async function readMrp(): Promise<number | null> {
    const token = await adminToken();
    return (await variantBody(token)).mrp ?? null;
}

test.beforeEach(async ({ page }) => fresh(page)); // opens the shift on the terminal
test.afterEach(async () => { await setMrp(null, P.price); });
test.afterAll(async () => { await setMrp(null, P.price); });

test('MRP-01 back office: a price above the MRP is refused, at or below is saved, null clears it', async () => {
    const over = await setMrp(50); // price 75 > MRP 50
    expect(over.status).toBe(400);
    expect(JSON.stringify(over.body)).toMatch(/above the MRP/);
    expect(await readMrp()).toBeNull();

    expect((await setMrp(75)).status).toBe(200); // at MRP
    expect(await readMrp()).toBe(75);
    expect((await setMrp(90)).status).toBe(200); // below MRP
    expect(await readMrp()).toBe(90);
    expect((await setMrp(0)).status).toBe(400); // an MRP of zero is not an MRP
    expect(await readMrp()).toBe(90);
});

test('MRP-02 catalog: the till catalogue carries the MRP, and none when unset', async () => {
    expect((await setMrp(95)).status).toBe(200);
    const token = await adminToken();
    const cat = (await call('GET', `pos/sync/catalog?terminalUuid=${terminalUuid}&limit=500`, undefined, token)).body.result;
    expect(cat.items.find((i: any) => i.variantUuid === P.variantUuid).mrp).toBe(95);
    expect((await setMrp(null)).status).toBe(200);
    const cat2 = (await call('GET', `pos/sync/catalog?terminalUuid=${terminalUuid}&limit=500`, undefined, token)).body.result;
    expect(cat2.items.find((i: any) => i.variantUuid === P.variantUuid).mrp ?? null).toBeNull();
});

test('MRP-03 server: a sale above the MRP is refused online, at the MRP it goes through', async () => {
    expect((await setMrp(88.5)).status).toBe(200); // 75.00 + 18% tax = 88.50
    const over = await replayOrder([{ key: 'SCP', qty: 1, price: 76 }]); // 76 + 18% = 89.68 > 88.50
    expect(over.status).toBe(400);
    expect(JSON.stringify(over.body)).toMatch(/above MRP 88\.50/);

    const ok = await replayOrder([{ key: 'SCP', qty: 1 }]); // 88.50, exactly the MRP
    expect(ok.status).toBe(200);
    expect(ok.body.result.success).toBeTruthy();
    await serverOrderByLocal(ok.localId);
    expect(ok.body.result.flags ?? []).not.toContain("PRICE_ABOVE_MRP");
});

test('MRP-04 server: an offline sale above the MRP already happened, so it is booked and flagged', async () => {
    expect((await setMrp(88.5)).status).toBe(200);
    const r = await replayOrder([{ key: 'SCP', qty: 1, price: 76 }], { offline: true });
    expect(r.status).toBe(200);
    expect(r.body.result.success).toBeTruthy();
    expect(r.body.result.flags).toContain('PRICE_ABOVE_MRP');
});

test('MRP-05 server: with no MRP there is no limit', async () => {
    expect(await readMrp()).toBeNull();
    const r = await replayOrder([{ key: 'SCP', qty: 1, price: 76 }]);
    expect(r.status).toBe(200);
    expect(r.body.result.flags ?? []).not.toContain('PRICE_ABOVE_MRP');
});

test('MRP-06 till: the tile shows the MRP and the product still sells at or below it', async ({ page }) => {
    expect((await setMrp(100)).status).toBe(200);
    await page.getByRole('link', { name: 'Settings' }).click();
    await page.getByTestId('settings-full-sync').click();
    await page.waitForTimeout(1500);
    await expect(page.getByTestId('settings-full-sync')).toBeEnabled({ timeout: 120_000 });
    await page.getByRole('link', { name: 'Sell' }).click();
    await page.getByPlaceholder(/Search name, SKU/).fill(P.name);
    const tile = page.getByTestId(`pos-tile-${P.sku}`);
    await expect(tile).toContainText('MRP 100.00');
    await tile.click();
    await expect(page.getByTestId(`pos-line-${P.sku}`)).toBeVisible();
});
