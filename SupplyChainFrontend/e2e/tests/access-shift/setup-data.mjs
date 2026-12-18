// Creates AC-prefixed products + customer for the access/shift area. Idempotent. Output: ac-data.json
import { writeFileSync, readFileSync } from 'node:fs';
import { call, login } from '../../api.mjs';
const seed = JSON.parse(readFileSync(new URL('../../seed.json', import.meta.url)));
const t = await login(seed.admin, seed.password);
const api = (m, p, b) => call(m, p, b, t);
const ok = (r, w) => { if (r.status >= 300) throw new Error(`${w}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result ?? r.body; };
const cats = ok(await api('GET', 'product-categories'), 'cats');
const categoryId = (cats.find(c => c.code === 'FG') ?? cats[0]).id;
const out = { products: {} };
for (const p of [{ key: 'P1', name: 'AC Plain Item', price: 100, barcode: '8961999000011' }, { key: 'P2', name: 'AC Plain Item B', price: 250, barcode: '8961999000028' }]) {
    const found = ok(await api('GET', `products?search=${encodeURIComponent(p.name)}&activeOnly=false&pageSize=20`), 'find').data.find(x => x.name === p.name);
    let id = found?.id;
    if (!id) id = ok(await api('POST', 'products', { name: p.name, categoryId, sellingPrice: p.price, purchasePrice: 50, barcode: p.barcode,
        variants: [{ variantName: p.name, barcode: p.barcode, purchasePrice: 50, sellingPrice: p.price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] }), 'create').id;
    const d = ok(await api('GET', `products/${id}`), 'detail');
    const v = d.variants[0];
    const stock = JSON.stringify((await api('GET', `variants/${v.uuid}/stock`)).body);
    if (!/"qtyOnHand":\s*[1-9]/.test(stock)) {
        const r = ok(await api('POST', 'stock-adjustments', { variantId: v.id, warehouseId: seed.warehouse.id, adjType: 'INCREASE', reason: 'AC opening stock', qtyAdjusted: 500, unitCost: 50 }), 'stock');
        if (r.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${r.uuid}/approve`), 'approve');
    }
    out.products[p.key] = { id, name: p.name, sku: v.sku, variantUuid: v.uuid, price: p.price, barcode: p.barcode };
}
// credit customer
const cn = 'E2E AC Credit Customer', ph = '03999600001';
let c = ok(await api('GET', `customers?search=${encodeURIComponent(cn)}&pageSize=10`), 'cust').data.find(x => x.name === cn);
let uuid = c?.uuid ?? ok(await api('POST', 'customers', { name: cn, customerType: 'INDIVIDUAL', mobile: ph, phone: ph, creditLimit: 100000 }), 'create cust');
if (typeof uuid === 'object') uuid = uuid.uuid;
ok(await api('PUT', `pos/customers/${uuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }), 'credit');
out.customer = { uuid, name: cn, phone: ph };
writeFileSync(new URL('./ac-data.json', import.meta.url), JSON.stringify(out, null, 2));
console.log(JSON.stringify(out));
