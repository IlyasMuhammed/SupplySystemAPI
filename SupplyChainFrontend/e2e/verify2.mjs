process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
import fs from 'node:fs';
const API = 'https://localhost:52810/api';
const seed = JSON.parse(fs.readFileSync('seed.json', 'utf8'));
async function call(m, p, b, t) { const r = await fetch(`${API}/${p}`, { method: m, headers: { 'Content-Type': 'application/json', ...(t ? { Authorization: `Bearer ${t}` } : {}) }, body: b ? JSON.stringify(b) : undefined }); let j; const x = await r.text(); try { j = JSON.parse(x) } catch { j = x } return { s: r.status, b: j }; }
const login = async (e, p) => (await call('POST', 'auth/login', { email: e, password: p })).b.result.accessToken;
const admin = await login('admin@e2epharmacy.test', 'E2e@Pharma2026');
const pin = (await call('POST', 'pos/auth/pin', { terminalUuid: seed.terminals.T1, pin: '4321' }, admin)).b.result.accessToken;
const sh = (await call('GET', `pos/shifts?storeUuid=${seed.store.uuid}&pageSize=50`, null, pin)).b.result.data;
for (const s of sh) {
  const sum = (await call('GET', `pos/shifts/${s.uuid}/summary`, null, pin)).b.result;
  const rows = sum.byCashier.map(c => `${c.userName}:${c.orderCount}${c.uuid === '00000000-0000-0000-0000-000000000000' ? '(sessionless)' : ''}`).join(' | ');
  console.log(s.shiftNumber, s.status, 'orders', s.orderCount, '=>', rows);
}
