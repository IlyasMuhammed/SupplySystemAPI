import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { call, login } from '../api';
import { seed as baseSeed } from '../till';

export const OF_FILE = resolve(__dirname, 'of-seed.json');
export const ofSeed = (): any => JSON.parse(readFileSync(OF_FILE, 'utf8'));
export const hasOfSeed = () => existsSync(OF_FILE);
export const SQL_SERVER = process.env.E2E_SQL_SERVER ?? 'np:\\\\.\\pipe\\LOCALDB#C60E3FDF\\tsql\\query';
export const ORG_ID = '29f7ed7f-79a0-4de7-8f37-9ca5078337fd';
const day = (n: number) => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
const ok = (r: any, what: string) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 300)}`); return r.body.result ?? r.body; };

export function sql(q: string): string {
    return execFileSync('sqlcmd', ['-S', SQL_SERVER, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', `SET NOCOUNT ON; ${q}`]).toString().trim();
}

export async function adminToken() { return login(baseSeed().admin, baseSeed().password); }

interface P { key: string; name: string; price: number; barcode: string; batch?: [string, number, number]; more?: [string, number, number][]; service?: boolean }

export async function ensureProduct(api: (m: string, p: string, b?: any) => Promise<any>, categoryId: number, wh: any, p: P) {
    const found = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'find').data.find((x: any) => x.name === p.name);
    let id = found?.id;
    if (!id) {
        const body: any = { name: p.name, categoryId, sellingPrice: p.price, purchasePrice: 10, barcode: p.barcode,
            variants: [{ variantName: p.name, barcode: p.barcode, purchasePrice: 10, sellingPrice: p.price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] };
        if (!p.service) body.medicine = { genericName: 'OF Generic ' + p.key, strength: '10 mg', dosageForm: 'Tablet' };
        else Object.assign(body, { productType: 'SERVICE', isStockable: false });
        for (let a = 0; a < 8 && !id; a++) {
            const r = await api('POST', 'products', body);
            if (r.status === 409 || r.status === 500) { await new Promise(z => setTimeout(z, 500 + Math.random() * 2000)); const again = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'refind').data.find((x: any) => x.name === p.name); if (again) id = again.id; continue; }
            id = ok(r, 'create ' + p.name).id;
        }
        if (!id) throw new Error('could not create ' + p.name);
    }
    const d = ok(await api('GET', `products/${id}`), 'detail');
    const v = d.variants[0];
    const out: any = { id, name: p.name, sku: v.sku ?? d.sku, variantId: v.id, variantUuid: v.uuid, productUuid: d.uuid, price: p.price, barcode: p.barcode };
    for (const [batch, off, qty] of [...(p.batch ? [p.batch] : []), ...(p.more ?? [])]) {
        const r = ok(await api('POST', 'stock-adjustments', { variantId: v.id, warehouseId: wh.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: qty, unitCost: 10, batchNumber: batch, expiryDate: day(off) }), 'receive ' + p.name);
        if (r.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${r.uuid}/approve`), 'approve');
        out.batch = { batch, qty, expiry: day(off) };
    }
    return out;
}

/** Idempotent for the stable products (OF1/OF2/services/customer); count + expiring products are new every run. */
export async function buildOfSeed() {
    const s = baseSeed();
    const t = await adminToken();
    const api = (m: string, p: string, b?: any) => call(m, p, b, t);
    const wh = s.warehouse;
    const cats = ok(await api('GET', 'product-categories'), 'cats');
    const categoryId = (cats.find((c: any) => c.code === 'FG') ?? cats[0]).id;
    const run = Date.now().toString().slice(-6);
    const prev: any = hasOfSeed() ? ofSeed() : null;
    const out: any = { run, generatedAt: new Date().toISOString(), products: {}, services: [] };
    const stable: P[] = [
        { key: 'OF1', name: 'OF Panadol Test', price: 100, barcode: '8969000000011', batch: ['OF-B1', 400, 3000] },
        { key: 'OF2', name: 'OF Brufen Test', price: 200, barcode: '8969000000028', batch: ['OF-B2', 400, 3000] }
    ];
    for (const p of stable) {
        out.products[p.key] = prev?.products?.[p.key] ?? await ensureProduct(api, categoryId, wh, p);
    }
    const fresh: P[] = [
        { key: 'OF3', name: `OF Expiring ${run}`, price: 80, barcode: `89690001${run}`, batch: ['OF-EXPR', 2, 100] },
        { key: 'OF4', name: `OF Count ${run}`, price: 60, barcode: `89690002${run}`, batch: ['OF-CNT', 400, 5] },
        { key: 'OF5', name: `OF Credit ${run}`, price: 300, barcode: `89690003${run}`, batch: ['OF-CR', 400, 500] },
        { key: 'OF6', name: `OF Fefo ${run}`, price: 70, barcode: `89690004${run}`, batch: ['OF-NEAR', 30, 20], more: [['OF-FAR', 400, 50]] }
    ];
    for (const p of fresh) out.products[p.key] = await ensureProduct(api, categoryId, wh, p);
    // 60 services for the large-basket case
    const svc: P[] = Array.from({ length: 60 }, (_, i) => ({ key: `S${i + 1}`, name: `OF Svc ${String(i + 1).padStart(2, '0')}`, price: 10 + i, barcode: `8969001${String(i + 1).padStart(6, '0')}`, service: true }));
    if (prev?.services?.length === 60) out.services = prev.services;
    else for (let i = 0; i < svc.length; i += 3) out.services.push(...await Promise.all(svc.slice(i, i + 3).map(p => ensureProduct(api, categoryId, wh, p))));
    // customer with a credit limit
    const cname = 'E2E OF Credit Customer';
    const l = ok(await api('GET', `customers?search=${encodeURIComponent(cname)}&pageSize=10`), 'cust').data.find((x: any) => x.name === cname);
    const cuuid = l?.uuid ?? ok(await api('POST', 'customers', { name: cname, customerType: 'INDIVIDUAL', mobile: '03999500001', phone: '03999500001', creditLimit: 3000 }), 'create cust');
    ok(await api('PUT', `pos/customers/${cuuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }), 'credit settings');
    out.customer = { uuid: cuuid, name: cname, phone: '03999500001', creditLimit: 3000 };
    writeFileSync(OF_FILE, JSON.stringify(out, null, 2));
    return out;
}

export const TERM = () => (baseSeed().terminals ?? {})[process.env.E2E_TERMINAL ?? 'T5'];
export async function pinToken(pin = '4321'): Promise<string> {
    const t = await adminToken();
    const r = await call('POST', 'pos/auth/pin', { terminalUuid: TERM(), pin }, t);
    if (r.status !== 200) throw new Error('pin ' + r.status + JSON.stringify(r.body).slice(0, 200));
    return (r.body.result ?? r.body).accessToken;
}
/** Server orders of this terminal whose list row matches the search text (order number). */
export async function findOrders(token: string, search: string): Promise<any[]> {
    const r = await call('GET', `pos/orders?terminalUuid=${TERM()}&search=${encodeURIComponent(search)}&pageSize=50`, undefined, token);
    const b = r.body.result ?? r.body;
    return r.status === 200 ? (b.data ?? b.items ?? b) : [];
}
export async function stockOf(token: string, variantUuid: string): Promise<any> {
    const r = await call('GET', `pos/sync/stock?terminalUuid=${TERM()}`, undefined, token);
    const b = r.body.result ?? r.body;
    return (b.items ?? []).find((x: any) => x.variantUuid === variantUuid);
}
