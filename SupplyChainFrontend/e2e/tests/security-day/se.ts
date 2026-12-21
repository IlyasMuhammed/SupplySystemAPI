// Shared helpers of the SE (security + full-day) area. Own file: nothing in ../till.ts or ../api.ts is edited.
import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { call as rawCall, login } from '../api';

/** api.ts call with retries: the shared API sometimes stalls past undici's 5 min header timeout or drops the connection. */
export async function call(method: string, path: string, body?: unknown, token?: string): Promise<{ status: number; body: any }> {
    let last: unknown;
    for (let i = 0; i < 4; i++) {
        try { return await rawCall(method, path, body, token); } catch (err) { last = err; await new Promise(r => setTimeout(r, 3000 * (i + 1))); }
    }
    throw last;
}
import { seed } from '../till';

export const TERMINAL = process.env.E2E_TERMINAL ?? 'T8';
export const ORG_ID = '29f7ed7f-79a0-4de7-8f37-9ca5078337fd';
export const PW = 'E2e@Pharma2026';
export const STATE_FILE = resolve(__dirname, 'se-state.json');

export const day = (n: number): string => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
export const ok = (r: { status: number; body: any }, what: string): any => {
    if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 500)}`);
    return r.body?.result ?? r.body;
};
export const r2 = (n: number): number => Math.round((n + Number.EPSILON) * 100) / 100;

export const termUuid = (): string => seed().terminals[TERMINAL];
export const state = (): any => JSON.parse(readFileSync(STATE_FILE, 'utf8'));
export const hasState = (): boolean => existsSync(STATE_FILE);
export const saveState = (s: unknown): void => writeFileSync(STATE_FILE, JSON.stringify(s, null, 2));

let adminToken: string | null = null;
export async function adminTok(): Promise<string> { return (adminToken ??= await login(seed().admin, PW)); }
export const api = async (m: string, p: string, b?: unknown) => call(m, p, b, await adminTok());

/** SQL against the throwaway LocalDB (only used for back-dating batches of SE products, as seed.mjs does). */
export function sql(q: string): string {
    const info = execFileSync('sqllocaldb', ['i', 'MSSQLLocalDB']).toString();
    const pipe = /Instance pipe name:\s*(\S+)/.exec(info)?.[1];
    if (!pipe) throw new Error('LocalDB pipe not found');
    return execFileSync('sqlcmd', ['-S', pipe, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', `SET NOCOUNT ON; ${q}`]).toString().trim();
}

/** PIN sign-in on my terminal via the API (for server-side checks); returns the POS session token. */
export async function pinToken(pin: string): Promise<string> {
    const t = await adminTok();
    const r = await call('POST', 'pos/auth/pin', { terminalUuid: termUuid(), pin }, t);
    return ok(r, 'pin sign-in').accessToken;
}

/** The server's full PIN sign-in answer (used to replay it to a till whose own call timed out on a slow API). */
export async function pinResponse(who: 'admin' | 'cashier'): Promise<unknown> {
    const r = await call('POST', 'pos/auth/pin', { terminalUuid: termUuid(), pin: seed().users[who].pin }, await adminTok());
    if (r.status !== 200) throw new Error('pin ' + r.status);
    return r.body;
}

export interface Batch { batch: string; off: number; qty: number }
export interface SeProduct { key: string; name: string; price: number; cost: number; barcode: string; med?: [string, string, string] | null; batches?: Batch[]; plain?: number; sku?: string; id?: number; productUuid?: string; variantId?: number; variantUuid?: string }

export const PRODUCTS: SeProduct[] = [
    { key: 'SE1', name: 'SE Amoxil 500 Capsule', price: 100, cost: 60, barcode: '8968000000011', med: ['SE Amoxicillin', '500 mg', 'Capsule'], batches: [{ batch: 'SE1-A', off: 400, qty: 100 }] },
    { key: 'SE2', name: 'SE Cetrizine 10 mg', price: 30, cost: 18, barcode: '8968000000028', med: ['SE Cetirizine', '10 mg', 'Tablet'], batches: [{ batch: 'SE2-A', off: 300, qty: 100 }] },
    { key: 'SE3', name: 'SE Toothpaste', price: 200, cost: 120, barcode: '8968000000035', med: null, plain: 50 },
    { key: 'SE4a', name: 'SE Brand-A Para 500', price: 60, cost: 40, barcode: '8968000000042', med: ['SE Paracetamol', '500 mg', 'Tablet'], batches: [] },
    { key: 'SE4b', name: 'SE Gen-B Para 500', price: 45, cost: 28, barcode: '8968000000059', med: ['SE Paracetamol', '500 mg', 'Tablet'], batches: [{ batch: 'SE4B-A', off: 300, qty: 30 }] },
    { key: 'SE4c', name: 'SE Gen-C Para 500', price: 40, cost: 25, barcode: '8968000000066', med: ['SE Paracetamol', '500 mg', 'Tablet'], batches: [{ batch: 'SE4C-A', off: 300, qty: 30 }] },
    { key: 'SE5', name: 'SE Trapmed 250', price: 90, cost: 55, barcode: '8968000000073', med: ['SE Trapmedicine', '250 mg', 'Tablet'], batches: [{ batch: 'SE5-OLD', off: -15, qty: 40 }, { batch: 'SE5-GOOD', off: 200, qty: 25 }] },
    { key: 'SE6', name: 'SE Deliverex 100', price: 150, cost: 100, barcode: '8968000000080', med: ['SE Deliveramide', '100 mg', 'Tablet'], batches: [] },
    { key: 'SE7', name: 'SE Offsyrup 100 ml', price: 120, cost: 70, barcode: '8968000000097', med: ['SE Offsyrupine', '100 mg/5 ml', 'Syrup'], batches: [{ batch: 'SE7-NEAR', off: 20, qty: 20 }, { batch: 'SE7-FAR', off: 300, qty: 30 }] },
    { key: 'SE8', name: 'SE Monthend 5 mg', price: 70, cost: 40, barcode: '8968000000103', med: ['SE Monthendol', '5 mg', 'Tablet'], batches: [{ batch: 'SE8-OLD', off: -5, qty: 12 }, { batch: 'SE8-GOOD', off: 300, qty: 20 }] }
];

/** Creates (idempotently) the SE products and their stock; writes se-state.json. Expired batches are back-dated in SQL (own rows only). */
export async function ensureSetup(): Promise<any> {
    const s = seed();
    const wh = s.warehouse;
    const cats = ok(await api('GET', 'product-categories'), 'cats');
    const categoryId = (cats.find((c: any) => c.code === 'FG') ?? cats[0]).id;
    const out: any = { products: {}, createdAt: new Date().toISOString() };
    const backdate: [number, string, string][] = [];
    for (const p of PRODUCTS) {
        const found = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'find').data.find((x: any) => x.name === p.name);
        let id = found?.id;
        if (!id) {
            const body: any = { name: p.name, categoryId, sellingPrice: p.price, purchasePrice: p.cost, barcode: p.barcode,
                variants: [{ variantName: p.name, barcode: p.barcode, purchasePrice: p.cost, sellingPrice: p.price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] };
            if (p.med) body.medicine = { genericName: p.med[0], strength: p.med[1], dosageForm: p.med[2] };
            id = ok(await api('POST', 'products', body), 'create ' + p.name).id;
        }
        const d = ok(await api('GET', `products/${id}`), 'detail');
        const v = (d.variants ?? [])[0];
        const prod = { ...p, id, sku: v?.sku ?? d.sku, productUuid: d.uuid, variantId: v?.id, variantUuid: v?.uuid };
        out.products[p.key] = prod;
        for (const b of p.batches ?? []) {
            const r = await api('GET', `pharmacy/batches?productUuid=${prod.productUuid}&warehouseUuid=${wh.uuid}`);
            const rows = r.status === 200 ? (Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? [])) : [];
            if (rows.find?.((x: any) => x.batchNumber === b.batch)) continue;
            const past = b.off < 0;
            const res = ok(await api('POST', 'stock-adjustments', { variantId: prod.variantId, warehouseId: wh.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: b.qty, unitCost: p.cost, batchNumber: b.batch, expiryDate: past ? day(2) : day(b.off) }), `receive ${p.name} ${b.batch}`);
            if (res.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${res.uuid}/approve`), 'approve');
            if (past) backdate.push([prod.variantId!, b.batch, day(b.off)]);
        }
        if (p.plain) {
            const st = await api('GET', `variants/${prod.variantUuid}/stock`);
            if (!/"qtyOnHand":\s*[1-9]/.test(JSON.stringify(st.body))) {
                const res = ok(await api('POST', 'stock-adjustments', { variantId: prod.variantId, warehouseId: wh.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: p.plain, unitCost: p.cost }), 'plain stock');
                if (res.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${res.uuid}/approve`), 'approve');
            }
        }
    }
    for (const [vid, batch, date] of backdate) sql(`UPDATE inventory.InventoryItems SET ExpiryDate='${date}' WHERE VariantId=${vid} AND BatchNumber='${batch}' AND OrganizationId='${ORG_ID}'`);
    saveState(out);
    return out;
}

/** Onhand per batch of a product in the main warehouse, from the back office (pharmacy/batches). */
export async function batchesOf(productUuid: string): Promise<{ batchNumber: string; expiryDate?: string; quantity?: number; [k: string]: any }[]> {
    const r = await api('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${seed().warehouse.uuid}`);
    const res = ok(r, 'batches');
    return Array.isArray(res) ? res : (res.batches ?? []);
}

// ── stock helpers (own SE products only) ─────────────────────────────────────────────────────────────────────────────
export async function onHand(productUuid: string): Promise<Record<string, number>> {
    const out: Record<string, number> = {};
    for (const b of await batchesOf(productUuid)) out[b.batchNumber] = Number((b as any).quantity ?? 0);
    return out;
}
export const total = (m: Record<string, number>): number => Object.values(m).reduce((a, b) => a + b, 0);

async function adjust(variantId: number, adjType: 'INCREASE' | 'DECREASE', qty: number, batch: string | undefined, expiry: string | undefined, reason: string, cost = 10): Promise<void> {
    const post = (exp?: string) => api('POST', 'stock-adjustments', { variantId, warehouseId: seed().warehouse.id, adjType, reason, qtyAdjusted: adjType === 'DECREASE' ? -qty : qty, unitCost: cost, batchNumber: batch, expiryDate: exp });
    let r = await post(expiry);
    const m = /already in stock with expiry (\d+ \w+ \d{4})/.exec(JSON.stringify(r.body));
    if (r.status === 422 && m) { const d = new Date(m[1] + ' UTC'); r = await post(d.toISOString().slice(0, 10)); } // a batch number keeps the expiry it was first received with
    const res = ok(r, `adjust ${adjType} ${batch}`);
    if (res.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${res.uuid}/approve`), 'approve adjustment');
}

/** Puts a batch of an SE product at exactly `qty` (not for expired batches). */
export async function setBatchQty(p: SeProduct, batch: string, offDays: number, qty: number): Promise<void> {
    const cur = (await onHand(p.productUuid!))[batch] ?? 0;
    if (cur < qty) {
        const existing = (await batchesOf(p.productUuid!)).find(x => x.batchNumber === batch)?.expiryDate; // a batch number keeps its expiry
        await adjust(p.variantId!, 'INCREASE', qty - cur, batch, existing ? String(existing).slice(0, 10) : day(offDays), 'SE test reset', p.cost);
    }
    else if (cur > qty) await adjust(p.variantId!, 'DECREASE', cur - qty, batch, undefined, 'SE test reset', p.cost);
}

/** Re-creates an expired batch of an SE product (back-dated in SQL, own rows only). */
export async function ensureExpiredBatch(p: SeProduct, batch: string, offDays: number, qty: number): Promise<void> {
    const cur = (await onHand(p.productUuid!))[batch] ?? 0;
    if (cur === qty) return;
    if (cur > qty) { await adjust(p.variantId!, 'DECREASE', cur - qty, batch, undefined, 'SE test reset', p.cost); return; }
    await adjust(p.variantId!, 'INCREASE', qty - cur, batch, day(2), 'SE test reset', p.cost);
    sql(`UPDATE inventory.InventoryItems SET ExpiryDate='${day(offDays)}' WHERE VariantId=${p.variantId} AND BatchNumber='${batch}' AND OrganizationId='${ORG_ID}'`);
}

/** A brand-new SE product (no stock) so a scenario can start from "never received". */
export async function createProduct(name: string, price: number, cost: number, med: [string, string, string]): Promise<SeProduct> {
    const cats = ok(await api('GET', 'product-categories'), 'cats');
    const categoryId = (cats.find((c: any) => c.code === 'FG') ?? cats[0]).id;
    const barcode = `8968${String(Date.now()).slice(-9)}`;
    const body = { name, categoryId, sellingPrice: price, purchasePrice: cost, barcode,
        variants: [{ variantName: name, barcode, purchasePrice: cost, sellingPrice: price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }],
        medicine: { genericName: med[0], strength: med[1], dosageForm: med[2] } };
    const id = ok(await api('POST', 'products', body), 'create ' + name).id;
    const d = ok(await api('GET', `products/${id}`), 'detail');
    const v = d.variants[0];
    return { key: name, name, price, cost, barcode, med, id, sku: v.sku, productUuid: d.uuid, variantId: v.id, variantUuid: v.uuid };
}

export const rnd5 = (): string => String(Math.floor(10000 + Math.random() * 89999));

/** Close any shift left open on my terminal so a scenario can start with a fresh float. Counted = expected. */
export async function closeOpenShift(): Promise<void> {
    const t = await adminTok();
    const cur = await call('GET', `pos/terminals/${termUuid()}/shifts/current`, undefined, t);
    const sh = cur.status === 200 ? cur.body.result : null;
    if (!sh) return;
    if (sh.status === 'OPEN') ok(await call('PATCH', `pos/shifts/${sh.uuid}/start-close`, {}, t), 'start-close');
    const det = ok(await call('GET', `pos/shifts/${sh.uuid}`, undefined, t), 'shift');
    ok(await call('PATCH', `pos/shifts/${sh.uuid}/close`, { actualCashClosing: det.expectedCashClosing }, t), 'close');
}
