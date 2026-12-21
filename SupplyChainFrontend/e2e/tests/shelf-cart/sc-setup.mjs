// Idempotent SC-prefixed test data for the shelf-cart area. Writes sc-seed.json next to this file.
// Needs E2E_SQL_SERVER (LocalDB pipe) only to back-date the expired batch of "SC Expired Only".
import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync } from 'node:fs';
import { call, login } from '../../api.mjs';

const base = JSON.parse(readFileSync(new URL('../../seed.json', import.meta.url), 'utf8'));
const SQL_SERVER = process.env.E2E_SQL_SERVER;
const ORG = '29f7ed7f-79a0-4de7-8f37-9ca5078337fd';
const day = n => { const d = new Date(); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
// the till compares expiry with the browser's local calendar day: back-dated batches use local dates
const ldate = n => { const d = new Date(); d.setDate(d.getDate() + n); return d.getFullYear() + '-' + String(d.getMonth() + 1).padStart(2, '0') + '-' + String(d.getDate()).padStart(2, '0'); };
const ok = (r, what) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result ?? r.body; };
const t = await login('admin@e2epharmacy.test', 'E2e@Pharma2026');
const api = (m, p, b) => call(m, p, b, t);
const wh = base.warehouse;
const cats = ok(await api('GET', 'product-categories'), 'cats');
const categoryId = (cats.find(c => c.code === 'FG') ?? cats[0]).id;

// key, name, price, barcode, [generic, strength, form] | null, batches [[batch, offsetDays, targetQty]]
const prods = [
  ['SCA', 'SC Zedol 500 mg Tablet', 50, '8963200000011', ['Scedol', '500 mg', 'Tablet'], [['S-OLD', -20, 10], ['S-NEAR', 30, 20], ['S-FAR', 400, 60]]],
  ['SCB', 'SC Zedol Gen 500', 35, '8963200000028', ['Scedol', '500 mg', 'Tablet'], []],
  ['SCC', 'SC Zedol Plus 500', 45, '8963200000035', ['Scedol', '500 mg', 'Tablet'], [['S-C1', 400, 30]]],
  ['SCD', 'SC Zedol Eco 500', 30, '8963200000042', ['Scedol', '500 mg', 'Tablet'], [['S-D1', 400, 30]]],
  ['SCE', 'SC Zedol 650 mg Tablet', 70, '8963200000059', ['Scedol', '650 mg', 'Tablet'], [['S-E1', 400, 10]]],
  ['SCF', 'SC Uniqum 10 mg', 90, '8963200000066', ['Scuniq', '10 mg', 'Capsule'], [['S-F1', 400, 20]]],
  ['SCG', 'SC Fivepack', 100, '8963200000073', ['Scfive', '5 mg', 'Tablet'], [['S-G1', 400, 5]]],
  ['SCH', 'SC Lastone', 100, '8963200000080', ['Sclast', '1 mg', 'Tablet'], [['S-H1', 400, 1]]],
  ['SCJ', 'SC Recheck', 60, '8963200000097', ['Screchk', '2 mg', 'Tablet'], [['S-J1', 400, 3]]],
  ['SCK', 'SC Totals Item', 33.33, '8963200000103', ['Sctot', '3 mg', 'Tablet'], [['S-K1', 400, 200]]],
  ['SCL', 'SC Pricey', 100, '8963200000110', ['Scprice', '4 mg', 'Tablet'], [['S-L1', 400, 50]]],
  ['SCN', 'SC Replay', 80, '8963200000127', ['Screplay', '6 mg', 'Tablet'], [['S-N1', 400, 2]]],
  ['SCX', 'SC Expired Only', 25, '8963200000134', ['Scexp', '7 mg', 'Tablet'], [['S-EXP', -10, 15]]],
  ['SCZ', 'SC Never Received', 55, '8963200000141', ['Scnever', '8 mg', 'Syrup'], []],
  ['SCQ', 'SC Offline Mix', 40, '8963200000165', ['Scoff', '9 mg', 'Tablet'], [['Q-NEAR', 30, 20], ['Q-FAR', 400, 50]]],
  ['SCR', 'SC Offline Five', 40, '8963200000172', ['Scofive', '9 mg', 'Tablet'], [['R-1', 400, 5]]],
  ['SCT', 'SC Expires Today', 20, '8963200000189', ['Sctoday', '9 mg', 'Tablet'], [['T-TODAY', 0, 5]]],
  ['SCV', 'SC Deactivate Me', 20, '8963200000196', ['Scdeact', '1 mg', 'Tablet'], [['V-1', 400, 10]]],
  ['SCP', 'SC Plain Gadget', 75, '8963200000158', null, []],
];
const out = { generatedAt: new Date().toISOString(), products: {} };

async function batches(productUuid) {
  const r = await api('GET', `pharmacy/batches?productUuid=${productUuid}&warehouseUuid=${wh.uuid}`);
  const rows = r.status === 200 ? (Array.isArray(r.body.result) ? r.body.result : (r.body.result?.batches ?? [])) : [];
  return rows;
}
const backdate = [];
for (const [key, name, price, barcode, med, bs] of prods) {
  const found = ok(await api('GET', `products?search=${encodeURIComponent(name)}&activeOnly=false&pageSize=20`), 'find').data.find(x => x.name === name);
  let id = found?.id;
  if (!id) {
    const body = { name, categoryId, sellingPrice: price, purchasePrice: price / 2, barcode,
      variants: [{ variantName: name, barcode, purchasePrice: price / 2, sellingPrice: price, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }] };
    if (med) body.medicine = { genericName: med[0], strength: med[1], dosageForm: med[2] };
    id = ok(await api('POST', 'products', body), 'create ' + name).id;
  }
  const d = ok(await api('GET', `products/${id}`), 'detail');
  const v = d.variants[0];
  out.products[key] = { id, name, sku: v.sku, productUuid: d.uuid, variantId: v.id, variantUuid: v.uuid, barcode: v.barcode ?? barcode, price };
  for (const [batch, off] of bs) if (off <= 0) backdate.push([v.id, batch, ldate(off)]);
  const have = await batches(d.uuid);
  for (const [batch, off, target] of bs) {
    const row = have.find(x => x.batchNumber === batch);
    const qty = row ? Number(row.quantity ?? row.qtyOnHand ?? row.available ?? 0) : 0;
    const need = target - qty;
    if (need <= 0) continue;
    const past = off <= 0;
    const r = ok(await api('POST', 'stock-adjustments', { variantId: v.id, warehouseId: wh.id, adjType: 'INCREASE', reason: 'SC test stock', qtyAdjusted: need, unitCost: 10, batchNumber: batch, expiryDate: row?.expiryDate ? String(row.expiryDate).slice(0,10) : (past ? day(2) : day(off)) }), `receive ${name} ${batch}`);
    if (r.status === 'PENDING_APPROVAL') ok(await api('POST', `stock-adjustments/${r.uuid}/approve`), 'approve');
    
  }
  if (key === 'SCP') { // plain non-batch stock
    const s = await api('GET', `variants/${v.uuid}/stock`);
    if (!/"qtyOnHand":\s*[1-9]/.test(JSON.stringify(s.body))) {
      const r = await api('POST', 'stock-adjustments', { variantId: v.id, warehouseId: wh.id, adjType: 'INCREASE', reason: 'SC test stock', qtyAdjusted: 20, unitCost: 40 });
      if (r.status < 300 && r.body.result.status === 'PENDING_APPROVAL') await api('POST', `stock-adjustments/${r.body.result.uuid}/approve`);
    }
  }
}
if (backdate.length) {
  if (!SQL_SERVER) throw new Error('E2E_SQL_SERVER needed to back-date expired batches');
  for (const [vid, batch, date] of backdate) {
    const q = `SET NOCOUNT ON; UPDATE inventory.InventoryItems SET ExpiryDate='${date}' WHERE VariantId=${vid} AND BatchNumber='${batch}' AND OrganizationId='${ORG}'; SELECT @@ROWCOUNT`;
    console.log('backdate', batch, execFileSync('sqlcmd', ['-S', SQL_SERVER, '-d', 'SMS_Dev', '-h', '-1', '-W', '-Q', q]).toString().trim());
  }
}
writeFileSync(new URL('./sc-seed.json', import.meta.url), JSON.stringify(out, null, 2));
console.log('sc-seed.json written');
