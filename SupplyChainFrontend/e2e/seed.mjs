// Seeds the throwaway E2EPHARMA org through the live API. Idempotent. Output: e2e/seed.json
import { execFileSync } from 'node:child_process';
import { writeFileSync } from 'node:fs';
import { call, login } from './api.mjs';

const PW = 'E2e@Pharma2026';
const ADMIN = 'admin@e2epharmacy.test';
const SQL_SERVER = process.env.E2E_SQL_SERVER; // optional named pipe of LocalDB, needed only to back-date expired batches
const day = n => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
const ok = (r, what) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result ?? r.body; };

const t = await login(ADMIN, PW);
const seed = { org: 'E2EPHARMA', password: PW, admin: ADMIN, generatedAt: new Date().toISOString() };
const api = (m, p, b) => call(m, p, b, t);

// ── warehouse + store + terminal ─────────────────────────────────────────
const whs = ok(await api('GET', 'warehouses?pageSize=50'), 'warehouses');
const wh = whs.find(w => w.code === 'WH-MAIN') ?? ok(await api('POST', 'warehouses', { code: 'WH-MAIN', name: 'Main Warehouse' }), 'create wh');
seed.warehouse = { id: wh.id, uuid: wh.uuid, code: 'WH-MAIN' };

let stores = ok(await api('GET', 'pos/stores?search=PHARM-E2E&pageSize=20'), 'stores').data ?? [];
let store = stores.find(s => s.code === 'PHARM-E2E');
if (!store) store = ok(await api('POST', 'pos/stores', { code: 'PHARM-E2E', name: 'E2E Pharmacy', warehouseUuid: wh.uuid, timezone: 'Asia/Karachi', city: 'Lahore', country: 'PK' }), 'create store');
// NB: the API cannot leave a store taxless: an omitted/null default tax code falls back to Finance's default sales code (GST18 here).
let terms = ok(await api('GET', `pos/stores/${store.uuid}/terminals`), 'terminals');
let term = terms.find(x => x.code === 'T1') ?? ok(await api('POST', `pos/stores/${store.uuid}/terminals`, { code: 'T1', name: 'Till 1' }), 'create terminal');
seed.store = { uuid: store.uuid, code: store.code, timezone: store.timezone, defaultTaxCodeUuid: store.defaultTaxCodeUuid ?? null, defaultTaxCode: store.defaultTaxCode ?? null, defaultTaxPercent: store.defaultTaxPercent ?? 0, taxInclusivePricing: false };
seed.terminal = { uuid: term.uuid, code: 'T1' };

// ── users ────────────────────────────────────────────────────────────────
const roles = ok(await api('GET', 'roles'), 'roles');
const roleId = c => roles.find(r => r.roleCode === c).roleId;
const userList = async () => ok(await api('GET', 'users?pageSize=200'), 'users');
const findUser = async e => { const l = await userList(); return (l.data ?? l).find(u => (u.email ?? '').toLowerCase() === e); };
seed.users = {};
for (const [key, email, first, last, role] of [['cashier', 'cashier@e2epharmacy.test', 'E2E', 'Cashier', 'POS_CASHIER'], ['norole', 'norole@e2epharmacy.test', 'E2E', 'NoRole', 'REQUESTER']]) {
    let u = await findUser(email);
    let userId = u?.userID ?? u?.userId ?? u?.id;
    if (!userId) { userId = ok(await api('POST', 'users', { firstName: first, lastName: last, email, roleID: roleId(role), supplierType: 'INTERNAL' }), 'create ' + email).userID; }
    // can we sign in already?
    const probe = await call('POST', 'auth/login', { email, password: PW });
    if (probe.status !== 200) {
        ok(await api('POST', `users/${userId}/reset-password`), 'reset-pw ' + email);
        if (!SQL_SERVER) throw new Error('Need E2E_SQL_SERVER to read the emailed reset code of ' + email);
        const code = execFileSync('sqlcmd', ['-S', SQL_SERVER, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', `SET NOCOUNT ON; SELECT PasswordResetToken FROM auth.UserAccounts WHERE Email='${email}'`]).toString().trim();
        ok(await call('POST', 'auth/reset-password', { email, password: PW, verificationCode: code }), 'set pw ' + email);
    }
    seed.users[key] = { userId, email, password: PW, role };
}
const me = ok(await call('GET', 'auth/me', null, t), 'me');
seed.users.admin = { userId: me.userId, email: ADMIN, password: PW, role: 'ORG_ADMIN', posRole: 'SUPERVISOR', pin: '4321' };
seed.users.cashier.posRole = 'CASHIER'; seed.users.cashier.pin = '1234';
ok(await api('PUT', `pos/stores/${store.uuid}/staff/${me.userId}`, { posRole: 'SUPERVISOR', pin: '4321' }), 'staff admin');
ok(await api('PUT', `pos/stores/${store.uuid}/staff/${seed.users.cashier.userId}`, { posRole: 'CASHIER', pin: '1234' }), 'staff cashier');

// ── products ─────────────────────────────────────────────────────────────
const cats = ok(await api('GET', 'product-categories'), 'cats');
const categoryId = (cats.find(c => c.code === 'FG') ?? cats[0]).id;
const prods = [
  { key: 'D1', name: 'Panadol 500 mg Tablet', price: 50, cost: 30, barcode: '8961000000011', med: ['Paracetamol', '500 mg', 'Tablet'],
    batches: [['B-OLD', -20, 10], ['B-NEAR', 30, 20], ['B-FAR', 400, 50]] },
  { key: 'D2', name: 'Brufen 400 mg', price: 80, cost: 50, barcode: '8961000000028', med: ['Ibuprofen', '400 mg', 'Tablet'], batches: [['B-EXP', -10, 15]] },
  { key: 'D3', name: 'Augmentin 625 mg', price: 450, cost: 300, barcode: '8961000000035', med: ['Amoxicillin + Clavulanic acid', '500 mg + 125 mg', 'Tablet'], batches: [['B-AUG', 500, 40]] },
  { key: 'D4', name: 'Calpol Syrup', price: 120, cost: 80, barcode: '8961000000042', med: ['Paracetamol', '120 mg/5 ml', 'Syrup'], batches: [] },
  { key: 'D5', name: 'Disprin 300 mg', price: 20, cost: 12, barcode: '8961000000059', med: ['Aspirin', '300 mg', 'Tablet'], batches: [] },
  { key: 'D6a', name: 'Calpol 500', price: 40, cost: 25, barcode: '8961000000066', med: ['Paracetamol', '500 mg', 'Tablet'], batches: [['B-CAL', 400, 30]] },
  { key: 'D6b', name: 'Abidol 500', price: 35, cost: 22, barcode: '8961000000073', med: ['Paracetamol', '500 mg', 'Tablet'], batches: [] },
  { key: 'D7', name: 'Ventolin Inhaler', price: 600, cost: 400, barcode: '8961000000080', med: ['Albuterol / Salbutamol', '100 mcg', 'Inhaler'], batches: [['B-VEN', 400, 12]] },
  { key: 'D8', name: 'Toothbrush', price: 150, cost: 90, barcode: '8901234567890', med: null, batches: [], plainStock: 25 },
  { key: 'D9', name: 'Consultation', price: 500, cost: 0, barcode: '8961000000097', med: null, batches: [], service: true },
];
seed.products = {};
for (const p of prods) {
    const found = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'find ' + p.name).data.find(x => x.name === p.name);
    let id = found?.id;
    if (!id) {
        const body = { name: p.name, categoryId, sellingPrice: p.price, purchasePrice: p.cost, barcode: p.barcode,
            variants: [{ variantName: p.name, barcode: p.barcode, purchasePrice: p.cost, sellingPrice: p.price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] };
        if (p.med) body.medicine = { genericName: p.med[0], strength: p.med[1], dosageForm: p.med[2] };
        if (p.service) Object.assign(body, { productType: 'SERVICE', isStockable: false });
        id = ok(await api('POST', 'products', body), 'create ' + p.name).id;
    }
    const d = ok(await api('GET', `products/${id}`), 'detail ' + p.name);
    const v = (d.variants ?? [])[0];
    seed.products[p.key] = { id, name: p.name, sku: v?.sku ?? d.sku, productUuid: d.uuid, variantId: v?.id, variantUuid: v?.uuid, barcode: v?.barcode ?? p.barcode, price: p.price, medicine: d.medicine ?? null, batches: p.batches.map(b => ({ batch: b[0], expiryOffsetDays: b[1], expiry: day(b[1]), qty: b[2] })) };
    if (!v?.id) throw new Error('no variant id for ' + p.name + ' ' + JSON.stringify(d).slice(0, 600));
}

// ── stock ────────────────────────────────────────────────────────────────
const backdate = []; // [variantId, batch, date]
async function onHand(productUuid, batch) {
    const r = await api('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${wh.uuid}`);
    const rows = r.status === 200 ? (Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? [])) : [];
    return rows.find?.(x => x.batchNumber === batch);
}
for (const p of prods) {
    const s = seed.products[p.key];
    for (const [batch, off, qty] of p.batches) {
        const exists = await onHand(s.productUuid, batch);
        if (exists) continue;
        const pastDated = off < 0;
        const r = await api('POST', 'stock-adjustments', { variantId: s.variantId, warehouseId: wh.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: qty, unitCost: 10, batchNumber: batch, expiryDate: pastDated ? day(2) : day(off) });
        const res = ok(r, `receive ${p.name} ${batch}`);
        if (res.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${res.uuid}/approve`), 'approve');
        if (pastDated) backdate.push([s.variantId, batch, day(off)]);
    }
    if (p.plainStock && !(ok(await api('GET', `variants/${s.variantUuid}/stock`), 'stock of ' + p.name) && JSON.stringify((await api('GET', `variants/${s.variantUuid}/stock`)).body).match(/"qtyOnHand":\s*[1-9]/))) {
        const r = await api('POST', 'stock-adjustments', { variantId: s.variantId, warehouseId: wh.id, adjType: 'INCREASE', reason: 'Opening stock', qtyAdjusted: p.plainStock, unitCost: 90 });
        if (r.status < 300 && r.body.result.status === 'PENDING_APPROVAL') await api('POST', `stock-adjustments/${r.body.result.uuid}/approve`);
        else if (r.status >= 300) console.log('plain stock', p.name, r.status, JSON.stringify(r.body).slice(0, 200));
    }
}
// Expired stock cannot be received through any API (adjustments, GRN and import all refuse it), so back-date those rows in the E2E org only.
if (backdate.length) {
    if (!SQL_SERVER) throw new Error('E2E_SQL_SERVER needed to back-date expired batches');
    for (const [vid, batch, date] of backdate) {
        const q = `SET NOCOUNT ON; UPDATE inventory.InventoryItems SET ExpiryDate='${date}' WHERE VariantId=${vid} AND BatchNumber='${batch}' AND OrganizationId='29f7ed7f-79a0-4de7-8f37-9ca5078337fd'; SELECT @@ROWCOUNT`;
        console.log('backdate', batch, execFileSync('sqlcmd', ['-S', SQL_SERVER, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', q]).toString().trim());
    }
}

// ── customers ────────────────────────────────────────────────────────────
seed.customers = {};
for (const c of [{ key: 'ali', name: 'E2E Ali Khan', phone: '0300-1234567', credit: 0 }, { key: 'sara', name: 'E2E Sara Ahmed', phone: '+92 321 7654321', credit: 10000 }]) {
    const l = ok(await api('GET', `customers?search=${encodeURIComponent(c.name)}&pageSize=10`), 'cust list').data.find(x => x.name === c.name);
    const uuid = l?.uuid ?? ok(await api('POST', 'customers', { name: c.name, customerType: 'INDIVIDUAL', mobile: c.phone, phone: c.phone, creditLimit: c.credit || null }), 'create ' + c.name);
    if (c.credit) ok(await api('PUT', `pos/customers/${uuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }), 'credit settings');
    seed.customers[c.key] = { uuid, name: c.name, phone: c.phone, creditLimit: c.credit, allowPosCredit: !!c.credit };
}
seed.noCustomerPhone = '0345-0000000';

writeFileSync(new URL('./seed.json', import.meta.url), JSON.stringify(seed, null, 2));
console.log('seed.json written');

// ── verify what the till receives ────────────────────────────────────────
const pin = ok(await call('POST', 'pos/auth/pin', { terminalUuid: seed.terminal.uuid, pin: '4321' }, t), 'pin sign-in');
const pt = pin.accessToken;
const catalog = ok(await call('GET', `pos/sync/catalog?terminalUuid=${seed.terminal.uuid}&limit=500`, null, pt), 'catalog').items;
const stock = ok(await call('GET', `pos/sync/stock?terminalUuid=${seed.terminal.uuid}`, null, pt), 'stock').items;
console.log('--- till view ---');
for (const [k, p] of Object.entries(seed.products)) {
    const c = catalog.find(x => x.variantUuid === p.variantUuid), s = stock.find(x => x.variantUuid === p.variantUuid);
    console.log(k.padEnd(4), (c?.name ?? 'MISSING IN CATALOG').padEnd(24), 'matchKey=' + (c?.matchKey ?? '-'), 'stockable=' + c?.isStockable, s ? `avail=${s.available} undated=${s.undated} batches=` + s.batches.map(b => `${b.batchNumber}/${b.expiryDate}/${b.quantity}`).join(',') : 'NO STOCK ROW');
}
