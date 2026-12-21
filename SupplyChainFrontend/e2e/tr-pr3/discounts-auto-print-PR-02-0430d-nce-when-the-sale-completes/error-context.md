# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\auto-print.spec.ts >> PR-02 auto-print on: prints once when the sale completes
- Location: tests\discounts\auto-print.spec.ts:34:1

# Error details

```
Error: expect(received).toBe(expected) // Object.is equality

Expected: 1
Received: undefined

Call Log:
- Timeout 10000ms exceeded while waiting on the predicate
```

# Page snapshot

```yaml
- generic [ref=e2]:
  - banner [ref=e4]:
    - generic [ref=e5]:
      - generic [ref=e6]: 
      - generic [ref=e7]:
        - generic [ref=e8]: E2E Pharmacy
        - generic [ref=e9]: Till 2
    - generic [ref=e10]: Shift open
    - generic [ref=e11]:
      - generic [ref=e12]: 
      - text: Online
    - generic [ref=e13]:
      - generic [ref=e14]: 
      - text: E2E Admin
    - navigation [ref=e15]:
      - link "Sell" [ref=e16] [cursor=pointer]:
        - /url: pos/sell
        - generic [ref=e17]: 
      - link "Shift" [ref=e19] [cursor=pointer]:
        - /url: pos/shift
        - generic [ref=e20]: 
      - link "History" [ref=e22] [cursor=pointer]:
        - /url: pos/history
        - generic [ref=e23]: 
      - link "Settings" [ref=e25] [cursor=pointer]:
        - /url: pos/settings
        - generic [ref=e26]: 
      - button "Lock" [ref=e27] [cursor=pointer]:
        - generic [ref=e28]: 
  - main [ref=e30]:
    - generic [ref=e32]:
      - generic [ref=e33]:
        - generic [ref=e34]: Synced
        - button " Print" [ref=e35] [cursor=pointer]:
          - generic [ref=e36]: 
          - text: Print
        - button " Email" [disabled] [ref=e38]:
          - generic [ref=e39]: 
          - text: Email
        - button " New sale" [ref=e40] [cursor=pointer]:
          - generic [ref=e41]: 
          - text: New sale
      - generic [ref=e42]:
        - generic [ref=e43]: E2E Pharmacy
        - separator [ref=e44]
        - generic [ref=e45]:
          - generic [ref=e46]: No.
          - generic [ref=e47]: POS-PHARM-E2E-20261218-0337
        - generic [ref=e48]:
          - generic [ref=e49]: Date
          - generic [ref=e50]: 18 Dec 2026 21:25
        - generic [ref=e51]:
          - generic [ref=e52]: Till
          - generic [ref=e53]: Till 2
        - generic [ref=e54]:
          - generic [ref=e55]: Cashier
          - generic [ref=e56]: E2E Admin
        - generic [ref=e57]:
          - generic [ref=e58]: Customer
          - generic [ref=e59]: Walk-in customer
        - separator [ref=e60]
        - generic [ref=e61]: Augmentin 625 mg 500 mg + 125 mg · Tablet
        - generic [ref=e62]:
          - generic [ref=e63]: 1 × 450.00
          - generic [ref=e64]: "531.00"
        - separator [ref=e65]
        - generic [ref=e66]:
          - generic [ref=e67]: Subtotal
          - generic [ref=e68]: "450.00"
        - generic [ref=e69]:
          - generic [ref=e70]: Tax 18%
          - generic [ref=e71]: "81.00"
        - generic [ref=e72]:
          - generic [ref=e73]: TOTAL
          - generic [ref=e74]: PKR 531.00
        - separator [ref=e75]
        - generic [ref=e76]:
          - generic [ref=e77]: Cash
          - generic [ref=e78]: "531.00"
```

# Test source

```ts
  1  | import { expect, fresh, tap, test } from '../shelf-cart/sc';
  2  | 
  3  | // Counts window.print() calls (the real print dialog / silent kiosk print is a hardware matter).
  4  | test.beforeEach(async ({ page }) => {
  5  |     await page.addInitScript(() => {
  6  |         (window as any).__prints = 0;
  7  |         window.print = () => { (window as any).__prints++; };
  8  |     });
  9  |     await fresh(page);
  10 | });
  11 | const prints = (page) => page.evaluate(() => (window as any).__prints as number);
  12 | 
  13 | /** Settings -> tick/untick "Print automatically" -> back to the till (no reload: the cart and device stay as they are). */
  14 | async function setAuto(page, on: boolean) {
  15 |     await page.getByRole('link', { name: 'Settings' }).click();
  16 |     const box = page.getByTestId('settings-auto-print');
  17 |     await box.setChecked(on);
  18 |     await expect(box).toBeChecked({ checked: on });
  19 |     await page.getByRole('link', { name: 'Sell' }).click();
  20 |     await expect(page.getByTestId('pos-sell')).toBeVisible();
  21 | }
  22 | 
  23 | test('PR-01 auto-print off: a completed sale does not print by itself, the button does', async ({ page }) => {
  24 |     await setAuto(page, false);
  25 |     await tap(page, 'D3');
  26 |     await page.getByTestId('pos-quick-cash').click();
  27 |     await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
  28 |     await page.waitForTimeout(1500);
  29 |     expect(await prints(page)).toBe(0);
  30 |     await page.getByTestId('receipt-print').click();
  31 |     expect(await prints(page)).toBe(1);
  32 | });
  33 | 
  34 | test('PR-02 auto-print on: prints once when the sale completes', async ({ page }) => {
  35 |     await setAuto(page, true);
  36 |     await tap(page, 'D3');
  37 |     await page.getByTestId('pos-quick-cash').click();
  38 |     await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 300_000 });
> 39 |     await expect.poll(() => prints(page), { timeout: 10_000 }).toBe(1);
     |                                                                ^ Error: expect(received).toBe(expected) // Object.is equality
  40 |     await page.waitForTimeout(1500);
  41 |     expect(await prints(page)).toBe(1);
  42 |     await page.getByTestId('receipt-print').click(); // the button prints one more copy on demand
  43 |     expect(await prints(page)).toBe(2);
  44 |     await setAuto(page, false);
  45 | });
  46 | 
```