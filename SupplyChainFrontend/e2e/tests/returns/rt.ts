import { call as rawCall, login } from '../api';
export async function call(method: string, path: string, body?: unknown, token?: string): Promise<{ status: number; body: any }> {
    let last: unknown;
    for (let i = 0; i < 3; i++) { try { return await rawCall(method, path, body, token); } catch (e) { last = e; await new Promise(r => setTimeout(r, 4000)); } }
    throw last;
}
import { seed } from '../till';

export const s = seed();
export const T = (process.env.E2E_TERMINAL ?? 'T4');
export const terminalUuid: string = s.terminals[T];
const PREFIX = 'RT';
export const uniq = () => Date.now().toString(36).slice(-5) + Math.random().toString(36).slice(2, 6);
export const rid = (p: string) => p + '-' + Date.now().toString(36) + Math.random().toString(36).slice(2, 8);
export const day = (n: number) => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };

export const ok = (r: { status: number; body: any }, what: string) => {
    if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 500)}`);
    return r.body.result ?? r.body;
};

let adminTok: string | undefined;
export async function admin(): Promise<string> { return (adminTok ??= await login(s.users.admin.email, s.users.admin.password)); }
const pinCache: Record<string, { token: string; userId: number }> = {};
export async function pinToken(who: 'admin' | 'cashier'): Promise<{ token: string; userId: number }> {
    if (pinCache[who]) return pinCache[who];
    const r = await call('POST', 'pos/auth/pin', { terminalUuid, pin: s.users[who].pin }, await admin());
    const res = ok(r, 'pin ' + who);
    return (pinCache[who] = { token: res.accessToken, userId: res.user.userId });
}
export const pcall = async (who: 'admin' | 'cashier', m: string, p: string, b?: unknown) => call(m, p, b, (await pinToken(who)).token);

export async function openShift(): Promise<string> {
    const a = await admin();
    const cur = await call('GET', `pos/terminals/${terminalUuid}/shifts/current`, undefined, (await pinToken('admin')).token);
    if (cur.status === 200 && cur.body.result?.status === 'OPEN') return cur.body.result.uuid;
    const r = await call('POST', `pos/terminals/${terminalUuid}/shifts`, { openingFloat: 5000 }, (await pinToken('admin')).token);
    return ok(r, 'open shift').uuid;
}
export async function currentShift() {
    const cur = await call('GET', `pos/terminals/${terminalUuid}/shifts/current`, undefined, (await pinToken('admin')).token);
    return cur.status === 200 ? cur.body.result : null;
}

export interface Prod { id: number; name: string; sku: string; productUuid: string; variantId: number; variantUuid: string; price: number; barcode: string }
let catId: number | undefined;
export async function makeProduct(label: string, price: number, batches: [string, number, number][], opts: { stockable?: boolean } = {}): Promise<Prod> {
    const a = await admin();
    if (!catId) { const cats = ok(await call('GET', 'product-categories', undefined, a), 'cats'); catId = (cats.find((c: any) => c.code === 'FG') ?? cats[0]).id; }
    const u = uniq();
    const name = `${PREFIX} ${label} ${u}`;
    const barcode = '896' + Date.now().toString().slice(-8) + Math.floor(Math.random() * 100).toString().padStart(2, '0');
    const body: any = { name, categoryId: catId, sellingPrice: price, purchasePrice: price / 2, barcode,
        medicine: { genericName: 'RTGeneric' + u, strength: '10 mg', dosageForm: 'Tablet' },
        variants: [{ variantName: name, barcode, purchasePrice: price / 2, sellingPrice: price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] };
    const id = ok(await call('POST', 'products', body, a), 'create product').id;
    const d = ok(await call('GET', `products/${id}`, undefined, a), 'detail');
    const v = d.variants[0];
    for (const [batch, off, qty] of batches) {
        const send = () => call('POST', 'stock-adjustments', { variantId: v.id, warehouseId: s.warehouse.id, adjType: 'INCREASE', reason: 'RT opening', qtyAdjusted: qty, unitCost: price / 2, batchNumber: `${batch}-${u}`, expiryDate: day(off) }, a);
        let rr = await send();
        for (let i = 0; i < 4 && rr.status >= 500; i++) {
            await new Promise(res => setTimeout(res, 3000));
            const ex = await batchesRaw(d.uuid);
            if (ex.some((b: any) => b.batchNumber === `${batch}-${u}`)) { rr = { status: 200, body: { result: { status: 'APPROVED' } } }; break; }
            rr = await send();
        }
        const r = ok(rr, 'receive');
        if (r.status === 'PENDING_APPROVAL') ok(await call('POST', `stock-adjustments/${r.uuid}/approve`, {}, a), 'approve');
    }
    return { id, name, sku: v.sku, productUuid: d.uuid, variantId: v.id, variantUuid: v.uuid, price, barcode };
}

async function batchesRaw(productUuid: string): Promise<any[]> {
    const r = await call('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${s.warehouse.uuid}`, undefined, await admin());
    return Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? []);
}
/** On-hand per batch (warehouse), keyed by batch prefix before the "-u" suffix. */
export async function batches(p: Prod): Promise<Record<string, number>> {
    const r = await call('GET', `pharmacy/batches?productUuid=${p.productUuid}&warehouseUuid=${s.warehouse.uuid}`, undefined, await admin());
    const rows: any[] = Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? []);
    const out: Record<string, number> = {};
    for (const b of rows) out[String(b.batchNumber).replace(/-[^-]+$/, '')] = Number(b.quantity ?? b.qtyOnHand ?? b.onHand ?? 0);
    return out;
}
export async function onHand(p: Prod): Promise<number> {
    const r = await call('GET', `variants/${p.variantUuid}/stock`, undefined, await admin());
    const j = JSON.stringify(r.body);
    const rows: any[] = (r.body.result?.rows ?? r.body.result?.warehouses ?? (Array.isArray(r.body.result) ? r.body.result : [])) as any[];
    const q = rows.reduce((t, x) => t + Number(x.qtyOnHand ?? x.quantity ?? 0), 0);
    return rows.length ? q : Number((j.match(/"qtyOnHand":\s*([\d.]+)/) ?? [])[1] ?? NaN);
}

/** Sell through the order sync API as the cashier of this terminal. Tax 18% exclusive. */
export async function sell(lines: { p: Prod; qty: number }[], opts: { who?: 'admin' | 'cashier'; customerUuid?: string; method?: string } = {}) {
    const who = opts.who ?? 'cashier';
    const shift = await openShift();
    const net = lines.reduce((t, l) => t + l.p.price * l.qty, 0);
    const total = Math.round(net * 1.18 * 100) / 100;
    const body = { localId: 'rt-' + uniq() + Math.random().toString(36).slice(2, 6), terminalUuid, shiftUuid: shift, isOffline: false, customerUuid: opts.customerUuid,
        createdAtLocal: new Date().toISOString(),
        lines: lines.map((l, i) => ({ localLineId: 'l' + i, variantUuid: l.p.variantUuid, quantity: l.qty, unitPrice: l.p.price, barcode: l.p.barcode })),
        payments: [{ localId: rid('p'), method: opts.method ?? 'CASH', amount: total, changeGiven: 0 }],
        clientTotals: { subtotal: net, discountAmount: 0, taxTotal: Math.round(net * 18) / 100, grandTotal: total } };
    const r = await pcall(who, 'POST', 'pos/orders/sync', body);
    const res = ok(r, 'sell');
    if (!res.success) throw new Error('sell failed ' + JSON.stringify(res));
    const o = ok(await pcall(who, 'GET', `pos/orders/${res.orderUuid}`), 'order');
    return { uuid: res.orderUuid as string, number: o.orderNumber as string, order: o, total };
}
export const getOrder = async (uuid: string) => ok(await pcall('admin', 'GET', `pos/orders/${uuid}`), 'get order');

// ── returns ──
export const reasons = async (): Promise<Record<string, any>> => {
    const r = ok(await pcall('admin', 'GET', 'pos/return-reasons'), 'reasons') as any[];
    return Object.fromEntries(r.map(x => [x.code, x]));
};
export async function doReturn(orderUuid: string, lines: { lineUuid: string; qty: number }[], o: { who?: 'admin' | 'cashier'; reasonCode?: string | null; note?: string; method?: string; token?: string; customerUuid?: string; noReason?: boolean } = {}) {
    const rs = await reasons();
    const shift = await openShift();
    const body: any = { localId: 'rtr-' + uniq() + Math.random().toString(36).slice(2, 6), terminalUuid, shiftUuid: shift,
        lines: lines.map(l => ({ originalLineUuid: l.lineUuid, quantity: l.qty })), refundMethod: o.method ?? 'CASH', note: o.note, authorizationToken: o.token,
        storeCreditCustomerUuid: o.customerUuid };
    if (!o.noReason) body.reasonUuid = rs[o.reasonCode ?? 'CHANGED_MIND'].uuid;
    return pcall(o.who ?? 'admin', 'POST', `pos/orders/${orderUuid}/return`, body);
}
export async function shiftSummary(shiftUuid?: string) {
    const sh = shiftUuid ?? await openShift();
    return ok(await pcall('admin', 'GET', `pos/shifts/${sh}/summary`), 'summary').shift as any;
}
export async function setStorePolicy(p: any) {
    const cur = ok(await pcall('admin', 'GET', `pos/stores/${s.store.uuid}/return-policy`), 'policy');
    const body = { name: 'RT test policy', returnWindowDays: 30, requireReceipt: true, allowCrossStoreReturn: true, crossStoreRequiresManager: false, restockingFeePct: 0, refundToOriginalMethod: false, allowCashRefund: true, allowCreditNoteRefund: true, creditNoteExpiryDays: 365, isActive: true, ...p };
    return ok(await pcall('admin', 'PUT', `pos/stores/${s.store.uuid}/return-policy`, body), 'put policy');
}
export const clearStorePolicy = async () => pcall('admin', 'DELETE', `pos/stores/${s.store.uuid}/return-policy`);
export async function authorize(orderUuid: string, amount: number, pin: string, reasonsList: string[]) {
    return pcall('admin', 'POST', 'pos/returns/authorize', { terminalUuid, originalOrderUuid: orderUuid, amount, pin, reasons: reasonsList });
}

import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
const CACHE = resolve(__dirname, 'rt-cache.json');
/** Reuse a product made by an earlier run (slow API: each product costs minutes). */
export async function cachedProduct(key: string, make: () => Promise<Prod>): Promise<Prod> {
    const c = existsSync(CACHE) ? JSON.parse(readFileSync(CACHE, 'utf8')) : {};
    if (c[key]) return c[key];
    const p = await make();
    const c2 = existsSync(CACHE) ? JSON.parse(readFileSync(CACHE, 'utf8')) : {};
    c2[key] = p; writeFileSync(CACHE, JSON.stringify(c2, null, 2));
    return p;
}
