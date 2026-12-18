import { call, login } from './api.mjs';
import fs from 'node:fs';
const seed = JSON.parse(fs.readFileSync('seed.json', 'utf8'));
const t = await login('admin@e2epharmacy.test', 'E2e@Pharma2026');
const have = (await call('GET', `pos/stores/${seed.store.uuid}/terminals`, null, t)).body.result.map(x => x.code);
for (let i = 2; i <= 8; i++) {
    const code = `T${i}`;
    if (have.includes(code)) continue;
    const r = await call('POST', `pos/stores/${seed.store.uuid}/terminals`, { code, name: `Till ${i}` }, t);
    console.log(code, r.status);
}
const all = (await call('GET', `pos/stores/${seed.store.uuid}/terminals`, null, t)).body.result;
seed.terminals = Object.fromEntries(all.map(x => [x.code, x.uuid]));
fs.writeFileSync('seed.json', JSON.stringify(seed, null, 2));
console.log(Object.keys(seed.terminals).join(' '));
