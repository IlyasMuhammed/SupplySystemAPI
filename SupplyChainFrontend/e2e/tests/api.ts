process.env.NODE_TLS_REJECT_UNAUTHORIZED = '0';
export const API = process.env.E2E_API_URL ?? 'https://localhost:52800/api';
export async function call(method: string, path: string, body?: unknown, token?: string): Promise<{ status: number; body: any }> {
    const r = await fetch(`${API}/${path}`, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
    const text = await r.text();
    let j: any; try { j = JSON.parse(text); } catch { j = text; }
    return { status: r.status, body: j };
}
export async function login(email: string, password: string): Promise<string> {
    const r = await call('POST', 'auth/login', { email, password });
    if (r.status !== 200) throw new Error(`login ${email}: ${r.status}`);
    return r.body.result.accessToken;
}
