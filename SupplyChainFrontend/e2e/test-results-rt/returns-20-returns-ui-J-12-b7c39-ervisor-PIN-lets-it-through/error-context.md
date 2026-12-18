# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: returns\20-returns-ui.spec.ts >> J-12 UI return above the no-approval limit gets the manager prompt; supervisor PIN lets it through
- Location: tests\returns\20-returns-ui.spec.ts:145:1

# Error details

```
Error: expect(locator).toBeVisible() failed

Locator: getByTestId('pos-terminal-picker').or(getByTestId('pos-pin'))
Expected: visible
Timeout: 90000ms
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByTestId('pos-terminal-picker').or(getByTestId('pos-pin')) with timeout 90000ms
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
  1   | import { Page, test as base, expect } from '@playwright/test';
  2   | import { call, login } from './api';
  3   | import { readFileSync } from 'node:fs';
  4   | import { resolve } from 'node:path';
  5   | 
  6   | export interface Seed { [k: string]: any }
  7   | export const seed = (): Seed => JSON.parse(readFileSync(resolve(__dirname, '..', 'seed.json'), 'utf8'));
  8   | 
  9   | export const TERMINAL = process.env.E2E_TERMINAL ?? 'T1';
  10  | export const ADMIN = { email: 'admin@e2epharmacy.test', password: 'E2e@Pharma2026' };
  11  | 
  12  | /** Signs the device in, binds terminal T1 and lands on the PIN pad (or beyond when already bound). */
  13  | export async function prepareDevice(page: Page, who = ADMIN): Promise<void> {
  14  |     await page.goto('/pos');
  15  |     const device = page.getByTestId('pos-device-login');
  16  |     const pin = page.getByTestId('pos-pin');
  17  |     const picker = page.getByTestId('pos-terminal-picker');
  18  |     await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 90_000 });
  19  |     if (await device.isVisible()) {
  20  |         await page.locator('#pos-email').fill(who.email);
  21  |         await page.locator('#pos-pw').fill(who.password);
  22  |         await page.getByRole('button', { name: 'Sign in' }).click();
> 23  |         await expect(picker.or(pin)).toBeVisible({ timeout: 90_000 });
      |                                      ^ Error: expect(locator).toBeVisible() failed
  24  |     }
  25  |     if (await picker.isVisible()) {
  26  |         await picker.getByRole('button', { name: new RegExp(`${TERMINAL} ·`) }).first().click();
  27  |         await expect(pin).toBeVisible({ timeout: 60_000 });
  28  |     }
  29  | }
  30  | 
  31  | export async function enterPin(page: Page, pin: string): Promise<void> {
  32  |     for (const d of pin) await page.getByTestId(`pin-key-${d}`).click();
  33  |     await page.getByTestId('pin-submit').click();
  34  | }
  35  | 
  36  | /** Device ready → PIN → shift screen or till. */
  37  | export async function signInWithPin(page: Page, pin: string): Promise<void> {
  38  |     await prepareDevice(page);
  39  |     await enterPin(page, pin);
  40  |     await expect(page.getByTestId('pos-shift').or(page.getByTestId('pos-sell'))).toBeVisible({ timeout: 90_000 });
  41  | }
  42  | 
  43  | export async function ensureOpenShift(page: Page, float = 5000): Promise<void> {
  44  |     // A page reload locks the till, so only navigate inside the app.
  45  |     const sell = page.getByTestId('pos-sell');
  46  |     if (await sell.isVisible()) return;
  47  |     const open = page.getByTestId('shift-open');
  48  |     await expect(open.or(sell)).toBeVisible({ timeout: 90_000 });
  49  |     if (await open.isVisible()) {
  50  |         await page.getByTestId('shift-float').fill(String(float));
  51  |         await open.click();
  52  |     }
  53  |     await expect(sell).toBeVisible({ timeout: 90_000 });
  54  | }
  55  | 
  56  | export async function search(page: Page, text: string): Promise<void> {
  57  |     const box = page.getByPlaceholder(/Search name, SKU/);
  58  |     await box.fill(text);
  59  | }
  60  | 
  61  | export async function tile(page: Page, sku: string) {
  62  |     return page.getByTestId(`pos-tile-${sku}`);
  63  | }
  64  | 
  65  | export const toast = (page: Page) => page.locator('.p-toast-message, .p-toast');
  66  | 
  67  | /** One till device per worker (a new browser context would look like a new device and T1 is bound to one). */
  68  | export const test = base.extend<{}, { shared: Page }>({
  69  |     shared: [
  70  |         async ({ browser }, use) => {
  71  |             const s = seed();
  72  |             const token = await login(ADMIN.email, ADMIN.password);
  73  |             await call('POST', `pos/terminals/${(s.terminals ?? { T1: s.terminal.uuid })[TERMINAL]}/unbind`, {}, token);
  74  |             const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
  75  |             const page = await ctx.newPage();
  76  |             await prepareDevice(page);
  77  |             await use(page);
  78  |             await ctx.close();
  79  |         },
  80  |         { scope: 'worker' }
  81  |     ],
  82  |     page: async ({ shared }, use) => {
  83  |         await use(shared);
  84  |     }
  85  | });
  86  | export { expect };
  87  | 
  88  | /** Start of every till test: PIN if locked, shift open, empty cart, search cleared. */
  89  | export async function fresh(page: Page, who: 'admin' | 'cashier' = 'admin'): Promise<void> {
  90  |     const s = seed();
  91  |     const pin = page.getByTestId('pos-pin');
  92  |     const sell = page.getByTestId('pos-sell');
  93  |     await expect(pin.or(sell).or(page.getByTestId('shift-open'))).toBeVisible({ timeout: 90_000 });
  94  |     if (await pin.isVisible()) await enterPin(page, s.users[who].pin);
  95  |     await ensureOpenShift(page);
  96  |     await page.getByTestId('pos-sell').waitFor();
  97  |     for (let i = 0; i < 3 && (await page.getByTestId('pos-clear').isVisible().catch(() => false)); i++) {
  98  |         await page.getByTestId('pos-clear').click();
  99  |         await page.getByTestId('pos-clear').click({ timeout: 1000 }).catch(() => undefined);
  100 |     }
  101 |     await page.keyboard.press('Escape');
  102 |     const box = page.getByPlaceholder(/Search name, SKU/);
  103 |     await box.fill('');
  104 | }
  105 | 
  106 | /** Search and tap the tile of a product (by its seed key, e.g. 'D3'). */
  107 | export async function addProduct(page: Page, key: string): Promise<void> {
  108 |     const p = seed().products[key];
  109 |     await search(page, p.name);
  110 |     await page.getByTestId(`pos-tile-${p.sku}`).click();
  111 | }
  112 | 
  113 | export const money = (n: number) => n.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
  114 | 
```