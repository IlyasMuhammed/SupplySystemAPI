# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\auto-print.spec.ts >> PR-02 auto-print on: prints once when the sale completes, not again on reload or from history
- Location: tests\discounts\auto-print.spec.ts:27:1

# Error details

```
Error: expect(locator).toBeVisible() failed

Locator: getByTestId('pos-pin').or(getByTestId('pos-sell')).or(getByTestId('shift-open'))
Expected: visible
Timeout: 300000ms
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByTestId('pos-pin').or(getByTestId('pos-sell')).or(getByTestId('shift-open')) with timeout 300000ms
  - waiting for getByTestId('pos-pin').or(getByTestId('pos-sell')).or(getByTestId('shift-open'))

```

```yaml
- main:
  - text:  SMS POS Online
  - heading "Choose this device's terminal" [level=1]
  - paragraph: This device is not bound yet. Signed in as E2E Admin.
  - button "Till 1T1 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 1
    - text: T1 · E2E Pharmacy Bound to another device
  - button "Till 2T2 · E2E Pharmacy Use":
    - strong: Till 2
    - text: T2 · E2E Pharmacy Use
  - button "Till 3T3 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 3
    - text: T3 · E2E Pharmacy Bound to another device
  - button "Till 4T4 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 4
    - text: T4 · E2E Pharmacy Bound to another device
  - button "Till 5T5 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 5
    - text: T5 · E2E Pharmacy Bound to another device
  - button "Till 6T6 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 6
    - text: T6 · E2E Pharmacy Bound to another device
  - button "Till 7T7 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 7
    - text: T7 · E2E Pharmacy Bound to another device
  - button "Till 8T8 · E2E Pharmacy Bound to another device" [disabled]:
    - strong: Till 8
    - text: T8 · E2E Pharmacy Bound to another device
  - button "RT Branch TillRB1 · RT Branch Use":
    - strong: RT Branch Till
    - text: RB1 · RT Branch Use
  - button "Refresh"
  - button "Sign out device"
```

# Test source

```ts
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
  145 |         await expect(picker.or(pin)).toBeVisible({ timeout: 200_000 });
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
> 178 |     await expect(pin.or(sell).or(open)).toBeVisible(L);
      |                                         ^ Error: expect(locator).toBeVisible() failed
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