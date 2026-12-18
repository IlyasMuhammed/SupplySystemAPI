import { call, login } from './api.mjs';
const t = await login(process.env.E2E_ADMIN_EMAIL, process.env.E2E_ADMIN_PASSWORD);
for (let i = 0; i < 30; i++) {
    const r = (await call('GET', 'system/organizations/29f7ed7f-79a0-4de7-8f37-9ca5078337fd/defaults-status', null, t)).body.result;
    console.log(r.status, r.setupStatus, r.categories.map(c => `${c.category}:${c.status}`).join(' '));
    if (r.status !== 'Running') break;
    await new Promise(s => setTimeout(s, 5000));
}
