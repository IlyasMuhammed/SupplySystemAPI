process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
import fs from 'node:fs';
const API = 'https://localhost:52800/api';
const seed = JSON.parse(fs.readFileSync('seed.json', 'utf8'));
async function call(m, p, b, t) { const r = await fetch(`${API}/${p}`, { method: m, headers: { 'Content-Type': 'application/json', ...(t ? { Authorization: `Bearer ${t}` } : {}) }, body: b ? JSON.stringify(b) : undefined }); const x = await r.text(); let j; try { j = JSON.parse(x) } catch { j = x } return { s: r.status, b: j }; }
const admin = (await call('POST', 'auth/login', { email: 'admin@e2epharmacy.test', password: 'E2e@Pharma2026' })).b.result.accessToken;
const pin = (await call('POST', 'pos/auth/pin', { terminalUuid: seed.terminals.T1, pin: '4321' }, admin)).b.result.accessToken;
const shift = (await call('GET', `pos/terminals/${seed.terminals.T1}/shifts/current`, null, pin)).b.result;
let r = await call('POST', `pos/shifts/${shift.uuid}/cash-movements`, { direction: 'OUT', amount: 9999999, reason: 'SAFE_DROP' }, pin);
console.log('B-07 cash out above drawer ->', r.s, r.s === 400 ? 'REFUSED (fixed)' : 'ACCEPTED (old build)');
if (r.s === 200) await call('POST', `pos/shifts/${shift.uuid}/cash-movements`, { direction: 'IN', amount: 9999999, reason: 'OTHER', note: 'E2E undo' }, pin);
r = await call('POST', 'stock-adjustments', { warehouseId: seed.warehouse.id, variantId: seed.products.D8.variantId, adjType: 'Damage', reason: 'Damage', qtyAdjusted: 1 }, admin);
console.log('Damage +1 ->', r.s, r.s === 400 ? 'REFUSED (fixed)' : 'ACCEPTED (old build)');
if (r.s === 200) await call('POST', 'stock-adjustments', { warehouseId: seed.warehouse.id, variantId: seed.products.D8.variantId, adjType: 'Count', reason: 'Other', qtyAdjusted: -1 }, admin);
