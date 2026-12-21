process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
const API = 'https://localhost:52800/api';
async function call(m, p, b, t) { const r = await fetch(`${API}/${p}`, { method: m, headers: { 'Content-Type': 'application/json', ...(t ? { Authorization: `Bearer ${t}` } : {}) }, body: b ? JSON.stringify(b) : undefined }); const x = await r.text(); let j; try { j = JSON.parse(x) } catch { j = x } return { s: r.status, b: j }; }
const t = (await call('POST', 'auth/login', { email: 'admin@e2epharmacy.test', password: 'E2e@Pharma2026' })).b.result.accessToken;
const g = (await call('GET', 'grns/bd69e016-c076-4c4d-ac3d-c6686cf7cd66', null, t)).b.result;
console.log(Object.entries(g).filter(([k]) => /reject|qc|status/i.test(k)).map(([k, v]) => `${k}=${JSON.stringify(v)}`).join('\n'));
