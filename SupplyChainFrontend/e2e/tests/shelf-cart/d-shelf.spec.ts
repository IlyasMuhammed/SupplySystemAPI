
import { search } from '../till';
import { call, fresh, expect, test, SC, adminToken, batchQty, cartIsEmpty, find, line, nameOf, orderOf, qtyBtn, replayOrder, s, sellCashExact, serverOrderByLocal, setQty, syncTill, tap, tile, toastText, warehouseUuid } from './sc';

test.beforeEach(async ({ page }) => fresh(page));

const oos = (page) => page.getByText(/is out of stock\./i).first();
/** A refusal of a medicine opens the (modal) Alternatives dialog: close it before the next step. */
const dismiss = async (page) => { await page.keyboard.press('Escape'); await expect(page.getByTestId('pos-alternatives-dialog')).toBeHidden(); };
const waitBatches = async (key: string, pred: (b: Record<string, number>) => boolean, ms = 90_000) => {
    const end = Date.now() + ms;
    let b = await batchQty(key);
    while (!pred(b) && Date.now() < end) { await new Promise(r => setTimeout(r, 4000)); b = await batchQty(key); }
    return b;
};

test('D-01 normal in-stock item: no warnings, adds', async ({ page }) => {
    await find(page, 'D3');
    await expect(tile(page, 'D3').getByTestId('pos-near-expiry')).toHaveCount(0);
    await expect(tile(page, 'D3').getByTestId('pos-out-of-stock')).toHaveCount(0);
    await expect(tile(page, 'D3').getByTestId('pos-expired')).toHaveCount(0);
    await expect(tile(page, 'D3')).toContainText(/\d+ in stock/);
    await tile(page, 'D3').click();
    await expect(line(page, 'D3')).toBeVisible();
    await expect(page.getByText(/expires on|cannot be sold|out of stock/i)).toHaveCount(0);
});

test('D-02 near-expiry badge on the tile and notice on add (still sellable)', async ({ page }) => {
    await find(page, 'D1');
    await expect(tile(page, 'D1').getByTestId('pos-near-expiry')).toBeVisible();
    await expect(tile(page, 'D1').getByTestId('pos-near-expiry')).toContainText(/Exp \d{1,2} \w{3} \d{4}/);
    await tile(page, 'D1').click();
    await expect(page.getByText(/expires on/i)).toBeVisible();
    await expect(line(page, 'D1')).toBeVisible();
});

test('D-03 fully expired medicine is blocked', async ({ page }) => {
    await find(page, 'D2');
    await expect(tile(page, 'D2').getByTestId('pos-expired')).toBeVisible();
    await tile(page, 'D2').click();
    await expect(page.getByText(/cannot be sold: the stock here is expired/i)).toBeVisible();
    await cartIsEmpty(page);
});

test('D-04/D-05 D1: 70 allowed, 71 refused with the sellable count', async ({ page }) => {
    await tap(page, 'D1');
    await setQty(page, 'D1', 71);
    await expect(page.getByText(/only 70 can be sold\. The rest of the stock is expired/i)).toBeVisible();
    await setQty(page, 'D1', 70);
    await expect(qtyBtn(page, 'D1')).toHaveText('70');
});

test('D-06 FEFO on the server: 25 sold -> 20 from S-NEAR, 5 from S-FAR, S-OLD (expired) untouched', async ({ page }) => {
    const before = await batchQty('SCA');
    expect(before['S-NEAR']).toBeGreaterThanOrEqual(20);
    expect(before['S-FAR']).toBeGreaterThanOrEqual(5);
    await tap(page, 'SCA');
    await setQty(page, 'SCA', 25);
    await expect(qtyBtn(page, 'SCA')).toHaveText('25');
    const localId = await sellCashExact(page);
    const { order } = await serverOrderByLocal(localId);
    expect(order.status).not.toBe('VOIDED');
    const after = await waitBatches('SCA', b => b['S-NEAR'] === before['S-NEAR'] - 20);
    expect(after['S-NEAR']).toBe(before['S-NEAR'] - 20);
    expect(after['S-FAR']).toBe(before['S-FAR'] - 5);
    expect(after['S-OLD']).toBe(before['S-OLD']);
    const done = await orderOf((await serverOrderByLocal(localId)).tok, order.uuid);
    expect(done.stockPosted, JSON.stringify(done.postingError)).toBe(true);
});

test('D-07 batch expiring today is still sellable today', async ({ page }) => {
    await tap(page, 'SCT');
    await expect(line(page, 'SCT')).toBeVisible();
    await expect(page.getByText(/cannot be sold|expired/i)).toHaveCount(0);
    // "blocked tomorrow" cannot be shown without moving the server clock: covered by pos-pharmacy.spec.ts (unit).
});

test('D-08 offline sales reduce the shelf: 20 from the near batch, next sale draws from the far batch', async ({ page, context }) => {
    const before = await batchQty('SCQ');
    expect(before['Q-NEAR']).toBe(20);
    await tap(page, 'SCQ');
    await expect(tile(page, 'SCQ').getByTestId('pos-near-expiry')).toBeVisible();
    await setQty(page, 'SCQ', 20);
    let localId = '';
    await context.setOffline(true);
    try {
        await expect(page.getByTestId('pos-online')).not.toContainText(/online/i, { timeout: 30_000 }).catch(() => undefined);
        localId = await sellCashExact(page);
        // 70 on hand, 20 pending: sellable is 50
        await tap(page, 'SCQ');
        await setQty(page, 'SCQ', 51);
        await expect(page.getByText(/only 50 can be sold|only 50 in stock/i)).toBeVisible();
        await setQty(page, 'SCQ', 50);
        await expect(qtyBtn(page, 'SCQ')).toHaveText('50');
        await expect(tile(page, 'SCQ').getByTestId('pos-near-expiry')).toHaveCount(0); // the near batch is used up on this device
    } finally {
        await context.setOffline(false);
    }
    const { order } = await serverOrderByLocal(localId, 40);
    expect(order).toBeTruthy();
    const after = await waitBatches('SCQ', b => b['Q-NEAR'] === 0);
    expect(after['Q-NEAR']).toBe(0);
    expect(after['Q-FAR']).toBe(before['Q-FAR']);
});

test('D-09/D-10c never-received item: the till refuses it', async ({ page }) => {
    await tap(page, 'D4');
    await expect(oos(page)).toBeVisible();
    await expect(page.getByText(/Calpol Syrup is out of stock\./)).toBeVisible();
    await cartIsEmpty(page);
});

test('D-09 server books a never-received item below zero and flags NEGATIVE_STOCK (offline/stale safety net)', async () => {
    const r = await replayOrder([{ key: 'SCZ', qty: 1 }]);
    expect(r.status, JSON.stringify(r.body)).toBe(200);
    expect(r.body.result.success, JSON.stringify(r.body.result)).toBe(true);
    const order = await orderOf(r.tok, r.body.result.orderUuid);
    expect(order.flags).toContain('NEGATIVE_STOCK');
});

test('D-10 out-of-stock tile is flagged', async ({ page }) => {
    await find(page, 'D5');
    await expect(tile(page, 'D5')).toHaveAttribute('data-stock', 'out');
    await expect(tile(page, 'D5').getByTestId('pos-out-of-stock')).toBeVisible();
    await expect(tile(page, 'D5').getByTestId('pos-out-of-stock')).toContainText('Out of stock');
    expect(await tile(page, 'D5').evaluate(e => getComputedStyle(e).borderTopColor)).toMatch(/rgb/);
});

test('D-10a out-of-stock item is refused; nothing in the cart', async ({ page }) => {
    await tap(page, 'D5');
    await expect(page.getByText(/Disprin 300 mg is out of stock\./)).toBeVisible();
    await cartIsEmpty(page);
});

test('D-10a/E: out-of-stock make with same-salt makes opens the Alternatives dialog', async ({ page }) => {
    await tap(page, 'SCB');
    await expect(oos(page)).toBeVisible();
    await expect(page.getByTestId('pos-alternatives-dialog')).toBeVisible();
    await cartIsEmpty(page);
});

test('D-10b refused by every route: barcode scan, search + Enter, quantity edit, plus button', async ({ page }) => {
    // barcode scan
    await page.keyboard.type(s.products.D5.barcode, { delay: 5 });
    await page.keyboard.press('Enter');
    await expect(oos(page)).toBeVisible();
    await dismiss(page);
    await cartIsEmpty(page);
    // search + Enter (single match)
    const box = page.getByPlaceholder(/Search name, SKU/);
    await box.fill(s.products.D5.name);
    await box.press('Enter');
    await expect(oos(page)).toBeVisible();
    await dismiss(page);
    await cartIsEmpty(page);
    // quantity edit and plus above the stock (SCG has 5)
    await tap(page, 'SCG');
    await setQty(page, 'SCG', 8);
    await expect(page.getByText(/only 5 in stock/i).first()).toBeVisible();
    await expect(qtyBtn(page, 'SCG')).toHaveText('1');
    await setQty(page, 'SCG', 5);
    await expect(qtyBtn(page, 'SCG')).toHaveText('5');
    await line(page, 'SCG').getByTestId('pos-plus').click();
    await expect(page.getByText(/only 5 in stock/i).first()).toBeVisible();
    await expect(qtyBtn(page, 'SCG')).toHaveText('5');
});

test('D-10d quantity above what is left: SCG has 5', async ({ page }) => {
    await tap(page, 'SCG');
    for (let i = 0; i < 4; i++) await line(page, 'SCG').getByTestId('pos-plus').click();
    await expect(qtyBtn(page, 'SCG')).toHaveText('5');
    await tap(page, 'SCG'); // tapping the tile once more is also "one more"
    await expect(page.getByText(/only 5 in stock/i).first()).toBeVisible();
    await expect(qtyBtn(page, 'SCG')).toHaveText('5');
});

test('D-10e last unit sold flips the tile to Out of stock', async ({ page }) => {
    await find(page, 'SCH');
    await expect(tile(page, 'SCH')).toContainText(/1 in stock/);
    await tile(page, 'SCH').click();
    const localId = await sellCashExact(page);
    await search(page, nameOf('SCH'));
    await expect(tile(page, 'SCH')).toHaveAttribute('data-stock', 'out', { timeout: 60_000 });
    await expect(tile(page, 'SCH').getByTestId('pos-out-of-stock')).toBeVisible();
    await tile(page, 'SCH').click();
    await expect(oos(page)).toBeVisible();
    await cartIsEmpty(page);
    await serverOrderByLocal(localId);
});

test('D-10f offline sales count against stock: sell 4 of 5, then 2 is refused', async ({ page, context }) => {
    await tap(page, 'SCR');
    await setQty(page, 'SCR', 4);
    await context.setOffline(true);
    let localId = '';
    try {
        localId = await sellCashExact(page);
        await tap(page, 'SCR');
        await setQty(page, 'SCR', 2);
        await expect(page.getByText(/only 1 in stock/i).first()).toBeVisible();
        await expect(qtyBtn(page, 'SCR')).toHaveText('1');
    } finally {
        await context.setOffline(false);
    }
    await serverOrderByLocal(localId, 40);
});

test('D-10g expired differs from out of stock (different badge and wording, both blocked)', async ({ page }) => {
    await find(page, 'D2');
    await expect(tile(page, 'D2').getByTestId('pos-expired')).toContainText('Expired');
    await expect(tile(page, 'D2').getByTestId('pos-out-of-stock')).toHaveCount(0);
    await tile(page, 'D2').click();
    const e = page.getByText(/stock here is expired/i);
    await expect(e).toBeVisible();
    await expect(page.getByText(/out of stock\./i)).toHaveCount(0);
    await dismiss(page);
    await find(page, 'D5');
    await tile(page, 'D5').click();
    await expect(oos(page)).toBeVisible();
    await cartIsEmpty(page);
});

test('D-10h item that holds no stock (service) still sells', async ({ page }) => {
    await find(page, 'D9');
    await expect(tile(page, 'D9').getByTestId('pos-not-tracked')).toBeVisible();
    await tile(page, 'D9').click();
    await expect(line(page, 'D9')).toBeVisible();
    await setQty(page, 'D9', 3);
    await expect(qtyBtn(page, 'D9')).toHaveText('3');
});

test('D-10i mixed basket: only the out-of-stock line is refused, payment still works', async ({ page }) => {
    await tap(page, 'D3');
    await tap(page, 'D5');
    await expect(oos(page)).toBeVisible();
    await dismiss(page);
    await expect(line(page, 'D3')).toBeVisible();
    await expect(line(page, 'D5')).toHaveCount(0);
    await expect(qtyBtn(page, 'D3')).toHaveText('1');
    await expect(page.getByTestId('pos-pay')).toBeEnabled();
    // really pay it, with an SC product so only my stock moves
    await page.getByTestId('pos-clear').click(); // one line: a single tap clears
    await tap(page, 'SCK');
    await tap(page, 'D5');
    await expect(oos(page)).toBeVisible();
    await dismiss(page);
    const localId = await sellCashExact(page);
    const { order } = await serverOrderByLocal(localId);
    expect(order.lines).toHaveLength(1);
});

test('D-10j payment-time recheck: stock reduced elsewhere, pay is refused, cart kept', async ({ page }) => {
    const t = await adminToken();
    const v = SC.SCJ;
    await tap(page, 'SCJ');
    await setQty(page, 'SCJ', 2);
    const adj = (type: 'DECREASE' | 'INCREASE', qty: number) => call('POST', 'stock-adjustments', { variantId: v.variantId, warehouseId: s.warehouse.id, adjType: type, reason: 'SC test', qtyAdjusted: type === 'DECREASE' ? -qty : qty, unitCost: 10, batchNumber: 'S-J1', ...(type === 'INCREASE' ? { expiryDate: new Date(Date.now() + 400 * 864e5).toISOString().slice(0, 10) } : {}) }, t);
    const approve = async (r: any) => { if (r.body?.result?.status === 'PENDING_APPROVAL') await call('POST', `stock-adjustments/${r.body.result.uuid}/approve`, {}, t); return r; };
    const orig = (await batchQty('SCJ'))['S-J1'];
    try {
        const r = await approve(await adj('DECREASE', orig));
        expect(r.status, JSON.stringify(r.body)).toBeLessThan(300);
        await syncTill(page);
        // precondition: the till has really received the lower stock (otherwise this would test the sync, not the recheck)
        await find(page, 'SCJ');
        await expect(tile(page, 'SCJ')).toHaveAttribute('data-stock', 'out', { timeout: 60_000 });
        await page.getByTestId('pos-search-clear').click();
        await page.getByTestId('pos-quick-cash').click();
        await expect(page.getByText(/out of stock|only \d+ in stock/i).first()).toBeVisible({ timeout: 60_000 });
        await expect(page.getByTestId('receipt-paper')).toHaveCount(0);
        await page.getByRole('link', { name: 'Sell' }).click();
        await expect(line(page, 'SCJ')).toBeVisible(); // cart kept
    } finally {
        const back = await batchQty('SCJ');
        if ((back['S-J1'] ?? 0) < orig) await approve(await adj('INCREASE', orig - (back['S-J1'] ?? 0)));
    }
});

test('D-10m server is the safety net: an over-stock order is accepted and flagged NEGATIVE_STOCK', async () => {
    const before = await batchQty('SCN');
    const r = await replayOrder([{ key: 'SCN', qty: 5 }]);
    expect(r.status, JSON.stringify(r.body)).toBe(200);
    expect(r.body.result.success, JSON.stringify(r.body.result)).toBe(true);
    const order = await orderOf(r.tok, r.body.result.orderUuid);
    expect(order.flags).toContain('NEGATIVE_STOCK');
    expect(order.lines).toHaveLength(1);
    expect(order.grandTotal).toBeCloseTo(80 * 5 * 1.18, 2);
    expect(Object.keys(before).length).toBeGreaterThan(0);
});

test('D-11 stock updates after a sale: sell 2 of SCK, the tile count drops by 2', async ({ page }) => {
    await find(page, 'SCK');
    const read = async () => Number(((await tile(page, 'SCK').innerText()).match(/(\d+(?:\.\d+)?) in stock/) ?? [])[1]);
    const n0 = await read();
    expect(n0).toBeGreaterThan(10);
    await tile(page, 'SCK').click();
    await line(page, 'SCK').getByTestId('pos-plus').click();
    await sellCashExact(page);
    await search(page, nameOf('SCK'));
    await expect.poll(read, { timeout: 90_000 }).toBe(n0 - 2);
});

test('D-12 non-medicine item has no batch/expiry UI', async ({ page }) => {
    await find(page, 'D8');
    const t = tile(page, 'D8');
    await expect(t.getByTestId('pos-near-expiry')).toHaveCount(0);
    await expect(t.getByTestId('pos-expired')).toHaveCount(0);
    await expect(t.getByTestId('pos-salt')).toHaveCount(0);
    await t.click();
    await expect(line(page, 'D8')).toBeVisible();
    await expect(page.getByText(/expires on|expired/i)).toHaveCount(0);
    await expect(line(page, 'D8').getByTestId('pos-alternatives')).toHaveCount(0); // E-06: no swap control
});

test('D-13 weighed / pack item', async () => {
    test.skip(true, 'No weighable product is configured in the E2E org (isWeighable cannot be set through the product API used by the seed)');
});

test('D-14 server refuses an expired-only item and consumes no expired batch', async () => {
    const before = await batchQty('SCX');
    const r = await replayOrder([{ key: 'SCX', qty: 1 }]);
    const refused = r.status >= 400 || r.body.result?.success === false;
    expect(refused, `server accepted an expired sale: ${JSON.stringify(r.body).slice(0, 400)}`).toBe(true);
    const after = await batchQty('SCX');
    expect(after['S-EXP']).toBe(before['S-EXP']);
});

test('D-10l Euro Store (non-pharmacy) till is not blocked', async () => {
    test.skip(true, 'Brief: E2EPHARMA only, no other organisation may be touched. Covered by pos-pharmacy.spec.ts (unit).');
});
