import { call, login } from '../../api.mjs';
import { readFileSync } from 'node:fs';
const s=JSON.parse(readFileSync('../../seed.json','utf8'));
const t=await login('admin@e2epharmacy.test','E2e@Pharma2026');
const r=await call('PUT',`pos/stores/${s.store.uuid}/staff/81`,{posRole:'CASHIER',pin:'2469'},t); console.log(r.status,JSON.stringify(r.body).slice(0,200));
console.log(JSON.stringify(s.terminals));
