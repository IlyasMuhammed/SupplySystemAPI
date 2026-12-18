// Tiny API helper for the E2E scripts: node api.mjs METHOD path [jsonBody]   (token cached in memory per call)
import https from 'node:https';
export const API = process.env.E2E_API_URL ?? 'https://localhost:52800/api';
process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
export async function call(method, path, body, token) {
    const r = await fetch(`${API}/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, body: body ? JSON.stringify(body) : undefined });
    const text = await r.text();
    let j; try { j = JSON.parse(text); } catch { j = text; }
    return { status: r.status, body: j };
}
export async function login(email, password) {
    const r = await call('POST', 'auth/login', { email, password });
    if (r.status !== 200) throw new Error(`login ${email}: ${r.status} ${JSON.stringify(r.body).slice(0, 200)}`);
    return r.body.result.accessToken;
}
if (process.argv[1].endsWith('api.mjs') && process.argv[2]) {
    const t = await login(process.env.E2E_ADMIN_EMAIL, process.env.E2E_ADMIN_PASSWORD);
    const r = await call(process.argv[2], process.argv[3], process.argv[4] ? JSON.parse(process.argv[4]) : undefined, t);
    console.log(r.status, JSON.stringify(r.body).slice(0, +process.env.MAX || 3000));
}
