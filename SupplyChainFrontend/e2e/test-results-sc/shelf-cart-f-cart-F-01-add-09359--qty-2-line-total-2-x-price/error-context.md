# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\f-cart.spec.ts >> F-01 add, plus x2, minus x1: qty 2, line total = 2 x price
- Location: tests\shelf-cart\f-cart.spec.ts:16:1

# Error details

```
Error: expect(locator).toContainText(expected) failed

Locator: getByTestId('pos-line-PRD-2026-00003-1')
Expected substring: "900.00"
Received string:    "Augmentin 625 mg1,062.00 2 × 450.00 2"
Timeout: 120000ms

Call log:
  - Expect "toContainText" getByTestId('pos-line-PRD-2026-00003-1') with timeout 120000ms
  - waiting for getByTestId('pos-line-PRD-2026-00003-1')
    238 × locator resolved to <div _ngcontent-ng-c634939307="" class="line ng-star-inserted" data-testid="pos-line-PRD-2026-00003-1">…</div>
        - unexpected value "Augmentin 625 mg1,062.00 2 × 450.00 2"

```

```yaml
- text: Augmentin 625 mg 1,062.00 2 × 450.00
- button "Less": 
- button "Quantity": "2"
- button "More": 
- button "Line discount": 
- button "Remove": 
```

# Test source

```ts
  1   | 
  2   | import { enterPin, money } from '../till';
  3   | import { call, fresh, SC, adminToken, cartIsEmpty, expect, line, orderOf, qtyBtn, replayOrder, s, sellCashExact, serverOrderByLocal, setQty, syncTill, tap, tile, test, find, nameOf } from './sc';
  4   | 
  5   | test.beforeEach(async ({ page }) => fresh(page));
  6   | 
  7   | const total = (page) => page.getByTestId('pos-grand-total');
  8   | const discount = async (page, target: 'order' | string, value: number, type: '%' | 'Amount' = '%') => {
  9   |     if (target === 'order') await page.getByTestId('pos-order-discount').click();
  10  |     else await line(page, target).getByTestId('pos-line-discount').click();
  11  |     if (type === 'Amount') await page.getByRole('button', { name: 'Amount' }).click();
  12  |     await page.getByTestId('pos-discount-value').fill(String(value));
  13  |     await page.getByTestId('pos-discount-apply').click();
  14  | };
  15  | 
  16  | test('F-01 add, plus x2, minus x1: qty 2, line total = 2 x price', async ({ page }) => {
  17  |     await tap(page, 'D3');
  18  |     await line(page, 'D3').getByTestId('pos-plus').click();
  19  |     await line(page, 'D3').getByTestId('pos-plus').click();
  20  |     await line(page, 'D3').getByTestId('pos-minus').click();
  21  |     await expect(qtyBtn(page, 'D3')).toHaveText('2');
> 22  |     await expect(line(page, 'D3')).toContainText('900.00'); // 2 x 450
      |                                    ^ Error: expect(locator).toContainText(expected) failed
  23  | });
  24  | 
  25  | test('F-02 minus on quantity 1 removes the line and resets the totals', async ({ page }) => {
  26  |     await tap(page, 'D3');
  27  |     await line(page, 'D3').getByTestId('pos-minus').click();
  28  |     await expect(line(page, 'D3')).toHaveCount(0);
  29  |     await cartIsEmpty(page);
  30  |     await expect(total(page)).toContainText('0.00');
  31  |     await expect(page.getByTestId('pos-pay')).toBeDisabled();
  32  | });
  33  | 
  34  | test('F-03 same item added twice is one line with qty 2', async ({ page }) => {
  35  |     await tap(page, 'D3');
  36  |     await tap(page, 'D3');
  37  |     await expect(page.locator('[data-testid^="pos-line-PRD-"]')).toHaveCount(1);
  38  |     await expect(qtyBtn(page, 'D3')).toHaveText('2');
  39  | });
  40  | 
  41  | test('F-04 line discount 10%: net, tax, total recalculated', async ({ page }) => {
  42  |     await tap(page, 'D3');
  43  |     await discount(page, 'D3', 10);
  44  |     await expect(total(page)).toContainText(money(477.9)); // 405 + 18% = 477.90
  45  |     await expect(line(page, 'D3')).toContainText('−45.00');
  46  |     await expect(page.getByTestId('pos-totals')).toContainText(money(72.9)); // tax
  47  | });
  48  | 
  49  | test('F-04b rounding: 3 x 33.33 with 10% line discount rounds half away from zero (till = 106.19)', async ({ page }) => {
  50  |     await tap(page, 'SCK');
  51  |     await setQty(page, 'SCK', 3);
  52  |     await discount(page, 'SCK', 10);
  53  |     // gross 99.99, discount 9.999 -> 10.00, net 89.99, tax 16.1982 -> 16.20, total 106.19
  54  |     await expect(total(page)).toContainText(money(106.19));
  55  | });
  56  | 
  57  | test('F-05 amount discount larger than the line is capped at the gross', async ({ page }) => {
  58  |     await tap(page, 'D3');
  59  |     await discount(page, 'D3', 1000, 'Amount');
  60  |     await expect(line(page, 'D3')).toContainText('−450.00');
  61  |     await expect(total(page)).toContainText('0.00');
  62  |     await expect(page.getByTestId('pos-grand-total')).not.toContainText('-');
  63  | });
  64  | 
  65  | test('F-06 order discount 5% is allocated over the lines (450 + 50 -> 475 + 18% = 560.50)', async ({ page }) => {
  66  |     await tap(page, 'D3');
  67  |     await tap(page, 'D1');
  68  |     await discount(page, 'order', 5);
  69  |     await expect(total(page)).toContainText(money(560.5));
  70  |     await expect(page.getByTestId('pos-totals')).toContainText('25.00'); // 5% of 500
  71  | });
  72  | 
  73  | test('F-07 discount rights of a cashier (no "above the limit -> manager PIN" flow exists)', async ({ page }) => {
  74  |     await page.getByTestId('pos-lock').click();
  75  |     await fresh(page, 'cashier');
  76  |     await expect(page.getByTestId('pos-cashier')).toContainText(/cashier/i);
  77  |     await tap(page, 'D3');
  78  |     const canDiscount = await page.getByTestId('pos-order-discount').count();
  79  |     if (!canDiscount) {
  80  |         test.info().annotations.push({ type: 'finding', description: 'POS_CASHIER has no POS_ORDER_DISCOUNT: discount buttons are hidden for the cashier; there is no manager-authorisation prompt for large discounts (A39 manager auth exists for returns only).' });
  81  |         await expect(page.getByTestId('pos-line-discount')).toHaveCount(0);
  82  |     } else {
  83  |         await discount(page, 'order', 50);
  84  |         await expect(page.getByTestId('manager-auth'), 'APP GAP: a 50% cashier discount does not ask for a manager PIN').toBeVisible({ timeout: 5000 });
  85  |     }
  86  |     // back to the supervisor for the next tests
  87  |     await page.getByTestId('pos-lock').click();
  88  | });
  89  | 
  90  | test('F-08 tax exclusive store: tax added on top (2 x 450 -> 162.00 tax, total 1,062.00)', async ({ page }) => {
  91  |     await tap(page, 'D3');
  92  |     await line(page, 'D3').getByTestId('pos-plus').click();
  93  |     await expect(page.getByTestId('pos-totals')).toContainText('Tax 18%');
  94  |     await expect(page.getByTestId('pos-totals')).not.toContainText('included');
  95  |     await expect(page.getByTestId('pos-totals')).toContainText(money(162));
  96  |     await expect(total(page)).toContainText(money(1062));
  97  | });
  98  | 
  99  | test('F-09 tax inclusive store / F-10 store without a tax code', async () => {
  100 |     test.skip(true, 'Needs a differently configured store; the E2E org has one store (18% exclusive) shared by 7 agents. Covered by pos-calculator.spec.ts (unit). The API also cannot leave a store taxless (falls back to GST18).');
  101 | });
  102 | 
  103 | test('F-11 clear cart: one tap for up to two lines, two taps (armed) for three or more', async ({ page }) => {
  104 |     await tap(page, 'D3');
  105 |     await page.getByTestId('pos-clear').click();
  106 |     await cartIsEmpty(page);
  107 |     for (const k of ['D3', 'D1', 'D8']) await tap(page, k);
  108 |     await page.getByTestId('pos-clear').click();
  109 |     await expect(page.getByTestId('pos-clear')).toContainText(/Tap again to clear/);
  110 |     await expect(page.locator('[data-testid^="pos-line-PRD-"]')).toHaveCount(3);
  111 |     await page.getByTestId('pos-clear').click();
  112 |     await cartIsEmpty(page);
  113 | });
  114 | 
  115 | test('F-12 cart survives a refresh (after the PIN)', async ({ page }) => {
  116 |     await tap(page, 'D3');
  117 |     await tap(page, 'D8');
  118 |     await page.reload();
  119 |     await fresh(page).catch(() => undefined);
  120 |     await expect(line(page, 'D3')).toBeVisible({ timeout: 30_000 });
  121 |     await expect(line(page, 'D8')).toBeVisible();
  122 | });
```