import { test, expect } from '@playwright/test';
import { cachedProduct, call, doReturn, getOrder, makeProduct, openShift, pcall, sell, shiftSummary, terminalUuid, ok } from './rt';

test.setTimeout(900_000);

test('J-14 void after the shift is closed is blocked; a return after close needs an open shift', async () => {
    test.setTimeout(900_000);
    const P = await cachedProduct('P', () => makeProduct('Paracetamol', 100, [['FAR', 400, 3000], ['NEAR', 30, 1000]]));
    const shiftUuid = await openShift();
    const so = await sell([{ p: P, qty: 1 }]);
    const sc = await pcall('admin', 'PATCH', `pos/shifts/${shiftUuid}/start-close`, {});
    expect(sc.status, JSON.stringify(sc.body)).toBe(200);
    const sum = await shiftSummary(shiftUuid);
    const cl = await pcall('admin', 'PATCH', `pos/shifts/${shiftUuid}/close`, { actualCashClosing: sum.expectedCashClosing });
    expect(cl.status, JSON.stringify(cl.body)).toBe(200);
    // void on the closed shift
    const v = await pcall('admin', 'PATCH', `pos/orders/${so.uuid}/void`, { reason: 'late void' });
    expect(v.status).toBe(400);
    expect(JSON.stringify(v.body)).toMatch(/within the same shift/i);
    expect((await getOrder(so.uuid)).status).toBe('COMPLETED');
    // return on a terminal with no open shift
    const rs = ok(await pcall('admin', 'GET', 'pos/return-reasons'), 'reasons') as any[];
    const r = await pcall('admin', 'POST', `pos/orders/${so.uuid}/return`, { localId: 'rtr-closed-' + Date.now(), terminalUuid, shiftUuid, reasonUuid: rs[0].uuid, refundMethod: 'CASH', lines: [{ originalLineUuid: so.order.lines[0].uuid, quantity: 1 }] });
    console.log('return with no open shift ->', r.status, JSON.stringify(r.body).slice(0, 200));
    expect(r.status).toBe(400);
    expect(JSON.stringify(r.body)).toMatch(/shift is not open|Open a shift/i);
    // reopen the shift and the return then works (receipt from a closed shift)
    await openShift();
    const r2 = await doReturn(so.uuid, [{ lineUuid: so.order.lines[0].uuid, qty: 1 }]);
    expect(r2.status, JSON.stringify(r2.body)).toBe(200);
});
