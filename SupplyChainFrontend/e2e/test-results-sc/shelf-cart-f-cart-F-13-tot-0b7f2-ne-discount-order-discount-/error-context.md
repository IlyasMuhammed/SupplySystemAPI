# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\f-cart.spec.ts >> F-13 totals match the server to the cent (line discount + order discount)
- Location: tests\shelf-cart\f-cart.spec.ts:124:1

# Error details

```
Error: expect(locator).toBeVisible() failed

Locator: getByTestId('pos-terminal-picker').or(getByTestId('pos-pin'))
Expected: visible
Timeout: 200000ms
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByTestId('pos-terminal-picker').or(getByTestId('pos-pin')) with timeout 200000ms
  - waiting for getByTestId('pos-terminal-picker').or(getByTestId('pos-pin'))

```

```yaml
- main:
  - text:  SMS POS Online
  - heading "Sign in this device" [level=1]
  - paragraph: A supervisor or store manager signs in once to connect this device to a terminal. Cashiers then use their PIN.
  - text: Email
  - textbox "Email": admin@e2epharmacy.test
  - text: Password
  - textbox "Password": E2e@Pharma2026
  - paragraph: The server could not be reached.
  - button "Sign in"
```

# Test source

```ts
  45  | }
  46  | /** Batch -> quantity of an SC product, straight from the back office. */
  47  | export async function batchQty(key: string): Promise<Record<string, number>> {
  48  |     const t = await adminToken();
  49  |     const r = await call('GET', `pharmacy/batches?productUuid=${SC[key].productUuid}&warehouseUuid=${warehouseUuid}`, undefined, t);
  50  |     const out: Record<string, number> = {};
  51  |     for (const b of r.body.result?.batches ?? []) out[b.batchNumber] = b.quantity;
  52  |     // a batch that is used up disappears from the list: read it as 0
  53  |     return new Proxy(out, { get: (t, k) => (typeof k === 'string' ? (t[k] ?? 0) : undefined) });
  54  | }
  55  | /** Sends an order straight to the server, the way an offline/stale till would. Exclusive 18% tax on the lines. */
  56  | export async function replayOrder(lines: { key: string; qty: number; price?: number }[], opts: { offline?: boolean } = {}) {
  57  |     const tok = await tillToken('4321');
  58  |     const shift = await currentShift(tok);
  59  |     const subtotal = lines.reduce((a, l) => a + (l.price ?? SC[l.key].price) * l.qty, 0);
  60  |     const total = Math.round(subtotal * 1.18 * 100) / 100;
  61  |     const localId = `sc-replay-${Date.now()}-${Math.random().toString(16).slice(2, 8)}`;
  62  |     const body = {
  63  |         localId, terminalUuid, shiftUuid: shift.uuid, sessionUuid: null, sessionLocalId: null, offlineNumber: null,
  64  |         createdAtLocal: new Date().toISOString(), isOffline: !!opts.offline, customerUuid: null,
  65  |         lines: lines.map((l, i) => ({ localLineId: `${localId}-${i}`, variantUuid: SC[l.key].variantUuid, quantity: l.qty, unitPrice: l.price ?? SC[l.key].price, discountType: 'NONE', discountValue: 0, barcode: null, note: null })),
  66  |         orderDiscountType: 'NONE', orderDiscountValue: 0, note: null,
  67  |         payments: [{ localId: `${localId}-p`, method: 'CASH', amount: total, changeGiven: 0, reference: null }],
  68  |         offlineCredit: false, clientTotals: { subtotal, discountAmount: 0, taxTotal: Math.round(subtotal * 0.18 * 100) / 100, grandTotal: total }
  69  |     };
  70  |     const r = await call('POST', 'pos/orders/sync', body, tok);
  71  |     return { status: r.status, body: r.body, localId, tok };
  72  | }
  73  | export async function orderOf(tok: string, uuid: string) {
  74  |     return (await call('GET', `pos/orders/${uuid}`, undefined, tok)).body.result;
  75  | }
  76  | 
  77  | // ── till helpers ────────────────────────────────────────────────────────────
  78  | export const tile = (page: Page, k: string) => page.getByTestId(`pos-tile-${SC[k]?.sku ?? s.products[k].sku}`);
  79  | export const line = (page: Page, k: string) => page.getByTestId(`pos-line-${SC[k]?.sku ?? s.products[k].sku}`);
  80  | export const qtyBtn = (page: Page, k: string) => line(page, k).getByRole('button', { name: 'Quantity' });
  81  | export const nameOf = (k: string) => SC[k]?.name ?? s.products[k].name;
  82  | export const toastText = (page: Page) => page.locator('.p-toast-message, .p-toast');
  83  | 
  84  | export async function find(page: Page, k: string) {
  85  |     await page.getByPlaceholder(/Search name, SKU/).fill(nameOf(k));
  86  |     return tile(page, k);
  87  | }
  88  | /** Search + tap. */
  89  | export async function tap(page: Page, k: string) {
  90  |     await (await find(page, k)).click();
  91  | }
  92  | export async function setQty(page: Page, k: string, n: number) {
  93  |     await qtyBtn(page, k).click();
  94  |     await page.locator('p-dialog input[type=number]').fill(String(n));
  95  |     await page.getByRole('button', { name: 'OK' }).click();
  96  | }
  97  | export const cartIsEmpty = (page: Page) => expect(page.getByTestId('pos-cart')).toContainText('Tap a product');
  98  | 
  99  | /** Quick-cash the current cart and return the local id of the sale (from the receipt URL). Leaves the till on a fresh sell screen. */
  100 | export async function sellCashExact(page: Page): Promise<string> {
  101 |     await page.getByTestId('pos-quick-cash').click();
  102 |     await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
  103 |     const id = decodeURIComponent(page.url().split('/receipt/')[1].split(/[?#]/)[0]);
  104 |     await page.getByTestId('receipt-new').click();
  105 |     await expect(page.getByTestId('pos-sell')).toBeVisible();
  106 |     return id;
  107 | }
  108 | export async function serverOrderByLocal(localId: string, tries = 20) {
  109 |     const tok = await tillToken('4321');
  110 |     for (let i = 0; i < tries; i++) {
  111 |         const r = await call('GET', `pos/orders/by-local/${encodeURIComponent(localId)}`, undefined, tok);
  112 |         if (r.status === 200 && r.body.result) return { order: r.body.result, tok };
  113 |         await new Promise(res => setTimeout(res, 3000));
  114 |     }
  115 |     throw new Error('order never reached the server: ' + localId);
  116 | }
  117 | /** Settings -> Sync now (or Full sync) -> back to the till (the cart is kept: it lives in a service, not on the page). */
  118 | export async function syncTill(page: Page, full = false) {
  119 |     await page.getByRole('link', { name: 'Settings' }).click();
  120 |     const btn = page.getByTestId(full ? 'settings-full-sync' : 'settings-sync');
  121 |     await btn.click();
  122 |     await page.waitForTimeout(1500);
  123 |     await expect(btn).toBeEnabled({ timeout: 120_000 });
  124 |     await page.getByRole('link', { name: 'Sell' }).click();
  125 |     await expect(page.getByTestId('pos-sell')).toBeVisible();
  126 | }
  127 | export async function reSignIn(page: Page, who: 'admin' | 'cashier') {
  128 |     await enterPin(page, s.users[who].pin);
  129 | }
  130 | 
  131 | // ── own till fixture ────────────────────────────────────────────────────────
  132 | // till.ts picks the terminal button with /\bT2\b/, but the button's accessible name is "Till 2T2 · E2E Pharmacy Use"
  133 | // (no space between "2" and "T2"), so there is no word boundary and the pick times out for every terminal but none matched.
  134 | import { test as base, expect as baseExpect } from '@playwright/test';
  135 | async function prepareDeviceSc(page: Page): Promise<void> {
  136 |     await page.goto('/pos');
  137 |     const device = page.getByTestId('pos-device-login');
  138 |     const pin = page.getByTestId('pos-pin');
  139 |     const picker = page.getByTestId('pos-terminal-picker');
  140 |     await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 200_000 });
  141 |     if (await device.isVisible()) {
  142 |         await page.locator('#pos-email').fill('admin@e2epharmacy.test');
  143 |         await page.locator('#pos-pw').fill('E2e@Pharma2026');
  144 |         await page.getByRole('button', { name: 'Sign in' }).click();
> 145 |         await expect(picker.or(pin)).toBeVisible({ timeout: 200_000 });
      |                                      ^ Error: expect(locator).toBeVisible() failed
  146 |     }
  147 |     if (await picker.isVisible()) {
  148 |         await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
  149 |         await expect(pin).toBeVisible({ timeout: 60_000 });
  150 |     }
  151 | }
  152 | export const test = base.extend<{}, { shared: Page }>({
  153 |     shared: [
  154 |         async ({ browser }, use) => {
  155 |             const token = await adminToken();
  156 |             await call('POST', `pos/terminals/${terminalUuid}/unbind`, {}, token);
  157 |             const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
  158 |             const page = await ctx.newPage();
  159 |             for (let attempt = 1; ; attempt++) {
  160 |                 try { await prepareDeviceSc(page); break; } catch (e) { if (attempt >= 3) throw e; await call('POST', `pos/terminals/${terminalUuid}/unbind`, {}, await adminToken()).catch(() => undefined); }
  161 |             }
  162 |             await use(page);
  163 |             await ctx.close();
  164 |         },
  165 |         { scope: 'worker', timeout: 1_500_000 }
  166 |     ],
  167 |     page: async ({ shared }, use) => { await use(shared); }
  168 | });
  169 | /** The API is slow when 7 agents share it (a login took 111 s once): generous assertion timeout. */
  170 | export const expect = baseExpect.configure({ timeout: 120_000 });
  171 | /** Start of every till test (own copy of till.ts fresh(): same steps, waits sized for a saturated API). */
  172 | export async function fresh(page: Page, who: 'admin' | 'cashier' = 'admin'): Promise<void> {
  173 |     test.setTimeout(900_000);
  174 |     const L = { timeout: 300_000 };
  175 |     const pin = page.getByTestId('pos-pin');
  176 |     const sell = page.getByTestId('pos-sell');
  177 |     const open = page.getByTestId('shift-open');
  178 |     await expect(pin.or(sell).or(open)).toBeVisible(L);
  179 |     for (let attempt = 0; attempt < 4 && (await pin.isVisible()); attempt++) {
  180 |         await page.getByRole('button', { name: 'Clear' }).click().catch(() => undefined);
  181 |         await enterPin(page, s.users[who].pin);
  182 |         // sign-in takes long on a busy API; a 'Wrong PIN' answer (seen after a re-bind) just means: type it again
  183 |         await expect(open.or(sell).or(page.getByText(/Wrong PIN/))).toBeVisible(L);
  184 |     }
  185 |     await expect(open.or(sell)).toBeVisible(L);
  186 |     if (!(await sell.isVisible())) {
  187 |         await page.getByTestId('shift-float').fill('5000');
  188 |         await open.click();
  189 |     }
  190 |     await expect(sell).toBeVisible(L);
  191 |     // a leftover modal (Alternatives, quantity, discount...) would swallow every click below
  192 |     await page.keyboard.press('Escape');
  193 |     await page.waitForTimeout(300);
  194 |     for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) {
  195 |         await page.getByTestId('pos-clear').click();
  196 |         await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined);
  197 |     }
  198 |     await page.keyboard.press('Escape');
  199 |     await page.getByPlaceholder(/Search name, SKU/).fill('');
  200 | }
  201 | 
```