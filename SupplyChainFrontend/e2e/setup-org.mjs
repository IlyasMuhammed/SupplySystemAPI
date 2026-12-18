import { call, login } from './api.mjs';
const r = await call('POST', 'auth/accept-invite', { token: 'b870adecd97f4ffeb495fe7e14573f2b', newPassword: 'E2e@Pharma2026' });
console.log('accept', r.status, JSON.stringify(r.body).slice(0, 200));
const t = await login('admin@e2epharmacy.test', 'E2e@Pharma2026');
console.log('logged in', t.length);
const me = await call('GET', 'pos/stores?pageSize=5', null, t); console.log('stores', me.status, JSON.stringify(me.body).slice(0, 300));
const wh = await call('GET', 'warehouses?pageSize=5', null, t); console.log('wh', wh.status, JSON.stringify(wh.body).slice(0, 400));
const st = await call('GET', 'onboarding/setup/state', null, t); console.log('setup', st.status, JSON.stringify(st.body).slice(0, 300));
