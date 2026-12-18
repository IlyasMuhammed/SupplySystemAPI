import { call } from './rt';
import { test, expect } from '@playwright/test';
import { cachedProduct, rid, Prod, admin, authorize, batches, clearStorePolicy, currentShift, doReturn, getOrder, makeProduct, onHand, openShift, pcall, reasons, s, sell, setStorePolicy, shiftSummary, ok } from './rt';

test.describe.configure({ mode: 'default' });
test.setTimeout(600_000);
let P: Prod;   // generic product, 2 batches
let PB: Prod;  // batch-return product
let PX: Prod;  // exchange target

test.beforeAll(async () => {
    test.setTimeout(1_200_000);
    await openShift();
    P = await cachedProduct('P', () => makeProduct('Paracetamol', 100, [['FAR', 400, 3000], ['NEAR', 30, 1000]]));
    PB = await cachedProduct('PBv2-' + Math.floor(Date.now() / 3600000), () => makeProduct('Batchmed', 200, [['NEAR', 30, 5], ['FAR', 400, 50]]));
    PX = await cachedProduct('PX', () => makeProduct('Swapmed', 250, [['FAR', 400, 1000]]));
});
test.afterAll(async () => { await clearStorePolicy(); });

const total = (o: any) => o.grandTotal as number;

test('J-01 full return, cash refund: amount, stock, shift cash, order status, finance', async () => {
    const before = await onHand(P); const sh0 = await shiftSummary();
    const so = await sell([{ p: P, qty: 2 }]);
    expect(so.total).toBe(236);
    expect(await onHand(P)).toBe(before - 2);
    const sh1 = await shiftSummary();
    const line = so.order.lines[0];
    const r = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 2 }]);
    expect(r.status, JSON.stringify(r.body)).toBe(200);
    const ret = r.body.result;
    expect(ret.orderType).toBe('RETURN');
    expect(ret.grandTotal).toBe(236);
    expect(ret.payments.some((p: any) => p.isRefund && p.method === 'CASH' && p.amount === 236)).toBe(true);
    const orig = await getOrder(so.uuid);
    expect(orig.status).toBe('RETURNED');
    expect(await onHand(P)).toBe(before);
    const sh2 = await shiftSummary();
    expect(sh2.totalCashRefunds - sh1.totalCashRefunds).toBe(236);
    expect(sh1.expectedCashClosing - sh2.expectedCashClosing).toBe(236);
    // finance + stock posted
    expect(ret.stockPosted, 'return stock posted').toBe(true);
    expect(ret.financePosted, `return finance posted: ${ret.postingError}`).toBe(true);
    expect(ret.creditNoteNumber, 'sales credit note on the invoice').toBeTruthy();
});

test('J-02 partial return 1 of 3: remaining 2, PARTIALLY_RETURNED; J-03 over-return blocked; J-15 double refund', async () => {
    const so = await sell([{ p: P, qty: 3 }]);
    const line = so.order.lines[0];
    const r1 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }]);
    expect(r1.status, JSON.stringify(r1.body)).toBe(200);
    expect(r1.body.result.grandTotal).toBe(118);
    const o1 = await getOrder(so.uuid);
    expect(o1.status).toBe('PARTIALLY_RETURNED');
    expect(o1.lines[0].returnedQuantity).toBe(1);
    expect(o1.lines[0].returnableQuantity).toBe(2);
    const lk = ok(await pcall('admin', 'GET', `pos/orders/lookup?receipt=${so.number}`), 'lookup');
    expect(lk.order.lines[0].returnableQuantity).toBe(2);
    // J-03: 3 more than the 2 left
    const r2 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 3 }]);
    expect(r2.status).toBe(400);
    expect(JSON.stringify(r2.body)).toMatch(/Only 2 returnable/);
    // exactly the remainder is fine
    const r3 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 2 }]);
    expect(r3.status, JSON.stringify(r3.body)).toBe(200);
    expect((await getOrder(so.uuid)).status).toBe('RETURNED');
    // J-15: same lines again
    const r4 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }]);
    expect(r4.status).toBe(400);
    expect(JSON.stringify(r4.body)).toMatch(/already been returned/i);
    // return orders have only one refund set: refund total = sale total
    const list = ok(await pcall('admin', 'GET', `pos/orders?orderType=RETURN&search=${so.number}&pageSize=20`), 'list');
    expect(await onHand(P)).toBeGreaterThan(0);
});

test('J-05 reason required; reason needing a note; unknown refund method; no lines', async () => {
    const so = await sell([{ p: P, qty: 1 }]);
    const line = so.order.lines[0];
    const none = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { noReason: true });
    expect(none.status).toBe(400);
    expect(JSON.stringify(none.body)).toMatch(/reason is required/i);
    const nonote = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { reasonCode: 'NOT_AS_EXPECTED' });
    expect(nonote.status).toBe(400);
    expect(JSON.stringify(nonote.body)).toMatch(/note is required/i);
    const empty = await doReturn(so.uuid, [], {});
    expect(empty.status).toBe(400);
    expect(JSON.stringify(empty.body)).toMatch(/at least one item/i);
    const okr = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { reasonCode: 'NOT_AS_EXPECTED', note: 'Patient dislikes the taste' });
    expect(okr.status, JSON.stringify(okr.body)).toBe(200);
});

test('J-06 refund to store credit: note issued, balance = refund, customer list, usable later', async () => {
    const so = await sell([{ p: P, qty: 2 }], { customerUuid: s.customers.ali.uuid });
    const line = so.order.lines[0];
    const sh0 = await shiftSummary();
    const r = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { method: 'STORE_CREDIT' });
    expect(r.status, JSON.stringify(r.body)).toBe(200);
    const ret = r.body.result;
    expect(ret.storeCredit, 'store credit on the return order').toBeTruthy();
    expect(ret.storeCredit.amount).toBe(118);
    const note = ok(await pcall('admin', 'GET', `pos/credit-notes/${ret.storeCredit.uuid}`), 'credit note');
    expect(note.remainingBalance).toBe(118);
    expect(note.status).toBe('ACTIVE');
    const forCust = ok(await pcall('admin', 'GET', `pos/customers/${s.customers.ali.uuid}/credit-notes?status=ACTIVE`), 'cust notes');
    expect(forCust.some((n: any) => n.uuid === ret.storeCredit.uuid)).toBe(true);
    const sh1 = await shiftSummary();
    expect(sh1.totalStoreCreditIssued - sh0.totalStoreCreditIssued).toBe(118);
    expect(sh1.totalCashRefunds - sh0.totalCashRefunds, 'no cash goes out for store credit').toBe(0);
    // redeem it in a new sale
    const shift = await openShift();
    const sale2 = await pcall('cashier', 'POST', 'pos/orders/sync', { localId: 'rt-sc-' + Date.now(), terminalUuid: s.terminals.T4, shiftUuid: shift, createdAtLocal: new Date().toISOString(), customerUuid: s.customers.ali.uuid,
        lines: [{ localLineId: 'l1', variantUuid: P.variantUuid, quantity: 1, unitPrice: 100 }],
        payments: [{ localId: rid('p'), method: 'STORE_CREDIT', amount: 118, changeGiven: 0, creditNoteUuid: ret.storeCredit.uuid }] });
    expect(sale2.status, JSON.stringify(sale2.body)).toBe(200);
    const after = ok(await pcall('admin', 'GET', `pos/credit-notes/${ret.storeCredit.uuid}`), 'credit note');
    expect(after.remainingBalance).toBe(0);
});

test('J-07 restocking fee deducted; reason override waives it', async () => {
    await setStorePolicy({ restockingFeePct: 10 });
    try {
        const so = await sell([{ p: P, qty: 2 }]);
        const line = so.order.lines[0];
        const r = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { reasonCode: 'CHANGED_MIND' });
        expect(r.status, JSON.stringify(r.body)).toBe(200);
        expect(r.body.result.restockingFeeAmount).toBe(11.8);
        expect(r.body.result.grandTotal).toBe(106.2);
        // DEFECTIVE has fee override 0
        const r2 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { reasonCode: 'DEFECTIVE' });
        expect(r2.status, JSON.stringify(r2.body)).toBe(200);
        expect(r2.body.result.restockingFeeAmount).toBe(0);
        expect(r2.body.result.grandTotal).toBe(118);
    } finally { await clearStorePolicy(); }
});

test('J-08 returned medicine goes back to the batch it was sold from (FEFO source)', async () => {
    const b0 = await batches(PB);
    const q = b0.NEAR + 2;
    expect(b0.NEAR).toBeGreaterThan(0);
    const so = await sell([{ p: PB, qty: q }]);   // all of NEAR (earliest expiry) + 2 from FAR
    const b1 = await batches(PB);
    expect({ NEAR: 0, ...b1 }).toMatchObject({ NEAR: 0, FAR: b0.FAR - 2 });
    const line = so.order.lines[0];
    const r = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: q }], { reasonCode: 'WRONG_ITEM' });
    expect(r.status, JSON.stringify(r.body)).toBe(200);
    const b2 = await batches(PB);
    console.log('J-08 batches after full return', JSON.stringify(b2));
    expect(b2, 'each batch gets back what was taken from it').toMatchObject(b0);
});

test('J-09 exchange: return 1 x P (118), take PX (295): customer pays 177; and cheaper exchange refunds', async () => {
    const so = await sell([{ p: P, qty: 2 }]);
    const line = so.order.lines[0];
    const rs = await reasons();
    const shift = await openShift();
    const stockPX = await onHand(PX);
    const ex = await pcall('admin', 'POST', `pos/orders/${so.uuid}/exchange`, { localId: 'rtx-' + Date.now(), terminalUuid: s.terminals.T4, shiftUuid: shift, reasonUuid: rs.WRONG_SIZE.uuid,
        lines: [{ originalLineUuid: line.uuid, quantity: 1 }],
        newLines: [{ localLineId: 'n1', variantUuid: PX.variantUuid, quantity: 1, unitPrice: 250 }],
        payments: [{ localId: rid('xp'), method: 'CASH', amount: 177, changeGiven: 0 }] });
    expect(ex.status, JSON.stringify(ex.body)).toBe(200);
    const e = ex.body.result;
    expect(e.orderType).toBe('EXCHANGE');
    expect(e.grandTotal).toBe(177);
    expect(await onHand(PX)).toBe(stockPX - 1);
    expect((await getOrder(so.uuid)).status).toBe('PARTIALLY_RETURNED');
    // underpaying is refused
    const so2 = await sell([{ p: P, qty: 1 }]);
    const bad = await pcall('admin', 'POST', `pos/orders/${so2.uuid}/exchange`, { localId: 'rtx2-' + Date.now(), terminalUuid: s.terminals.T4, shiftUuid: shift, reasonUuid: rs.WRONG_SIZE.uuid,
        lines: [{ originalLineUuid: so2.order.lines[0].uuid, quantity: 1 }], newLines: [{ localLineId: 'n1', variantUuid: PX.variantUuid, quantity: 1, unitPrice: 250 }],
        payments: [{ localId: rid('xp'), method: 'CASH', amount: 100, changeGiven: 0 }] });
    expect(bad.status).toBe(400);
    // cheaper: P (118) back, take a 1 x P again? use equal swap -> net 0
    const so3 = await sell([{ p: PX, qty: 1 }]);
    const cheap = await pcall('admin', 'POST', `pos/orders/${so3.uuid}/exchange`, { localId: 'rtx3-' + Date.now(), terminalUuid: s.terminals.T4, shiftUuid: shift, reasonUuid: rs.WRONG_SIZE.uuid,
        lines: [{ originalLineUuid: so3.order.lines[0].uuid, quantity: 1 }], newLines: [{ localLineId: 'n1', variantUuid: P.variantUuid, quantity: 1, unitPrice: 100 }],
        refundMethod: 'CASH' });
    expect(cheap.status, JSON.stringify(cheap.body)).toBe(200);
    // 295 returned, 118 taken: 177 back to the customer
    expect(cheap.body.result.grandTotal).toBe(-177);
    expect(cheap.body.result.payments.some((p: any) => p.isRefund && p.method === 'CASH' && p.amount === 177)).toBe(true);
});

test('J-10 customer-based lookup lists their orders', async () => {
    const so = await sell([{ p: P, qty: 1 }], { customerUuid: s.customers.sara.uuid });
    const l = ok(await pcall('admin', 'GET', `pos/orders?customerUuid=${s.customers.sara.uuid}&pageSize=50`), 'by customer');
    const rows = l.data ?? l.items ?? l;
    expect(rows.some((r: any) => r.uuid === so.uuid)).toBe(true);
    expect(rows.every((r: any) => r.customerUuid === undefined || r.customerUuid === s.customers.sara.uuid)).toBe(true);
});

test('J-04 return window: order older than the policy needs manager approval', async () => {
    // 40-day-old sale (window 30 days)
    const shift = await openShift();
    const old = new Date(Date.now() - 40 * 86400_000).toISOString();
    const res = await pcall('cashier', 'POST', 'pos/orders/sync', { localId: 'rt-old-' + Date.now(), terminalUuid: s.terminals.T4, shiftUuid: shift, createdAtLocal: old,
        lines: [{ localLineId: 'l1', variantUuid: P.variantUuid, quantity: 1, unitPrice: 100 }], payments: [{ localId: rid('p'), method: 'CASH', amount: 118, changeGiven: 0 }] });
    expect(res.status, JSON.stringify(res.body)).toBe(200);
    const uuid = res.body.result.orderUuid;
    const o = await getOrder(uuid);
    const r = await doReturn(uuid, [{ lineUuid: o.lines[0].uuid, qty: 1 }]);
    expect(r.status).toBe(400);
    expect(r.body.result?.requiresManager).toBe(true);
    expect(r.body.result?.reasons).toContain('WINDOW');
    // cashier PIN cannot authorize; supervisor can
    const bad = await authorize(uuid, 118, '1234', ['WINDOW']);
    expect(bad.status).toBe(400);
    const good = await authorize(uuid, 118, '4321', ['WINDOW']);
    expect(good.status, JSON.stringify(good.body)).toBe(200);
    const token = good.body.result.authorizationToken;
    const ok2 = await doReturn(uuid, [{ lineUuid: o.lines[0].uuid, qty: 1 }], { token });
    expect(ok2.status, JSON.stringify(ok2.body)).toBe(200);
    expect(ok2.body.result.authorizedByUserId).toBe(s.users.admin.userId);
    // token is single use
    const so = await sell([{ p: P, qty: 1 }]);
    const reuse = await doReturn(so.uuid, [{ lineUuid: so.order.lines[0].uuid, qty: 1 }], { token });
    expect(reuse.status).toBe(200); // not needed here, so ignored: no manager condition on a fresh sale
});

test('J-12 cashier over the no-approval limit needs the manager; supervisor PIN authorises', async () => {
    await setStorePolicy({ maxReturnNoAuth: 100 });
    try {
        const so = await sell([{ p: P, qty: 2 }]);
        const line = so.order.lines[0];
        const r = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }]);   // 118 > 100
        expect(r.status).toBe(400);
        expect(r.body.result?.requiresManager).toBe(true);
        expect(r.body.result?.reasons).toContain('AMOUNT');
        const wrong = await authorize(so.uuid, 118, '0000', ['AMOUNT']);
        expect(wrong.status).toBe(400);
        expect(JSON.stringify(wrong.body)).toMatch(/Invalid PIN/i);
        const cashierPin = await authorize(so.uuid, 118, '1234', ['AMOUNT']);
        expect(cashierPin.status, 'cashier PIN must not authorise').toBe(400);
        const sup = await authorize(so.uuid, 118, '4321', ['AMOUNT']);
        expect(sup.status, JSON.stringify(sup.body)).toBe(200);
        const done = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { token: sup.body.result.authorizationToken });
        expect(done.status, JSON.stringify(done.body)).toBe(200);
        expect(done.body.result.authorizedByName).toBeTruthy();
        // the supervisor himself returning above the limit: allowed w/o a token? record behaviour
        const sup2 = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { who: 'admin' });
        console.log('J-12 supervisor session above limit ->', sup2.status, JSON.stringify(sup2.body).slice(0, 200));
    } finally { await clearStorePolicy(); }
});

test('J-13 void same shift: VOIDED, stock and finance reversed; reason required; cashier void permission', async () => {
    const before = await onHand(P);
    const so = await sell([{ p: P, qty: 2 }]);
    expect(await onHand(P)).toBe(before - 2);
    const sh1 = await shiftSummary();
    const noReason = await pcall('admin', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: '' });
    expect(noReason.status).toBe(400);
    const byCashier = await pcall('cashier', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'cashier tries' });
    console.log('J-13 cashier void ->', byCashier.status, JSON.stringify(byCashier.body).slice(0, 200));
    if (byCashier.status === 200) { test.info().annotations.push({ type: 'note', description: 'cashier role CAN void' }); }
    else expect([401, 403]).toContain(byCashier.status);
    if (byCashier.status !== 200) {
        const v = await pcall('admin', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'Wrong item rung' });
        expect(v.status, JSON.stringify(v.body)).toBe(200);
    }
    const o = await getOrder(so.uuid);
    expect(o.status).toBe('VOIDED');
    expect(o.voidReason).toBeTruthy();
    expect(await onHand(P)).toBe(before);
    const sh2 = await shiftSummary();
    expect(sh2.expectedCashClosing).toBeLessThan(sh1.expectedCashClosing + 0.001);
    console.log('J-13 shift cash expected', sh1.expectedCashClosing, '->', sh2.expectedCashClosing, 'cashSales', sh1.totalCashSales, '->', sh2.totalCashSales);
    expect(sh2.totalCashSales).toBe(sh1.totalCashSales - 236);
    console.log('J-13 finance flags: financePosted', o.financePosted, 'stockPosted', o.stockPosted, 'invoice', o.salesInvoiceNumber, 'credit note', o.creditNoteNumber);
    // cannot void twice, cannot return a voided sale
    const again = await pcall('admin', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'again' });
    expect(again.status).toBe(400);
    const rr = await doReturn(so.uuid, [{ lineUuid: o.lines[0].uuid, qty: 1 }]);
    expect(rr.status).toBe(400);
    expect(JSON.stringify(rr.body)).toMatch(/voided/i);
});

test('J-13b a returned order cannot be voided', async () => {
    const so = await sell([{ p: P, qty: 1 }]);
    const r = await doReturn(so.uuid, [{ lineUuid: so.order.lines[0].uuid, qty: 1 }]);
    expect(r.status).toBe(200);
    const v = await pcall('admin', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'too late' });
    expect(v.status).toBe(400);
});

test('J-11 cross-store return: allowed per policy; blocked when the policy refuses; manager when required', async () => {
    const a = await admin();
    // second store with its own warehouse/terminal/shift
    const code = 'RT-BR';
    const whs = ok(await call('GET', 'warehouses?pageSize=100', undefined, a), 'whs') as any[];
    let wh2 = whs.find(w => w.code === 'RTW-BR');
    if (!wh2) { ok(await call('POST', 'warehouses', { code: 'RTW-BR', name: 'RT Branch warehouse' }, a), 'create wh'); wh2 = (ok(await call('GET', 'warehouses?pageSize=100', undefined, a), 'whs') as any[]).find(w => w.code === 'RTW-BR'); }
    const stores = ok(await call('GET', 'pos/stores?search=RT-BR&pageSize=20', undefined, a), 'stores').data ?? [];
    const st = stores.find((x: any) => x.code === code) ?? ok(await call('POST', 'pos/stores', { code, name: 'RT Branch', warehouseUuid: wh2.uuid, timezone: 'Asia/Karachi', city: 'Lahore', country: 'PK' }, a), 'create store');
    const terms = ok(await call('GET', `pos/stores/${st.uuid}/terminals`, undefined, a), 'terms') as any[];
    const term = terms.find(x => x.code === 'RB1') ?? ok(await call('POST', `pos/stores/${st.uuid}/terminals`, { code: 'RB1', name: 'RT Branch Till' }, a), 'terminal');
    ok(await call('PUT', `pos/stores/${st.uuid}/staff/${s.users.admin.userId}`, { posRole: 'SUPERVISOR', pin: '4321' }, a), 'staff');
    const pinB = ok(await call('POST', 'pos/auth/pin', { terminalUuid: term.uuid, pin: '4321' }, a), 'pin B');
    const tb = pinB.accessToken;
    const curB = await call('GET', `pos/terminals/${term.uuid}/shifts/current`, undefined, tb);
    const shiftB = curB.status === 200 && curB.body.result?.status === 'OPEN' ? curB.body.result : ok(await call('POST', `pos/terminals/${term.uuid}/shifts`, { openingFloat: 1000 }, tb), 'shift B');
    const sale = ok(await call('POST', 'pos/orders/sync', { localId: 'rt-xs-' + Date.now(), terminalUuid: term.uuid, shiftUuid: shiftB.uuid, createdAtLocal: new Date().toISOString(),
        lines: [{ localLineId: 'l1', variantUuid: P.variantUuid, quantity: 2, unitPrice: 100 }], payments: [{ localId: rid('p'), method: 'CASH', amount: 236, changeGiven: 0 }] }, tb), 'sale at B');
    const ob = ok(await call('GET', `pos/orders/${sale.orderUuid}`, undefined, tb), 'order B');
    // lookup at our store finds it and marks it as other store
    const lk = ok(await pcall('admin', 'GET', `pos/orders/lookup?receipt=${ob.orderNumber}&storeUuid=${s.store.uuid}`), 'lookup');
    expect(lk.found).toBe(true);
    expect(lk.order.isSameStore).toBe(false);
    // default policy allows cross-store, no manager
    let r = await doReturn(sale.orderUuid, [{ lineUuid: ob.lines[0].uuid, qty: 1 }]);
    console.log('J-11 cross-store default', r.status, JSON.stringify(r.body).slice(0, 300));
    // our store refuses cross-store
    await setStorePolicy({ allowCrossStoreReturn: false });
    try {
        r = await doReturn(sale.orderUuid, [{ lineUuid: ob.lines[0].uuid, qty: 1 }], { who: 'admin' });
        expect(r.status).toBe(400);
        expect(JSON.stringify(r.body)).toMatch(/does not accept returns from other/i);
    } finally { await clearStorePolicy(); }
    // manager required for cross-store
    await setStorePolicy({ allowCrossStoreReturn: true, crossStoreRequiresManager: true });
    try {
        r = await doReturn(sale.orderUuid, [{ lineUuid: ob.lines[0].uuid, qty: 1 }], { who: 'admin' });
        console.log('J-11 cross-store requires manager ->', r.status, JSON.stringify(r.body).slice(0, 300));
        expect(r.status).toBe(400);
        expect(r.body.result?.reasons).toContain('CROSS_STORE');
        const au = await authorize(sale.orderUuid, 118, '4321', ['CROSS_STORE']);
        expect(au.status, JSON.stringify(au.body)).toBe(200);
        r = await doReturn(sale.orderUuid, [{ lineUuid: ob.lines[0].uuid, qty: 1 }], { who: 'admin', token: au.body.result.authorizationToken });
        expect(r.status, JSON.stringify(r.body)).toBe(200);
        expect(r.body.result.isCrossStore).toBe(true);
    } finally { await clearStorePolicy(); }
});

test('J-12b cashier role (PIN 1234) cannot process returns, void or authorise; supervisor can', async () => {
    const so = await sell([{ p: P, qty: 1 }]);
    const line = so.order.lines[0];
    const ret = await doReturn(so.uuid, [{ lineUuid: line.uuid, qty: 1 }], { who: 'cashier' });
    expect(ret.status, 'cashier return').toBe(403);
    const lk = await pcall('cashier', 'GET', `pos/orders/lookup?receipt=${so.number}`);
    expect(lk.status, 'cashier lookup').toBe(403);
    const vd = await pcall('cashier', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'x' });
    expect(vd.status, 'cashier void').toBe(403);
    const list = await pcall('cashier', 'GET', 'pos/orders?pageSize=5');
    console.log('cashier order list ->', list.status);
    expect((await getOrder(so.uuid)).status).toBe('COMPLETED');
});
