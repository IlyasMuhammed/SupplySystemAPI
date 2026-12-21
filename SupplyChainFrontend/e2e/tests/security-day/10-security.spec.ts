import { test as plain, expect as pexpect } from '@playwright/test';
import { call, login } from '../api';
import { seed } from '../till';
import { expect, test as till } from './fixture';
import { adminTok, ensureSetup, hasState, pinToken, state, termUuid } from './se';
import { addToCart, cashExact, emptyCart, goTo, openShiftAndSell, pinIn, serverOrder } from './ui';

const s = seed();
const PW = 'E2e@Pharma2026';
// The platform admin (a user of another organisation) is only used for READ-ONLY discovery of other organisations' ids.
// Its credentials come from the environment (E2E_ROOT_EMAIL / E2E_ROOT_PASSWORD); nothing is stored in the repo.
const ROOT = { email: process.env.E2E_ROOT_EMAIL ?? '', password: process.env.E2E_ROOT_PASSWORD ?? '' };

let root = '';
const foreign: { stores: any[]; customers: any[]; orders: any[]; terminal?: any } = { stores: [], customers: [], orders: [] };

plain.beforeAll(async () => {
    plain.setTimeout(600_000);
    if (!hasState()) await ensureSetup();
    if (!ROOT.email) {
        // No platform-admin credentials: fall back to ids of other organisations' stores/terminals read earlier (read-only discovery).
        foreign.stores = [
            { code: 'A4410804', name: 'A44 Live Store', uuid: '17844737-6116-4019-97fe-f7c417c68d8f', terminalCount: 1 },
            { code: 'CM1', name: 'Shop Counter', uuid: 'd7f5b673-ea58-487a-9d3f-3489a4d7927f', terminalCount: 1 },
            { code: 'NP1', name: 'Counter', uuid: '8551ea67-76d6-48fd-9d1e-7596509bd4c8', terminalCount: 1 },
            { code: 'PH1', name: 'Main Counter', uuid: '70a85bec-5ebd-4ad6-8bc0-eef8f7f03dd4', terminalCount: 2 },
            { code: 'PB-01', name: 'Punjab Pharmacy - Main Store', uuid: '0f6e429d-8fbb-4a23-a9a9-0d3cc061489a', terminalCount: 2 }
        ];
        foreign.terminal = { uuid: 'c46de8d4-c113-4746-812c-917ccb9dd0fd' };
        return;
    }
    root = await login(ROOT.email, ROOT.password);
    const st = await call('GET', 'pos/stores?pageSize=50', undefined, root);
    foreign.stores = (st.body.result?.data ?? []).filter((x: any) => ['A4410804','CM1','NP1','PH1','PB-01'].includes(x.code)); // root sees every org incl. sibling agents' E2EPHARMA stores (e.g. RT-BR): only known other-org stores count as foreign
    const cu = await call('GET', 'customers?pageSize=50', undefined, root);
    foreign.customers = (cu.body.result?.data ?? []).filter((c: any) => !/^E2E|^BO /i.test(c.name ?? ''));
    const od = await call('GET', 'pos/orders?pageSize=30', undefined, root);
    foreign.orders = (od.body.result?.data ?? []).filter((o: any) => o.storeName !== 'E2E Pharmacy');
    const withTerm = foreign.stores.find((x: any) => x.terminalCount > 0 && x.code === 'CM1') ?? foreign.stores.find((x: any) => x.terminalCount > 0);
    if (withTerm) foreign.terminal = (await call('GET', `pos/stores/${withTerm.uuid}/terminals`, undefined, root)).body.result?.[0];
    console.log(`foreign stores=${foreign.stores.length} customers=${foreign.customers.length} orders=${foreign.orders.length} terminal=${foreign.terminal?.uuid}`);
});

const E2E_ADMIN = async () => login(s.admin, PW);
const E2E_CASHIER = async () => login(s.users.cashier.email, PW);
const needRoot = () => plain.skip(!root, 'set E2E_ROOT_EMAIL / E2E_ROOT_PASSWORD to run the cross-tenant probes');

// ── N-01 tenant isolation ─────────────────────────────────────────────────────────────────────────────────────────────
plain('N-01a E2EPHARMA admin and cashier cannot see another organisation\'s stores, terminals, sync data', async () => {
    pexpect(foreign.stores.length, 'no other-org store visible to the platform admin').toBeGreaterThan(0);
    for (const tok of [await E2E_ADMIN(), await E2E_CASHIER()]) {
        const list = await call('GET', 'pos/stores?pageSize=100', undefined, tok);
        pexpect([200, 403]).toContain(list.status); // cashier lacks store management (N-04)
        const codes = (list.body.result?.data ?? []).map((x: any) => x.code);
        for (const f of foreign.stores) pexpect(codes, `store ${f.code} leaked into the list`).not.toContain(f.code);
        for (const f of foreign.stores.slice(0, 4)) {
            const one = await call('GET', `pos/stores/${f.uuid}`, undefined, tok);
            pexpect([403, 404], `GET store ${f.code}`).toContain(one.status);
            const terms = await call('GET', `pos/stores/${f.uuid}/terminals`, undefined, tok);
            pexpect([200, 403, 404]).toContain(terms.status);
            if (terms.status === 200) pexpect(terms.body.result ?? []).toHaveLength(0);
        }
        if (foreign.terminal) {
            for (const path of ['config', 'catalog', 'stock', 'customers']) {
                const r = await call('GET', `pos/sync/${path}?terminalUuid=${foreign.terminal.uuid}&limit=20`, undefined, tok);
                pexpect([403, 404], `sync/${path} of a foreign terminal`).toContain(r.status);
            }
            const sh = await call('GET', `pos/terminals/${foreign.terminal.uuid}/shifts/current`, undefined, tok);
            pexpect([403, 404, 200]).toContain(sh.status);
            if (sh.status === 200) pexpect(sh.body.result ?? null, 'foreign shift leaked').toBeNull();
        }
    }
});

plain('N-01b foreign orders, customers and stock are 404/empty for E2EPHARMA users', async () => {
    needRoot();
    const tok = await E2E_ADMIN();
    for (const o of foreign.orders.slice(0, 3)) {
        const r = await call('GET', `pos/orders/${o.uuid}`, undefined, tok);
        pexpect([403, 404], `order ${o.orderNumber}`).toContain(r.status);
    }
    const mine = await call('GET', 'pos/orders?pageSize=100', undefined, tok);
    pexpect(mine.status).toBe(200);
    const foreignIds = new Set(foreign.orders.map((o: any) => o.uuid));
    for (const o of mine.body.result?.data ?? []) pexpect(foreignIds.has(o.uuid), `order ${o.orderNumber} from another org in my list`).toBe(false);
    for (const c of foreign.customers.slice(0, 3)) {
        const r = await call('GET', `customers/${c.uuid}`, undefined, tok);
        pexpect([403, 404], `customer ${c.name}`).toContain(r.status);
        const sc = await call('GET', `pos/customers/${c.uuid}/credit`, undefined, tok);
        pexpect([403, 404], 'foreign customer credit').toContain(sc.status);
    }
    const list = await call('GET', 'customers?pageSize=200', undefined, tok);
    const ids = new Set((list.body.result?.data ?? []).map((c: any) => c.uuid));
    for (const c of foreign.customers) pexpect(ids.has(c.uuid), `customer ${c.name} in my list`).toBe(false);
    const fp = await call('GET', 'products?pageSize=30', undefined, root);
    const mineProd = new Set(Object.values(s.products).map((p: any) => p.productUuid));
    const own = await call('GET', 'products?pageSize=500', undefined, tok);
    const ownIds = new Set((own.body.result?.data ?? []).map((p: any) => p.uuid));
    const foreignProd = (fp.body.result?.data ?? []).find((p: any) => !mineProd.has(p.uuid) && !ownIds.has(p.uuid) && !/^SE |^BO|^E2E/.test(p.name));
    if (foreignProd) {
        const r = await call('GET', `products/${foreignProd.id}`, undefined, tok);
        pexpect([403, 404], 'foreign product detail').toContain(r.status);
        const b = await call('GET', `pharmacy/batches?productUuid=${foreignProd.uuid}&warehouseUuid=${s.warehouse.uuid}`, undefined, tok);
        pexpect([200, 403, 404]).toContain(b.status);
        if (b.status === 200) pexpect(b.body.result?.batches ?? []).toHaveLength(0);
    }
});

plain('N-01c E2EPHARMA users cannot void a foreign order or sync into a foreign terminal', async () => {
    const tok = await E2E_ADMIN();
    if (foreign.orders.length) {
        const v = await call('PATCH', `pos/orders/${foreign.orders[0].uuid}/void`, { reason: 'probe' }, tok);
        pexpect([403, 404], 'void foreign order').toContain(v.status);
    }
    const bogus = await call('POST', 'pos/orders/sync', { terminalUuid: foreign.terminal?.uuid ?? s.terminals.T1, shiftUuid: foreign.terminal?.uuid, lines: [] }, tok);
    pexpect(bogus.status, 'sync into a foreign terminal').toBeGreaterThanOrEqual(400);
    pexpect(bogus.status).toBeLessThan(500);
});

// ── N-02 pharmacy data only to pharmacy tills ─────────────────────────────────────────────────────────────────────
plain('N-02 pharmacy catalogue/stock payload carries medicine+batches; other orgs\' payload never does', async () => {
    needRoot();
    const pin = await pinToken(s.users.admin.pin);
    const mine = await call('GET', `pos/sync/catalog?terminalUuid=${termUuid()}&limit=1000`, undefined, pin);
    pexpect(mine.status).toBe(200);
    const myItems: any[] = mine.body.result.items;
    pexpect(myItems.filter(i => i.genericName).length, 'the pharmacy till gets medicine details').toBeGreaterThan(5);
    const myStock = await call('GET', `pos/sync/stock?terminalUuid=${termUuid()}`, undefined, pin);
    pexpect(myStock.body.result.items.some((x: any) => (x.batches ?? []).length > 0), 'pharmacy gets batches').toBe(true);
    pexpect(myItems.some(i => /Verification Test Laptop/i.test(i.name)), 'another org\'s product in my catalogue').toBe(false);

    const mineAll = new Set<string>(Object.values(s.products).map((p: any) => p.variantUuid));
    for (const k of Object.values(state().products as Record<string, any>)) mineAll.add((k as any).variantUuid);
    pexpect(foreign.terminal, 'a non-pharmacy terminal to compare against').toBeTruthy();
    let seen = 0;
    const leaked: string[] = [];
    for (const f of foreign.stores.filter((x: any) => x.terminalCount > 0 && !/pharm|PH1|PB-01/i.test(`${x.name}${x.code}`)).slice(0, 3)) {
        const t = (await call('GET', `pos/stores/${f.uuid}/terminals`, undefined, root)).body.result?.[0];
        if (!t) continue;
        let since = '';
        for (let page = 0; page < 6; page++) {
            const r = await call('GET', `pos/sync/catalog?terminalUuid=${t.uuid}&limit=1000${since ? `&since=${encodeURIComponent(since)}` : ''}`, undefined, root);
            if (r.status !== 200) break;
            for (const i of r.body.result.items) {
                if (mineAll.has(i.variantUuid)) continue;
                seen++;
                if (i.genericName || i.strength || i.dosageForm || i.matchKey) leaked.push(`${f.code}:${i.name}`);
            }
            if (!r.body.result.hasMore) break;
            since = r.body.result.nextSince;
        }
        const st = await call('GET', `pos/sync/stock?terminalUuid=${t.uuid}`, undefined, root);
        for (const row of st.body.result?.items ?? []) {
            if (mineAll.has(row.variantUuid)) continue;
            if ((row.batches ?? []).length) leaked.push(`${f.code}:batches:${row.variantUuid}`);
        }
    }
    console.log(`N-02 non-pharmacy rows inspected: ${seen}`);
    pexpect(leaked, 'medicine data / batches in a non-pharmacy payload').toEqual([]);
});

// ── N-03 / N-04 / N-05 ────────────────────────────────────────────────────────────────────────────────────────────────
plain('N-03 api/pos/* without a token is 401 (and so is a garbage or expired token)', async () => {
    const t = termUuid();
    const calls: [string, string, unknown?][] = [
        ['GET', `pos/sync/config?terminalUuid=${t}`], ['GET', `pos/sync/catalog?terminalUuid=${t}`], ['GET', `pos/sync/stock?terminalUuid=${t}`],
        ['GET', `pos/sync/customers?terminalUuid=${t}`], ['GET', `pos/sync/users?terminalUuid=${t}`], ['GET', 'pos/orders'], ['GET', 'pos/stores'],
        ['POST', 'pos/orders/sync', { lines: [] }], ['POST', 'pos/orders/sync/batch', { orders: [] }], ['GET', 'pos/customers/by-phone?phone=03001234567'],
        ['POST', 'pos/customers/quick', { name: 'x', phone: '03999800001' }], ['POST', `pos/terminals/${t}/shifts`, { openingFloat: 1 }],
        ['GET', `pos/terminals/${t}/shifts/current`], ['POST', 'pos/auth/pin', { terminalUuid: t, pin: '1234' }], ['GET', 'pos/credit-notes'],
        ['POST', `pos/terminals/${t}/unbind`, {}], ['PUT', `pos/stores/${s.store.uuid}/staff/1`, { posRole: 'CASHIER', pin: '9999' }]
    ];
    for (const [m, p, b] of calls) pexpect((await call(m, p, b)).status, `${m} ${p} without token`).toBe(401);
    for (const bad of ['garbage', 'eyJhbGciOiJIUzI1NiJ9.eyJleHAiOjF9.x']) {
        for (const [m, p, b] of calls.slice(0, 6)) pexpect((await call(m, p, b, bad)).status, `${m} ${p} bad token`).toBe(401);
    }
});

plain('N-04 a cashier cannot manage stores, terminals or staff (403)', async () => {
    const web = await E2E_CASHIER();
    const pin = await pinToken(s.users.cashier.pin);
    const probes: [string, string, unknown?][] = [
        ['POST', 'pos/stores', { code: 'SE-NOPE', name: 'SE should not exist', warehouseUuid: s.warehouse.uuid, timezone: 'Asia/Karachi', country: 'PK' }],
        ['PUT', `pos/stores/${s.store.uuid}`, { name: 'hacked' }],
        ['POST', `pos/stores/${s.store.uuid}/terminals`, { code: 'SE-NOPE', name: 'x' }],
        ['PUT', `pos/stores/${s.store.uuid}/staff/${s.users.cashier.userId}`, { posRole: 'SUPERVISOR', pin: '5555' }],
        ['DELETE', `pos/stores/${s.store.uuid}/staff/${s.users.cashier.userId}`],
        ['GET', `pos/stores/${s.store.uuid}/staff`],
        ['PUT', `pos/terminals/${termUuid()}`, { name: 'hacked' }],
        ['POST', `pos/terminals/${termUuid()}/unbind`, {}],
        ['POST', `pos/terminals/${termUuid()}/force-logout`, {}],
        ['POST', `pos/terminals/${termUuid()}/unlock`, {}]
    ];
    for (const [label, tok] of [['web login', web], ['pin token', pin]] as const) {
        for (const [m, p, b] of probes) {
            const r = await call(m, p, b, tok);
            pexpect([403], `${label}: ${m} ${p} -> ${r.status} ${JSON.stringify(r.body).slice(0, 120)}`).toContain(r.status);
        }
    }
    const stillThere = await call('GET', `pos/stores/${s.store.uuid}`, undefined, await E2E_ADMIN());
    pexpect(stillThere.body.result.name).toBe('E2E Pharmacy');
});

plain('N-05 customer lookup / quick-add need the POS selling permission', async () => {
    const norole = await login(s.users.norole.email, PW);
    pexpect((await call('GET', 'pos/customers/by-phone?phone=03001234567', undefined, norole)).status, 'by-phone as a user without POS rights').toBe(403);
    pexpect((await call('POST', 'pos/customers/quick', { name: 'E2E SE norole', phone: '03999800099' }, norole)).status, 'quick-add as a user without POS rights').toBe(403);
    const after = await call('GET', 'pos/customers/by-phone?phone=03999800099', undefined, await E2E_ADMIN());
    pexpect(after.body.result ?? null, 'nothing was created').toBeNull();
    // Cashiers (OrderCreate) may look up and add - by design the same permission as selling (G-18 has no separate right).
    const cash = await pinToken(s.users.cashier.pin);
    const ok1 = await call('GET', 'pos/customers/by-phone?phone=03001234567', undefined, cash);
    pexpect(ok1.status).toBe(200);
    pexpect(ok1.body.result?.name).toBe('E2E Ali Khan');
    pexpect((await call('GET', `pos/sync/customers?terminalUuid=${termUuid()}`, undefined, norole)).status).toBe(403);
});

// ── N-06 PIN never in responses ───────────────────────────────────────────────────────────────────────────────────────
plain('N-06a PIN sign-in and staff list never return a PIN; hashes only go to the bound device', async () => {
    const adm = await E2E_ADMIN();
    const pinRes = await call('POST', 'pos/auth/pin', { terminalUuid: termUuid(), pin: s.users.cashier.pin }, adm);
    pexpect(pinRes.status).toBe(200);
    const text = JSON.stringify(pinRes.body);
    pexpect(text).not.toMatch(/"pin"\s*:/i);
    pexpect(text).not.toMatch(/pinhash|posPinHash|passwordHash/i);
    pexpect(text, 'the PIN digits appear as a value').not.toContain('"1234"');
    const staff = await call('GET', `pos/stores/${s.store.uuid}/staff`, undefined, adm);
    pexpect(staff.status).toBe(200);
    const st = JSON.stringify(staff.body);
    pexpect(st).not.toMatch(/"pin"\s*:\s*"/i);
    pexpect(st).not.toMatch(/pinhash|posPinHash|AQAAAA/i);
    for (const p of ['4321', '1234']) pexpect(st).not.toContain(`"${p}"`);
    const bad = await call('POST', 'pos/auth/pin', { terminalUuid: termUuid(), pin: '0000' }, adm);
    pexpect(bad.status).toBeGreaterThanOrEqual(400);
    pexpect(JSON.stringify(bad.body)).not.toMatch(/1234|4321/);
    const pt = await pinToken(s.users.admin.pin);
    pexpect((await call('GET', `pos/sync/users?terminalUuid=${termUuid()}`, undefined, pt)).status, 'sync/users without the device header').toBe(403);
    const r = await fetch(`${process.env.E2E_API_URL ?? 'https://localhost:52800/api'}/pos/sync/users?terminalUuid=${termUuid()}`, { headers: { Authorization: `Bearer ${pt}`, 'X-Pos-Device': '11111111-2222-3333-4444-555555555555' } });
    pexpect(r.status, 'sync/users with somebody else\'s device id').toBe(403);
});

till('N-06b the till\'s own network traffic never carries a PIN', async ({ page }) => {
    const bodies: string[] = [];
    page.on('response', async resp => {
        const u = resp.url();
        if (!u.includes('/api/')) return;
        try { bodies.push(`${resp.request().method()} ${u}\n${await resp.text()}`); } catch { /* streamed */ }
    });
    await pinIn(page, 'admin');
    await openShiftAndSell(page);
    await emptyCart(page);
    await goTo(page, 'History');
    await page.waitForTimeout(3000);
    console.log(`N-06b responses seen: ${bodies.length}, sync/users: ${bodies.filter(b => b.includes('/pos/sync/users')).length}`);
    for (const b of bodies) {
        if (b.includes('/pos/sync/users')) {
            pexpect(b, 'plain PIN in sync/users').not.toMatch(/"pin"\s*:/i);
            pexpect(b).not.toContain('"4321"');
            pexpect(b).not.toContain('"1234"');
            continue;
        }
        pexpect(b, 'PIN digits in a response').not.toMatch(/"pin"\s*:\s*"?\d{4}/i);
        pexpect(b).not.toMatch(/pinHash/i);
    }
    const dump = await page.evaluate(() => JSON.stringify({ l: { ...localStorage }, s: { ...sessionStorage } }));
    pexpect(dump).not.toMatch(/"pin"\s*:\s*"\d{4}"/i);
});

// ── N-07 input safety ─────────────────────────────────────────────────────────────────────────────────────────────────
const XSS_NAME = `<script>window.__xss=1</script> O'Brien "Q" <img src=x onerror=window.__xss=2>`;
const rnd = () => String(Math.floor(10000 + Math.random() * 89999));

plain('N-07a quick-add API: hostile names are stored as plain text, hostile phones never 500', async () => {
    const tok = await pinToken(s.users.cashier.pin);
    const phone = `039998${rnd()}`;
    const r = await call('POST', 'pos/customers/quick', { name: XSS_NAME, phone }, tok);
    pexpect(r.status, JSON.stringify(r.body).slice(0, 200)).toBe(200);
    const back = await call('GET', `pos/customers/by-phone?phone=${phone}`, undefined, tok);
    pexpect(back.body.result?.name).toBe(XSS_NAME);
    for (const bad of [`0399980'; DROP TABLE x;--`, `<script>1</script>`, `03999 80"1`, '0'.repeat(300), '   ']) {
        const x = await call('POST', 'pos/customers/quick', { name: 'E2E SE hostile', phone: bad }, tok);
        pexpect(x.status, `phone ${JSON.stringify(bad).slice(0, 40)} -> ${JSON.stringify(x.body).slice(0, 150)}`).toBeLessThan(500);
    }
    const lookup = await call('GET', `pos/customers/by-phone?phone=${encodeURIComponent(`' OR 1=1 --`)}`, undefined, tok);
    pexpect(lookup.status).toBeLessThan(500);
    pexpect(lookup.body.result ?? null, 'SQL-ish phone must not match a customer').toBeNull();
    const huge = await call('POST', 'pos/customers/quick', { name: 'x'.repeat(5000), phone: `039998${rnd()}` }, tok);
    pexpect(huge.status).toBeLessThan(500);
});

till('N-07b a customer named with script/quotes is shown as text on the till and nothing executes', async ({ page }) => {
    await pinIn(page, 'admin'); // supervisor opens the shift if needed
    await openShiftAndSell(page);
    await emptyCart(page);
    await page.evaluate(() => { (window as any).__xss = undefined; });
    const phone = `039998${rnd()}`;
    await page.getByTestId('pos-customer').click();
    await page.getByTestId('pos-customer-search').fill(phone);
    await page.getByTestId('pos-customer-new-name').fill(XSS_NAME);
    await page.getByTestId('pos-customer-add-save').click();
    await expect(page.getByTestId('pos-customer')).toContainText('O\'Brien', { timeout: 90_000 });
    await expect(page.getByTestId('pos-customer')).toContainText('<script>');
    pexpect(await page.evaluate(() => (window as any).__xss), 'script from a customer name executed').toBeUndefined();
    pexpect(await page.locator('.cart-head script, p-dialog script').count()).toBe(0);
    pexpect(await page.locator('img[src="x"]').count()).toBe(0);
    await addToCart(page, state().products.SE3);
    await page.getByRole('button', { name: 'Note' }).click();
    await page.locator('p-dialog textarea').fill(`</div><script>window.__xss=3</script>'"`);
    await page.getByRole('button', { name: 'Save' }).click();
    const sale = await cashExact(page);
    pexpect(await page.evaluate(() => (window as any).__xss)).toBeUndefined();
    await expect(page.getByTestId('receipt-paper')).toContainText('O\'Brien');
    const order = await serverOrder(sale);
    pexpect(order.customerName).toBe(XSS_NAME);
    await goTo(page, 'History');
    await page.waitForTimeout(3000);
    pexpect(await page.evaluate(() => (window as any).__xss)).toBeUndefined();
    await goTo(page, 'Sell');
    await page.getByTestId('pos-customer').click();
    await page.getByTestId('pos-customer-search').fill(phone);
    await expect(page.getByRole('dialog').getByText('O\'Brien').first()).toBeVisible({ timeout: 60_000 });
    await expect(page.getByTestId('pos-customer-add')).toHaveCount(0);
    await page.keyboard.press('Escape');
});

// ── N-08 token expiry mid-sale ────────────────────────────────────────────────────────────────────────────────────────
till('N-08 the access token is rejected mid-sale: silent refresh, the sale is not lost', async ({ page }) => {
    await pinIn(page, 'admin');
    await openShiftAndSell(page);
    await emptyCart(page);
    if (!(await page.getByTestId('pos-customer').innerText()).includes('Walk-in')) await page.getByRole('button', { name: 'Back to walk-in' }).click();
    let rejected = 0, refreshed = 0;
    await page.route('**/api/pos/orders/sync**', async route => {
        if (rejected < 1) { rejected++; await route.fulfill({ status: 401, contentType: 'application/json', body: JSON.stringify({ success: false, message: 'Unauthorized' }) }); }
        else await route.continue();
    });
    page.on('request', r => { if (r.url().includes('/api/auth/refresh')) refreshed++; });
    await addToCart(page, state().products.SE2, 2);
    const sale = await cashExact(page); // 2 x 30 = 60 + 18% = 70.80
    await expect(page.getByTestId('receipt-total')).toContainText('70.80');
    const order = await serverOrder(sale);
    console.log(`N-08 rejected=${rejected} refreshRequests=${refreshed}`);
    pexpect(rejected, 'the 401 was injected').toBe(1);
    pexpect(refreshed, 'the till refreshed its token after the 401').toBeGreaterThanOrEqual(1);
    pexpect(order.grandTotal).toBe(70.8);
    const list = await call('GET', `pos/orders?search=${encodeURIComponent(order.orderNumber)}&pageSize=10`, undefined, await adminTok());
    pexpect((list.body.result?.data ?? []).filter((o: any) => o.orderNumber === order.orderNumber)).toHaveLength(1);
    await page.unroute('**/api/pos/orders/sync**');
});
