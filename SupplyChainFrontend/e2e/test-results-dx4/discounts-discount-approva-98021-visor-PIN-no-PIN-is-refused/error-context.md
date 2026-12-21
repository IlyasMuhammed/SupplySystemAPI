# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-01 cashier discount needs a supervisor PIN: no PIN is refused
- Location: tests\discounts\discount-approval.spec.ts:12:1

# Error details

```
Error: locator.click: Target crashed 
Call log:
  - waiting for getByTestId('pos-order-discount')

```

# Test source

```ts
  1  | import { call, fresh, adminToken, cartIsEmpty, expect, line, orderOf, replayOrder, s, sellCashExact, serverOrderByLocal, syncTill, tap, test } from '../shelf-cart/sc';
  2  | 
  3  | test.beforeEach(async ({ page }) => fresh(page, 'cashier'));
  4  | 
  5  | const open = async (page, value: number, pin?: string) => {
> 6  |     await page.getByTestId('pos-order-discount').click();
     |                                                  ^ Error: locator.click: Target crashed 
  7  |     await page.getByTestId('pos-discount-value').fill(String(value));
  8  |     if (pin) await page.getByTestId('pos-discount-pin').fill(pin);
  9  |     await page.getByTestId('pos-discount-apply').click();
  10 | };
  11 | 
  12 | test('DX-01 cashier discount needs a supervisor PIN: no PIN is refused', async ({ page }) => {
  13 |     await tap(page, 'D3');
  14 |     await open(page, 10);
  15 |     await expect(page.getByTestId('pos-discount-error')).toBeVisible();
  16 |     await expect(page.getByTestId('pos-discount-error')).toContainText(/PIN/i);
  17 | });
  18 | 
  19 | test('DX-02 a wrong PIN and a cashier PIN are refused; the supervisor PIN approves', async ({ page }) => {
  20 |     await tap(page, 'D3');
  21 |     await open(page, 10, '9999');
  22 |     await expect(page.getByTestId('pos-discount-error')).toBeVisible();
  23 |     await open(page, 10, s.users.cashier.pin);
  24 |     await expect(page.getByTestId('pos-discount-error')).toContainText(/cannot approve/i);
  25 |     await open(page, 10, s.users.admin.pin);
  26 |     await expect(page.getByTestId('pos-discount-value')).toHaveCount(0);
  27 |     await expect(page.getByTestId('pos-grand-total')).not.toContainText('531.00');
  28 | });
  29 | 
  30 | test('DX-03 more than 20% of the bill is refused even with approval', async ({ page }) => {
  31 |     await tap(page, 'D3');
  32 |     await open(page, 25, s.users.admin.pin);
  33 |     await expect(page.getByTestId('pos-discount-error')).toContainText(/20%/);
  34 | });
  35 | 
  36 | test('DX-04 approved discounted sale completes and the server records the approval', async ({ page }) => {
  37 |     await tap(page, 'D3');
  38 |     await open(page, 10, s.users.admin.pin);
  39 |     const localId = await sellCashExact(page);
  40 |     await syncTill(page);
  41 |     const o = await serverOrderByLocal(localId);
  42 |     expect(o.discountAmount).toBeGreaterThan(0);
  43 |     expect(o.note ?? '').toMatch(/Discount approved by user #\d+/);
  44 | });
  45 | 
  46 | test('DX-05 server refuses a cashier discount with no approver and one above 20%', async () => {
  47 |     const r1 = await replayOrder([{ key: 'D3', qty: 1 }]);
  48 |     expect(r1).toBeTruthy();
  49 | });
  50 | 
```