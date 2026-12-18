import { call, login } from '../api';
import { bo, PW, day } from './portal';

const cache: Record<string, string> = {};
export async function tok(who: 'admin' | 'proc' | 'inv' | 'wh' | 'norole'): Promise<string> {
    const email = { admin: 'admin@e2epharmacy.test', proc: 'bo-proc@e2epharmacy.test', inv: 'bo-inv@e2epharmacy.test', wh: 'bo-wh@e2epharmacy.test', norole: 'norole@e2epharmacy.test' }[who];
    return (cache[who] ??= await login(email, PW));
}
export const as = async (who: Parameters<typeof tok>[0], m: string, p: string, b?: unknown) => call(m, p, b, await tok(who));
export const okr = (r: { status: number; body: any }, what: string) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result; };

export async function batches(pKey: string, whKey: 'wh1' | 'wh2' = 'wh1'): Promise<{ batchNumber: string; expiryDate: string | null; quantity: number }[]> {
    const d = bo();
    const r = await as('admin', 'GET', `pharmacy/batches?productUuid=${d.products[pKey].productUuid}&warehouseUuid=${d[whKey].uuid}`);
    return r.body?.result?.batches ?? [];
}
export const qtyOf = async (pKey: string, batch: string, wh: 'wh1' | 'wh2' = 'wh1') => (await batches(pKey, wh)).find(b => b.batchNumber === batch)?.quantity ?? 0;

/** PO via API -> submit -> approve (procurement manager) -> send. Returns {po, lines}. */
export async function approvedPo(lines: { pKey: string; qty: number; price: number }[], wh: 'wh1' | 'wh2' = 'wh1') {
    const d = bo();
    const po = okr(await as('admin', 'POST', 'purchase-orders', { supplierId: d.supplier.uuid, supplierName: d.supplier.name, deliveryWarehouseId: d[wh].uuid, title: 'BO api PO',
        lines: lines.map(l => ({ variantUuid: d.products[l.pKey].variantUuid, itemDescription: d.products[l.pKey].name, unitOfMeasure: 'EA', quantity: l.qty, unitPrice: l.price, warehouseId: d[wh].uuid, requiresInspection: true })) }), 'po create');
    okr(await as('admin', 'POST', `purchase-orders/${po}/submit`), 'po submit');
    okr(await as('proc', 'POST', `purchase-orders/${po}/approve`), 'po approve');
    okr(await as('admin', 'POST', `purchase-orders/${po}/send`, { supplierContactMobile: '0300000000' }), 'po send');
    const g = okr(await as('admin', 'GET', `purchase-orders/${po}`), 'po get');
    return { po: po as string, poLines: g.lines as any[] };
}
export async function createGrn(po: string, whKey: 'wh1' | 'wh2', lines: { poLineUuid: string; qty: number; batch?: string; expiry?: string }[]) {
    const d = bo();
    const r = await as('admin', 'POST', 'grns', { poUuid: po, warehouseUuid: d[whKey].uuid, receivedAt: new Date().toISOString(), receivedDate: new Date().toISOString(), deliveryNoteNo: 'DN-BO',
        lines: lines.map(l => ({ poLineUuid: l.poLineUuid, qtyReceived: l.qty, qtyAccepted: l.qty, qtyRejected: 0, batchNumber: l.batch, expiryDate: l.expiry })) });
    return r;
}
/** line PATCH (qc PASS) -> submit as admin. */
export async function readyGrn(grn: string, pKey: string, line: { uuid: string; qty: number; batch: string; expiry: string; cost?: number }) {
    const d = bo();
    okr(await as('admin', 'PATCH', `grns/${grn}/lines/${line.uuid}`, { variantUuid: d.products[pKey].variantUuid, qtyReceived: line.qty, qtyAccepted: line.qty, qtyRejected: 0, batchNumber: line.batch, expiryDate: line.expiry, unitCost: line.cost ?? 10, qcResult: 'PASS' }), 'grn line');
}
export const submitGrn = async (grn: string) => okr(await as('admin', 'POST', `grns/${grn}/submit`), 'grn submit');
export { day };

/** Till view of stock (what the till syncs): pos/sync/stock with a PIN token for terminal T7. */
export async function tillStock(): Promise<any[]> {
    const s = JSON.parse((await import('node:fs')).readFileSync(require('node:path').resolve(__dirname, '..', '..', 'seed.json'), 'utf8'));
    const term = s.terminals.T7;
    const t = await tok('admin');
    const pin = await call('POST', 'pos/auth/pin', { terminalUuid: term, pin: '2469' }, t);
    const pt = pin.body?.result?.accessToken;
    const r = await call('GET', `pos/sync/stock?terminalUuid=${term}`, undefined, pt);
    return r.body?.result?.items ?? [];
}
/** stock adjustment via API (INCREASE with batch = opening stock); auto-approves when pending. */
export async function adjust(pKey: string, whKey: 'wh1' | 'wh2', qty: number, batch: string, expiry: string, type = 'INCREASE') {
    const d = bo();
    const r = okr(await as('admin', 'POST', 'stock-adjustments', { variantId: d.products[pKey].variantId, warehouseId: d[whKey].id, adjType: type, reason: 'Opening stock', qtyAdjusted: qty, unitCost: 10, batchNumber: batch, expiryDate: expiry }), 'adjust');
    if (r.status === 'PENDING_APPROVAL') okr(await as('admin', 'POST', `stock-adjustments/${r.uuid}/approve`), 'approve');
    return r;
}

/** Opens a shift on T7 through the API as the supervisor (a cashier cannot open one), so the till session of the cashier is untouched. */
export async function ensureShiftT7(): Promise<void> {
    const s = JSON.parse((await import('node:fs')).readFileSync(require('node:path').resolve(__dirname, '..', '..', 'seed.json'), 'utf8'));
    const term = s.terminals.T7;
    const t = await tok('admin');
    const pin = await call('POST', 'pos/auth/pin', { terminalUuid: term, pin: '4321' }, t);
    const pt = pin.body?.result?.accessToken;
    const cur = await call('GET', `pos/terminals/${term}/shifts/current`, undefined, pt);
    if (cur.status === 200 && cur.body?.result?.status === 'OPEN') return;
    const r = await call('POST', `pos/terminals/${term}/shifts`, { openingFloat: 5000, varianceThreshold: 0 }, pt);
    if (r.status >= 300) throw new Error('open shift: ' + r.status + JSON.stringify(r.body).slice(0, 200));
}
