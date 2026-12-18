import { call, login } from './api.mjs';
const s = (await import('node:fs')).readFileSync('seed.json','utf8'); const seed = JSON.parse(s);
let t0=Date.now(); const t = await login('admin@e2epharmacy.test','E2e@Pharma2026'); console.log('login ms',Date.now()-t0);
t0=Date.now(); let r = await call('POST','pos/auth/pin',{terminalUuid:seed.terminal.uuid,pin:'4321'},t); console.log('pin',r.status,Date.now()-t0, JSON.stringify(r.body).slice(0,150));
const tok = r.body.result?.accessToken;
t0=Date.now(); r = await call('GET',`pos/terminals/${seed.terminal.uuid}/shifts/current`,null,tok); console.log('shift',r.status,Date.now()-t0, JSON.stringify(r.body).slice(0,200));
