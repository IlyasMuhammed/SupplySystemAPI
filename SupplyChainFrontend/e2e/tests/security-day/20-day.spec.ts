// O. Real-day scenarios, chained on terminal T8 (the go-live acceptance scripts). Serial: each one starts where the last ended.
import { seed } from '../till';
import { expect, test } from './fixture';
import { adminTok, api, call, closeOpenShift, createProduct, day, ensureExpiredBatch, ensureSetup, hasState, ok, onHand, pinToken, r2, rnd5, setBatchQty, state, termUuid, total } from './se';
import {
    addToCart, cardExact, cashExact, cashTender, currentShift, emptyCart, goTo, line, lockTo, money, newSale, openShiftAndSell, pickCustomer, pinIn,
    readReceipt, refusal, waitSynced, returnFromHistory, serverOrder, setQty, shiftSummary, syncNow, tap, voidOrderFromHistory, withTax
} from './ui';

const s = seed();
test.describe.configure({ mode: 'default' });
const P = () => state().products as Record<string, any>;
let signedAs: 'admin' | 'cashier' | null = null;

/** Who is at the till: signs in / switches as needed; the supervisor opens the shift when there is none. */
async function asUser(page, who: 'admin' | 'cashier'): Promise<void> {
    const pin = page.getByTestId('pos-pin');
    await expect(pin.or(page.getByTestId('pos-sell')).or(page.getByTestId('pos-shift')).or(page.getByTestId('shift-open'))).toBeVisible({ timeout: 120_000 });
    if (await pin.isVisible()) signedAs = null;
    if (signedAs !== who) {
        if (signedAs) await lockTo(page, who); else await pinIn(page, who);
        signedAs = who;
    }
    const sell = page.getByTestId('pos-sell');
    if (await sell.isVisible()) { await waitSynced(page); return; }
    if ((await page.getByTestId('shift-open').isVisible()) || (await page.getByTestId('shift-ask').isVisible())) {
        if (who === 'admin') { await openShiftAndSell(page, 5000); return; }
        await lockTo(page, 'admin'); signedAs = 'admin';
        await openShiftAndSell(page, 5000);
        await lockTo(page, 'cashier'); signedAs = 'cashier';
        return;
    }
    await goTo(page, 'Sell');
    await expect(sell).toBeVisible({ timeout: 90_000 });
}

/** The till's view of a variant: available quantity and batches (a pharmacy snapshot straight from the server). */
async function tillStock(variantUuid: string): Promise<{ available: number; undated: number; batches: any[] }> {
    const t = await pinToken(s.users.admin.pin);
    const r = await call('GET', `pos/sync/stock?terminalUuid=${termUuid()}`, undefined, t);
    const row = (r.body.result.items as any[]).find(x => x.variantUuid === variantUuid);
    return row ? { available: Number(row.available), undated: Number(row.undated ?? 0), batches: row.batches ?? [] } : { available: 0, undated: 0, batches: [] };
}

async function posted(order: any, label: string): Promise<any> {
    const t = await adminTok();
    let o = order;
    const end = Date.now() + 90_000;
    while (!(o.stockPosted && o.financePosted) && Date.now() < end) {
        await new Promise(r => setTimeout(r, 4000));
        o = ok(await call('GET', `pos/orders/${order.uuid}`, undefined, t), 'order');
    }
    expect(o.postingError ?? null, `${label}: posting error`).toBeNull();
    expect(o.stockPosted, `${label}: stock posted`).toBe(true);
    expect(o.financePosted, `${label}: finance posted`).toBe(true);
    return o;
}

const grand = async (page) => (await page.getByTestId('pos-grand-total').innerText()).replace(/[^0-9.]/g, '');

test.beforeAll(async () => {
    test.setTimeout(900_000);
    if (!hasState()) await ensureSetup();
    await closeOpenShift();
    const p = P();
    await setBatchQty(p.SE1, 'SE1-A', 400, 100);
    await setBatchQty(p.SE2, 'SE2-A', 300, 100);
    await setBatchQty(p.SE4b, 'SE4B-A', 300, 30);
    await setBatchQty(p.SE4c, 'SE4C-A', 300, 30);
    const plain = await tillStock(p.SE3.variantUuid);
    if (plain.available < 50) ok(await api('POST', 'stock-adjustments', { variantId: p.SE3.variantId, warehouseId: s.warehouse.id, adjType: 'INCREASE', reason: 'SE reset', qtyAdjusted: 50 - plain.available, unitCost: 120 }), 'SE3 top-up');
});

// ── O-01 morning to close ─────────────────────────────────────────────────────────────────────────────────────────────
test('O-01 morning to close: 10 mixed baskets, return, void, cash drop, exact count, everything reconciles', async ({ page }) => {
    test.setTimeout(3_300_000);
    const p = P();
    const tag = rnd5();
    const regularPhone = `039998${tag}`;
    const creditPhone = `039998${String(Number(tag) + 1).padStart(5, '0')}`;
    // customers made before the shift so the till has them
    const tokPin = await pinToken(s.users.cashier.pin);
    ok(await call('POST', 'pos/customers/quick', { name: `E2E SE Regular ${tag}`, phone: regularPhone }, tokPin), 'regular customer');
    const credit = ok(await call('POST', 'customers', { name: `E2E SE Credit ${tag}`, customerType: 'INDIVIDUAL', mobile: creditPhone, phone: creditPhone, creditLimit: 5000 }, await adminTok()), 'credit customer');
    const creditUuid = typeof credit === 'string' ? credit : credit.uuid ?? credit;
    ok(await call('PUT', `pos/customers/${creditUuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }, await adminTok()), 'credit settings');

    const before: Record<string, number> = {};
    for (const k of ['SE1', 'SE2', 'SE3', 'SE4b', 'SE4c']) before[k] = (await tillStock(p[k].variantUuid)).available;

    // 1. supervisor opens the shift with a 5,000 float; cashier signs in
    await asUser(page, 'admin');
    const shiftNow = await currentShift();
    expect(shiftNow?.status).toBe('OPEN');
    expect(Number(shiftNow.openingFloat)).toBe(5000);
    const shiftUuid = shiftNow.uuid;
    await syncNow(page); // customers created above
    await asUser(page, 'cashier');
    await expect(page.getByTestId('pos-cashier')).toContainText(/cashier/i);
    await emptyCart(page);

    const orders: any[] = [];
    const record = async (label: string, sale, total: number) => {
        expect(Number(sale.total.replace(/[^0-9.]/g, '')), `${label}: receipt total`).toBe(total);
        const o = await serverOrder(sale);
        expect(o.grandTotal, `${label}: server total`).toBe(total);
        orders.push({ label, sale, o, total });
        return o;
    };
    const sell = async (label: string, items: [string, number][], total: number, pay: () => Promise<any>) => {
        for (const [k, q] of items) await addToCart(page, p[k], q);
        await expect(page.getByTestId('pos-grand-total')).toContainText(money(total));
        const sale = await pay();
        await newSale(page);
        return record(label, sale, total);
    };

    await sell('b1 cash exact', [['SE1', 2], ['SE2', 1]], 271.4, () => cashExact(page));
    await sell('b2 cash with change', [['SE3', 1]], 236, () => cashTender(page, 300, 64));
    await sell('b3 card', [['SE4b', 3]], 159.3, () => cardExact(page, 'SE-CARD-0001'));
    await sell('b4 cash exact', [['SE4c', 2], ['SE2', 2]], 165.2, () => cashExact(page));

    // 5. customer found by phone (international format)
    await addToCart(page, p.SE1, 1);
    await pickCustomer(page, `+92${regularPhone.slice(1)}`, `E2E SE Regular ${tag}`);
    let sale = await cashExact(page);
    let o5 = await record('b5 phone customer', sale, 118);
    expect(o5.customerName).toBe(`E2E SE Regular ${tag}`);
    await newSale(page);

    // 6. sale on account
    await addToCart(page, p.SE3, 2);
    await pickCustomer(page, creditPhone, `E2E SE Credit ${tag}`);
    await page.getByTestId('pos-pay').click();
    await page.getByTestId('pay-method-ON_ACCOUNT').click();
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    sale = await readReceipt(page);
    const o6 = await record('b6 on account', sale, 472);
    expect(o6.paymentStatus).toMatch(/CREDIT/);
    expect(o6.customerName).toBe(`E2E SE Credit ${tag}`);
    await newSale(page);

    // 7. split tender: 200 cash + 260.20 card
    await addToCart(page, p.SE1, 3);
    await addToCart(page, p.SE4b, 2);
    await expect(page.getByTestId('pos-grand-total')).toContainText(money(460.2));
    await page.getByTestId('pos-pay').click();
    await page.getByTestId('pay-method-CASH').click();
    await page.getByTestId('pay-amount').fill('200');
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-due')).toContainText(money(260.2));
    await page.getByTestId('pay-method-CARD').click();
    await page.getByTestId('pay-amount').fill('260.2');
    await page.getByTestId('pay-ref').fill('SE-CARD-0007');
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    sale = await readReceipt(page);
    const o7 = await record('b7 split', sale, 460.2);
    expect(o7.payments.map((x: any) => `${x.method}:${x.amount}`).sort()).toEqual(['CARD:260.2', 'CASH:200']);
    await newSale(page);

    const b8 = await sell('b8 cash exact', [['SE2', 5]], 177, () => cashExact(page));
    await sell('b9 cash with change', [['SE1', 1], ['SE3', 1]], 354, () => cashTender(page, 500, 146));
    const b10 = await sell('b10 (to be voided)', [['SE4c', 4]], 188.8, () => cashExact(page));

    // supervisor: return 2 of b8, void b10, cash drop
    await lockTo(page, 'admin'); signedAs = 'admin';
    await goTo(page, 'Sell');
    const ret = await returnFromHistory(page, b8.orderNumber, p.SE2, 2);
    expect(ret.refund.replace(/[^0-9.]/g, '')).toBe('70.80');
    await page.getByTestId('ret-receipt-new').click();
    await voidOrderFromHistory(page, b10.orderNumber, 'SE test: customer changed mind');
    await goTo(page, 'Shift');
    await page.getByTestId('shift-cash-out').click();
    await page.getByTestId('cash-amount').fill('2000');
    await page.getByRole('button', { name: /Safe drop/i }).click();
    await page.getByTestId('cash-save').click();
    await expect(page.getByTestId('shift-movements')).toContainText('2,000', { timeout: 90_000 });

    // posted to stock and finance, one by one
    for (const x of orders) { x.o = await posted(x.o, x.label); expect(x.o.flags ?? [], `${x.label} flags`).not.toContain('NEGATIVE_STOCK'); }
    const voided = ok(await call('GET', `pos/orders/${b10.uuid}`, undefined, await adminTok()), 'b10');
    expect(voided.status).toMatch(/VOID/);

    // shift totals: cash 1,521.60 (b10 voided), card 419.50, credit 472.00, expected cash 4,450.80
    await expect.poll(async () => (await shiftSummary(shiftUuid)).shift.orderCount, { timeout: 120_000 }).toBeGreaterThanOrEqual(9);
    const sum = await shiftSummary(shiftUuid);
    console.log('O-01 shift', JSON.stringify({ cash: sum.shift.totalCashSales, card: sum.shift.totalCardSales, credit: sum.shift.totalCreditSales, refunds: sum.shift.totalCashRefunds, out: sum.shift.totalCashOut, exp: sum.shift.expectedCashClosing, n: sum.shift.orderCount, byMethod: sum.byMethod }));
    expect(sum.shift.totalCardSales).toBe(419.5);
    expect(sum.shift.totalCreditSales).toBe(472);
    expect(sum.shift.totalCashSales, 'cash sales exclude the voided order').toBe(1521.6);
    expect(sum.shift.totalCashRefunds).toBe(70.8);
    expect(sum.shift.totalCashOut).toBe(2000);
    expect(sum.shift.expectedCashClosing).toBe(r2(5000 + 1521.6 - 70.8 - 2000));

    // stock: sold less returned, voided order restored
    const sold = { SE1: 7, SE2: 8 - 2, SE3: 4, SE4b: 5, SE4c: 2 };
    for (const [k, q] of Object.entries(sold)) {
        const now = (await tillStock(p[k].variantUuid)).available;
        expect(now, `${k} stock (was ${before[k]})`).toBe(before[k] - q);
    }

    // close with the exact count
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('close-pending')).toHaveCount(0, { timeout: 120_000 });
    const expectedText = (await page.getByTestId('close-expected').innerText()).replace(/[^0-9.]/g, '');
    expect(Number(expectedText)).toBe(4450.8);
    await page.getByTestId('close-count').fill('4450.80');
    await expect(page.getByTestId('close-variance')).toContainText('0.00');
    await page.getByTestId('close-submit').click();
    await expect(page.getByTestId('close-result')).toContainText(/Reconciled/i, { timeout: 120_000 });
    const closed = ok(await call('GET', `pos/shifts/${shiftUuid}`, undefined, await adminTok()), 'closed shift');
    expect(closed.cashVariance).toBe(0);
    expect(['RECONCILED', 'CLOSED']).toContain(closed.status);
    // reports reconcile with finance: every non-void order produced an invoice/posting
    for (const x of orders.filter(y => y.label !== 'b10 (to be voided)')) expect(x.o.financePosted, x.label).toBe(true);
    await page.getByTestId('close-done').click();
    signedAs = null;
});

// ── O-02 stock-out and substitute ─────────────────────────────────────────────────────────────────────────────────────
test('O-02 brand with no stock: refused, Alternatives, sells the cheapest in-stock generic', async ({ page }) => {
    test.setTimeout(900_000);
    const p = P();
    await setBatchQty(p.SE4b, 'SE4B-A', 300, 30);
    await setBatchQty(p.SE4c, 'SE4C-A', 300, 30);
    await asUser(page, 'cashier');
    await emptyCart(page);
    const before = (await tillStock(p.SE4c.variantUuid)).available;
    await tap(page, p.SE4a);
    await expect(refusal(page).getByText(/is out of stock\./i).first()).toBeVisible();
    const dlg = page.getByTestId('pos-alternatives-dialog');
    await expect(dlg).toBeVisible();
    const names = await dlg.locator('button strong').allInnerTexts();
    expect(names[0], 'cheapest in-stock first').toContain('Gen-C');
    expect(names[1]).toContain('Gen-B');
    await expect(page.getByTestId(`pos-alternative-${p.SE4a.sku}`)).toHaveCount(0);
    await page.getByTestId(`pos-alternative-${p.SE4c.sku}`).click();
    await expect(line(page, p.SE4c)).toBeVisible();
    await expect(line(page, p.SE4a)).toHaveCount(0);
    await expect(page.getByTestId('pos-grand-total')).toContainText(money(withTax(40)));
    const sale = await cashExact(page);
    expect(sale.total).toContain('47.20');
    const o = await posted(await serverOrder(sale), 'O-02');
    expect(o.lines).toHaveLength(1);
    expect(o.lines[0].sku).toBe(p.SE4c.sku);
    expect(o.lines[0].unitPrice).toBe(40);
    expect(o.grandTotal).toBe(47.2);
    await newSale(page);
    expect((await tillStock(p.SE4c.variantUuid)).available).toBe(before - 1);
});

// ── O-03 expired shelf trap ───────────────────────────────────────────────────────────────────────────────────────────
test('O-03 expired + good batches of one medicine: a big quantity stops at the sellable stock, expired is never used', async ({ page }) => {
    test.setTimeout(900_000);
    const p = P();
    await ensureExpiredBatch(p.SE5, 'SE5-OLD', -15, 40);
    await setBatchQty(p.SE5, 'SE5-GOOD', 200, 25);
    await asUser(page, 'cashier');
    await syncNow(page);
    await emptyCart(page);
    await tap(page, p.SE5);
    await expect(line(page, p.SE5)).toBeVisible();
    await setQtyRefused(page, p.SE5, 30, /only 25 can be sold/i);
    await setQty(page, p.SE5, 25);
    await expect(page.getByTestId('pos-grand-total')).toContainText(money(withTax(25 * 90)));
    const sale = await cashExact(page);
    expect(sale.total).toContain('2,655.00');
    const o = await posted(await serverOrder(sale), 'O-03');
    expect(o.grandTotal).toBe(2655);
    await newSale(page);
    const b = await onHand(p.SE5.productUuid);
    expect(b['SE5-OLD'], 'expired batch untouched').toBe(40);
    expect((b['SE5-GOOD'] ?? 0), 'good batch drawn down').toBe(0);
    // only expired stock is left: the till refuses it with the expired wording
    await syncNow(page);
    await tap(page, p.SE5);
    await expect(refusal(page).getByText(/stock here is expired/i).first()).toBeVisible();
    await expect(page.getByTestId('pos-cart')).toContainText('Tap a product');
});

async function setQtyRefused(page, p, qty: number, text: RegExp) {
    await line(page, p).getByRole('button', { name: 'Quantity' }).click();
    await page.locator('p-dialog input[type=number]').fill(String(qty));
    await page.getByRole('button', { name: 'OK' }).click();
    await expect(refusal(page).getByText(text).first()).toBeVisible();
    await page.keyboard.press('Escape');
}

// ── O-04 new regular customer ─────────────────────────────────────────────────────────────────────────────────────────
test('O-04 unknown phone: quick-add + sale; next day the same phone is found in any format and the return goes to the same customer', async ({ page }) => {
    test.setTimeout(1_200_000);
    const p = P();
    const phone = `039998${rnd5()}`;
    const name = `E2E SE Newbie ${phone.slice(-5)}`;
    await asUser(page, 'cashier');
    await emptyCart(page);
    await addToCart(page, p.SE2, 1);
    await page.getByTestId('pos-customer').click();
    await page.getByTestId('pos-customer-search').fill(phone);
    await expect(page.getByTestId('pos-customer-add')).toContainText('No customer has');
    await page.getByTestId('pos-customer-new-name').fill(name);
    await page.getByTestId('pos-customer-add-save').click();
    await expect(page.getByTestId('pos-customer')).toContainText(name, { timeout: 90_000 });
    const sale = await cashExact(page);
    expect(sale.total).toContain('35.40');
    const o = await posted(await serverOrder(sale), 'O-04');
    expect(o.customerName).toBe(name);
    expect(o.isWalkIn).toBe(false);
    // back office has the customer with the phone stored
    const found = ok(await call('GET', `pos/customers/by-phone?phone=${phone}`, undefined, await adminTok()), 'by-phone');
    expect(found.name).toBe(name);
    await newSale(page);

    // "next day": a fresh sign-in, same phone in three formats finds the customer with no add prompt
    await lockTo(page, 'admin'); signedAs = 'admin';
    await goTo(page, 'Sell');
    await emptyCart(page);
    for (const q of [phone, `+92${phone.slice(1)}`, `${phone.slice(0, 4)}-${phone.slice(4)}`]) {
        await page.getByTestId('pos-customer').click();
        await page.getByTestId('pos-customer-search').fill(q);
        await expect(page.getByRole('dialog').locator('button', { hasText: name }).first()).toBeVisible({ timeout: 60_000 });
        await expect(page.getByTestId('pos-customer-add')).toHaveCount(0);
        await page.keyboard.press('Escape');
    }
    // return attached to the same customer
    const ret = await returnFromHistory(page, o.orderNumber, p.SE2, 1);
    expect(ret.refund.replace(/[^0-9.]/g, '')).toBe('35.40');
    await page.getByTestId('ret-receipt-new').click();
    await expect.poll(async () => {
        const r = await call('GET', `pos/orders?customerUuid=${o.customerUuid}&pageSize=20`, undefined, await adminTok());
        return (r.body.result?.data ?? []).map((x: any) => `${x.orderType}:${x.customerName}`).sort().join('|');
    }, { timeout: 120_000 }).toBe(`RETURN:${name}|SALE:${name}`);
});

// ── O-05 delivery arrives ─────────────────────────────────────────────────────────────────────────────────────────────
test('O-05 delivery: PO -> GRN with batches -> QC -> approval; the till sells it the same day, FEFO', async ({ page }) => {
    test.setTimeout(1_800_000);
    const t = await adminTok();
    const nm = `SE Deliverex ${rnd5()}`;
    const prod = await createProduct(nm, 150, 100, ['SE Deliveramide', '200 mg', 'Tablet']);
    await asUser(page, 'cashier');
    await syncNow(page);
    await emptyCart(page);
    // never received: refused
    await tap(page, prod);
    await expect(refusal(page).getByText(/is out of stock\./i).first()).toBeVisible();
    await expect(page.getByTestId('pos-cart')).toContainText('Tap a product');

    // purchasing (API): PO with two lines -> approve -> send
    const sup = (ok(await call('GET', 'suppliers?pageSize=10', undefined, t), 'suppliers').data ?? [])[0];
    const po = ok(await call('POST', 'purchase-orders', { supplierId: sup.uuid, supplierName: sup.supplierName, deliveryWarehouseId: s.warehouse.uuid, deliveryWarehouseName: 'Main Warehouse', title: 'SE O-05 delivery', lines: [
        { variantUuid: prod.variantUuid, itemDescription: `${nm} (short dated)`, unitOfMeasure: 'EA', quantity: 20, unitPrice: 100, warehouseId: s.warehouse.uuid, requiresInspection: true },
        { variantUuid: prod.variantUuid, itemDescription: `${nm} (long dated)`, unitOfMeasure: 'EA', quantity: 30, unitPrice: 100, warehouseId: s.warehouse.uuid, requiresInspection: true }] }, t), 'PO');
    ok(await call('POST', `purchase-orders/${po}/submit`, {}, t), 'PO submit');
    ok(await call('POST', `purchase-orders/${po}/approve`, {}, t), 'PO approve');
    ok(await call('POST', `purchase-orders/${po}/send`, {}, t), 'PO send');
    const poDoc = ok(await call('GET', `purchase-orders/${po}`, undefined, t), 'PO get');
    const iso = (n: number) => `${day(n)}T00:00:00`;
    const grn = ok(await call('POST', 'grns', { poUuid: po, warehouseUuid: s.warehouse.uuid, receivedAt: new Date().toISOString(), deliveryNoteNo: 'SE-DN-O5', lines: [
        { poLineUuid: poDoc.lines[0].uuid, qtyReceived: 20, qtyAccepted: 20, qtyRejected: 0, batchNumber: 'O5-NEAR', expiryDate: iso(60) },
        { poLineUuid: poDoc.lines[1].uuid, qtyReceived: 30, qtyAccepted: 30, qtyRejected: 0, batchNumber: 'O5-FAR', expiryDate: iso(500) }] }, t), 'GRN');
    let g = ok(await call('GET', `grns/${grn}`, undefined, t), 'GRN get');
    for (const l of g.lines) ok(await call('PATCH', `grns/${grn}/lines/${l.uuid}`, { variantUuid: l.variantUuid, qtyReceived: l.qtyReceived, qtyAccepted: l.qtyAccepted, qtyRejected: l.qtyRejected, rejectionReason: l.rejectionReason, binUuid: l.binUuid, batchNumber: l.batchNumber, expiryDate: l.expiryDate, unitCost: l.unitCost, qcResult: 'PASS' }, t), 'receiving check');
    ok(await call('POST', `grns/${grn}/submit`, {}, t), 'GRN submit');
    expect(total(await onHand(prod.productUuid)), 'no stock before QC').toBe(0);
    g = ok(await call('GET', `grns/${grn}`, undefined, t), 'GRN get');
    expect(g.status).toBe('PENDING_QC');
    for (const l of g.lines) ok(await call('POST', `grns/${grn}/lines/${l.uuid}/inspect`, { InspectionResult: 'Pass', QtyAccepted: l.qtyReceived, QtyRejected: 0 }, t), 'inspect');
    ok(await call('POST', `grns/${grn}/qc-confirm`, {}, t), 'QC confirm');
    expect(total(await onHand(prod.productUuid)), 'no stock before the manager approves').toBe(0);
    ok(await call('POST', `grns/${grn}/approve`, { qcPassed: true }, t), 'GRN approve');
    const shelf = await onHand(prod.productUuid);
    expect(shelf).toEqual({ 'O5-NEAR': 20, 'O5-FAR': 30 });

    // the till picks it up and sells FEFO
    await syncNow(page);
    let tries = 0;
    await expect(async () => {
        await page.keyboard.press('Escape'); // an Alternatives dialog from a stale-stock attempt would block everything
        if (tries++ > 0) await syncNow(page);
        await tap(page, prod);
        await expect(line(page, prod)).toBeVisible({ timeout: 8000 });
    }).toPass({ timeout: 120_000 });
    await expect(refusal(page).getByText(/expires on/i).first()).toBeVisible();
    await setQty(page, prod, 25);
    await expect(page.getByTestId('pos-grand-total')).toContainText(money(withTax(25 * 150)));
    const sale = await cashExact(page);
    expect(sale.total).toContain('4,425.00');
    const o = await posted(await serverOrder(sale), 'O-05');
    expect(o.grandTotal).toBe(4425);
    const after = await onHand(prod.productUuid);
    expect({ near: after['O5-NEAR'] ?? 0, far: after['O5-FAR'] }, 'FEFO: the short-dated batch goes first').toEqual({ near: 0, far: 25 });
    await newSale(page);
});

// ── O-06 internet drops ───────────────────────────────────────────────────────────────────────────────────────────────
test('O-06 offline selling incl. a near-expiry item, then everything syncs once with no duplicates', async ({ page }) => {
    test.setTimeout(1_800_000);
    const p = P();
    await setBatchQty(p.SE7, 'SE7-NEAR', 20, 20);
    await setBatchQty(p.SE7, 'SE7-FAR', 300, 30);
    await asUser(page, 'cashier');
    await syncNow(page);
    await emptyCart(page);
    const stock0 = await tillStock(p.SE7.variantUuid);
    const se2Before = (await tillStock(p.SE2.variantUuid)).available;
    // lights out
    await page.context().setOffline(true);
    await expect(page.getByTestId('pos-online')).toContainText(/Offline/i, { timeout: 30_000 });
    const sales: any[] = [];
    // A: 5 x near-expiry syrup (warning shown)
    await addToCart(page, p.SE7, 5);
    await expect(refusal(page).getByText(/expires on/i).first()).toBeVisible();
    let sale = await cashExact(page);
    expect(sale.total).toContain(money(withTax(600)));
    await expect(page.getByTestId('receipt-sync')).not.toContainText(/^synced$/i);
    sales.push([sale, 708]);
    await newSale(page);
    // B: another product
    await addToCart(page, p.SE2, 3);
    sale = await cashExact(page);
    sales.push([sale, 106.2]);
    await newSale(page);
    // C: 20 more syrup: 15 left of the near batch + 5 from the far one
    await addToCart(page, p.SE7, 20);
    sale = await cashExact(page);
    sales.push([sale, 2832]);
    await newSale(page);
    // D: offline stock check - 25 are left in total (50 - 25)
    await tap(page, p.SE7);
    await expect(line(page, p.SE7)).toBeVisible();
    await setQtyRefused(page, p.SE7, 26, /only 25 in stock/i);
    await emptyCart(page);
    await expect(page.getByTestId('pos-queue')).toContainText('3 queued');
    // back online
    await page.context().setOffline(false);
    await expect(page.getByTestId('pos-online')).toContainText(/Online/i, { timeout: 60_000 });
    await expect(page.getByTestId('pos-queue')).toHaveCount(0, { timeout: 240_000 });
    for (const [sl, tot] of sales) {
        const o = await posted(await serverOrder(sl), 'O-06 ' + sl.number);
        expect(o.grandTotal).toBe(tot);
        expect(o.isOffline, 'flagged offline').toBe(true);
        const list = ok(await call('GET', `pos/orders?search=${encodeURIComponent(o.orderNumber)}&pageSize=10`, undefined, await adminTok()), 'list');
        expect(list.data.filter((x: any) => x.orderNumber === o.orderNumber), 'no duplicate').toHaveLength(1);
    }
    const b = await onHand(p.SE7.productUuid);
    expect({ near: b['SE7-NEAR'] ?? 0, far: b['SE7-FAR'] }, 'FEFO across the offline sales').toEqual({ near: 0, far: 25 });
    expect((await tillStock(p.SE2.variantUuid)).available).toBe(se2Before - 3);
    expect(stock0.available).toBe(50);
});

// ── O-07 shift change ────────────────────────────────────────────────────────────────────────────────────────────────
test('O-07 cashier 1 locks, cashier 2 signs in on the same shift; each one\'s sales are credited to them', async ({ page }) => {
    test.setTimeout(1_800_000);
    const p = P();
    await asUser(page, 'cashier');
    await emptyCart(page);
    const shiftUuid = (await currentShift()).uuid;
    const mine: any[] = [], theirs: any[] = [];
    await addToCart(page, p.SE2, 1);
    let s1 = await cashExact(page); mine.push([s1, 35.4]); await newSale(page);
    await addToCart(page, p.SE4c, 1);
    s1 = await cashExact(page); mine.push([s1, 47.2]); await newSale(page);
    // hand over: cashier 1 locks, cashier 2 (supervisor login) signs in; the shift is the same one
    await lockTo(page, 'admin'); signedAs = 'admin';
    await goTo(page, 'Sell');
    expect((await currentShift()).uuid).toBe(shiftUuid);
    await addToCart(page, p.SE2, 2);
    let s2 = await cashExact(page); theirs.push([s2, 70.8]); await newSale(page);
    await addToCart(page, p.SE1, 1);
    s2 = await cashTender(page, 200, 82); theirs.push([s2, 118]); await newSale(page);
    await expect(page.getByTestId('pos-queue')).toHaveCount(0, { timeout: 240_000 });
    const names = new Set<string>();
    for (const [sl, tot] of mine) { const o = await serverOrder(sl); expect(o.grandTotal).toBe(tot); names.add(`m:${o.cashierName}`); expect(o.cashierName).toMatch(/cashier/i); }
    for (const [sl, tot] of theirs) { const o = await serverOrder(sl); expect(o.grandTotal).toBe(tot); expect(o.cashierName).not.toMatch(/E2E Cashier/i); names.add(`t:${o.cashierName}`); }
    const sum = await shiftSummary(shiftUuid);
    console.log('O-07 byCashier', JSON.stringify(sum.byCashier.map((c: any) => ({ n: c.userName, cash: c.cashSales, orders: c.orderCount }))));
    const cashier1 = sum.byCashier.filter((c: any) => /cashier/i.test(c.userName));
    const cashier2 = sum.byCashier.filter((c: any) => !/cashier/i.test(c.userName));
    // the shift is shared with earlier tests, so absolute per-cashier totals are only a floor; order-level credit was asserted above
    expect.soft(cashier2.reduce((a: number, c: any) => a + c.cashSales, 0), 'supervisor sales credited').toBeGreaterThanOrEqual(188.8);
    // APP FINDING SE-1: an order made while the till held an offline-style PIN session has sessionUuid=null and is missing from byCashier (shift totals still include it)
    expect.soft(cashier1.reduce((a: number, c: any) => a + c.cashSales, 0), 'byCashier credits cashier 1 sales at all (SE-1)').toBeGreaterThanOrEqual(82.6);
});

// ── O-08 month-end expiry clean-out ───────────────────────────────────────────────────────────────────────────────────
test('O-08 month-end: expiry report lists the expired batch, a write-off clears it, the till shows no expired stock', async ({ page }) => {
    test.setTimeout(1_800_000);
    const p = P();
    await ensureExpiredBatch(p.SE8, 'SE8-OLD', -5, 12);
    await setBatchQty(p.SE8, 'SE8-GOOD', 300, 20);
    const t = await adminTok();
    const report = async () => (ok(await call('GET', 'pharmacy/expiry-stock?days=0', undefined, t), 'expiry report').rows as any[]).filter(r => /^SE /.test(r.productName));
    const rows = await report();
    const old = rows.find(r => r.batchNumber === 'SE8-OLD');
    expect(old, 'expired SE8 batch is in the report').toBeTruthy();
    expect(old.quantity).toBe(12);
    expect(old.daysLeft).toBeLessThan(0);
    expect(old.value).toBe(r2(12 * 40)); // unit cost the batch was received at
    expect(rows.find(r => r.batchNumber === 'SE8-GOOD'), 'good batch is not in the expired report').toBeFalsy();

    // till: the partly expired medicine shows an expired figure and caps at what is sellable
    await asUser(page, 'cashier');
    await syncNow(page);
    await emptyCart(page);
    await tap(page, p.SE8);
    await expect(line(page, p.SE8)).toBeVisible();
    await setQtyRefused(page, p.SE8, 21, /only 20 can be sold/i);
    await emptyCart(page);

    // write off the expired batch (stock adjustment on that batch)
    const res = ok(await call('POST', 'stock-adjustments', { variantId: p.SE8.variantId, warehouseId: s.warehouse.id, adjType: 'DECREASE', reason: 'Expired - month-end write-off', qtyAdjusted: -12, unitCost: 40, batchNumber: 'SE8-OLD' }, t), 'write-off');
    if (res.status === 'PENDING_APPROVAL') ok(await call('POST', `stock-adjustments/${res.uuid}/approve`, undefined, t), 'approve write-off');
    expect(await onHand(p.SE8.productUuid)).toMatchObject({ 'SE8-GOOD': 20 });
    expect((await onHand(p.SE8.productUuid))['SE8-OLD'] ?? 0).toBe(0);
    expect((await report()).filter(r => r.productName === p.SE8.name), 'report empty for SE8').toHaveLength(0);

    // the till after a sync: no expired badge, the wording of a plain stock limit
    await syncNow(page);
    await page.getByPlaceholder(/Search name, SKU/).fill(p.SE8.name);
    await expect(page.getByTestId(`pos-tile-${p.SE8.sku}`)).toBeVisible();
    await expect(page.getByTestId(`pos-tile-${p.SE8.sku}`).getByTestId('pos-expired')).toHaveCount(0);
    await page.getByTestId(`pos-tile-${p.SE8.sku}`).click();
    await expect(line(page, p.SE8)).toBeVisible();
    await setQtyRefused(page, p.SE8, 21, /only 20 in stock/i);
    await emptyCart(page);
    // leave the till tidy: close the shift opened for the day (supervisor)
    await lockTo(page, 'admin'); signedAs = 'admin';
    await expect(page.getByTestId('pos-queue')).toHaveCount(0, { timeout: 240_000 });
    await goTo(page, 'Shift');
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    const exp = (await page.getByTestId('close-expected').innerText()).replace(/[^0-9.]/g, '');
    await page.getByTestId('close-count').fill(exp);
    await page.getByTestId('close-submit').click();
    await expect(page.getByTestId('close-result')).toContainText(/Reconciled/i, { timeout: 120_000 });
    await page.getByTestId('close-done').click();
    signedAs = null;
});
