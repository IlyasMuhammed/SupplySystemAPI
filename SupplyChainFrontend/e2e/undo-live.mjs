process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
import fs from 'node:fs';
const API = 'https://localhost:52800/api';
const seed = JSON.parse(fs.readFileSync('seed.json', 'utf8'));
async function call(m, p, b, t) { const r = await fetch(`${API}/${p}`, { method: m, headers: { 'Content-Type': 'application/json', ...(t ? { Authorization: `Bearer ${t}` } : {}) }, body: b ? JSON.stringify(b) : undefined }); const x = await r.text(); let j; try { j = JSON.parse(x) } catch { j = x } return { s: r.status, b: j }; }
const admin = (await call('POST', 'auth/login', { email: 'admin@e2epharmacy.test', password: 'E2e@Pharma2026' })).b.result.accessToken;
const pin = (await call('POST', 'pos/auth/pin', { terminalUuid: seed.terminals.T1, pin: '4321' }, admin)).b.result.accessToken;
const shift = (await call('GET', `pos/terminals/${seed.terminals.T1}/shifts/current`, null, pin)).b.result;
let r = await call('POST', `pos/shifts/${shift.uuid}/cash-movements`, { direction: 'IN', amount: 9999999, reason: 'OTHER', note: 'E2E undo of verification cash-out' }, pin);
console.log('undo cash', r.s);
r = await call('POST', 'stock-adjustments', { warehouseId: seed.warehouse.id, variantId: seed.products.D8.variantId, adjType: 'Count', reason: 'Other', qtyAdjusted: -1 }, admin);
console.log('undo adjustment', r.s, JSON.stringify(r.b).slice(0, 100));
const s2 = (await call('GET', `pos/terminals/${seed.terminals.T1}/shifts/current`, null, pin)).b.result;
console.log('expected cash now', s2.expectedCashClosing);
