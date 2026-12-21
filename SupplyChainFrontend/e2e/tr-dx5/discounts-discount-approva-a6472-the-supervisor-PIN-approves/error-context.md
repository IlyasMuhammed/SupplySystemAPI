# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: discounts\discount-approval.spec.ts >> DX-02 a wrong PIN and a cashier PIN are refused; the supervisor PIN approves
- Location: tests\discounts\discount-approval.spec.ts:19:1

# Error details

```
Error: locator.click: Page crashed
Call log:
  - waiting for getByTestId('pos-order-discount')
    - locator resolved to <button type="button" _ngcontent-ng-c3895809990="" data-testid="pos-order-discount" class="pos-btn ng-star-inserted">…</button>
  - attempting click action
    2 × waiting for element to be visible, enabled and stable
      - element is visible, enabled and stable
      - scrolling into view if needed
      - done scrolling
      - <div ng-reflect-ng-class="[object Object]" ng-reflect-ng-style="[object Object]" class="ng-tns-c2196985156-4 p-dialog-mask p-overlay-mask p-overlay-mask-enter ng-star-inserted">…</div> from <p-dialog pc5="" ng-reflect-modal="true" ng-reflect-visible="true" _ngcontent-ng-c3895809990="" ng-reflect-header="Order discount" class="ng-tns-c2196985156-4 ng-star-inserted">…</p-dialog> subtree intercepts pointer events
    - retrying click action
    - waiting 20ms
    2 × waiting for element to be visible, enabled and stable
      - element is visible, enabled and stable
      - scrolling into view if needed
      - done scrolling
      - <div ng-reflect-ng-class="[object Object]" ng-reflect-ng-style="[object Object]" class="ng-tns-c2196985156-4 p-dialog-mask p-overlay-mask p-overlay-mask-enter ng-star-inserted">…</div> from <p-dialog pc5="" ng-reflect-modal="true" ng-reflect-visible="true" _ngcontent-ng-c3895809990="" ng-reflect-header="Order discount" class="ng-tns-c2196985156-4 ng-star-inserted">…</p-dialog> subtree intercepts pointer events
    - retrying click action
      - waiting 100ms
    51 × waiting for element to be visible, enabled and stable
       - element is visible, enabled and stable
       - scrolling into view if needed
       - done scrolling
       - <div ng-reflect-ng-class="[object Object]" ng-reflect-ng-style="[object Object]" class="ng-tns-c2196985156-4 p-dialog-mask p-overlay-mask p-overlay-mask-enter ng-star-inserted">…</div> from <p-dialog pc5="" ng-reflect-modal="true" ng-reflect-visible="true" _ngcontent-ng-c3895809990="" ng-reflect-header="Order discount" class="ng-tns-c2196985156-4 ng-star-inserted">…</p-dialog> subtree intercepts pointer events
     - retrying click action
       - waiting 500ms
    - waiting for element to be visible, enabled and stable
  - element was detached from the DOM, retrying

```

# Test source

```ts
  1  | import { call, fresh, expect, currentShift, s, sellCashExact, serverOrderByLocal, syncTill, tap, test, tillToken, terminalUuid } from '../shelf-cart/sc';
  2  | 
  3  | test.beforeEach(async ({ page }) => fresh(page, 'cashier'));
  4  | 
  5  | const open = async (page, value: number, pin?: string) => {
> 6  |     if (!(await page.getByTestId('pos-discount-value').isVisible())) await page.getByTestId('pos-order-discount').click();
     |                                                  ^ Error: locator.click: Page crashed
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
  41 |     const { order: o } = await serverOrderByLocal(localId);
  42 |     expect(o.discountAmount).toBeGreaterThan(0);
  43 |     expect(o.note ?? '').toMatch(/Discount approved by user #\d+/);
  44 | });
  45 | 
  46 | test('DX-05 server: cashier discount needs an approver with the right, and never above 20%', async () => {
  47 |     const tok = await tillToken('1234');
  48 |     const shift = await currentShift(tok);
  49 |     const d3 = s.products.D3;
  50 |     const sale = (pct: number, approver?: number) => {
  51 |         const localId = `DX-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`;
  52 |         const net = 450 * (1 - pct / 100), total = Math.round(net * 1.18 * 100) / 100;
  53 |         return call('POST', 'pos/orders/sync', {
  54 |             localId, terminalUuid, shiftUuid: shift.uuid, isOffline: false, createdAtLocal: new Date().toISOString(),
  55 |             lines: [{ localLineId: localId + '-1', variantUuid: d3.variantUuid, quantity: 1, unitPrice: 450, discountType: 'NONE', discountValue: 0 }],
  56 |             orderDiscountType: 'PERCENT', orderDiscountValue: pct, discountApproverUserId: approver,
  57 |             payments: [{ localId: localId + '-p', method: 'CASH', amount: total, changeGiven: 0 }], offlineCredit: false
  58 |         }, tok);
  59 |     };
  60 |     const none = await sale(10);
  61 |     expect(none.status).toBe(400);
  62 |     const self = await sale(10, s.users.cashier.userId);
  63 |     expect(self.status).toBe(400);
  64 |     const tooMuch = await sale(25, s.users.admin.userId);
  65 |     expect(tooMuch.status).toBe(400);
  66 |     const ok = await sale(10, s.users.admin.userId);
  67 |     expect(ok.status).toBe(200);
  68 |     expect(ok.body.result.success).toBeTruthy();
  69 | });
  70 | 
```