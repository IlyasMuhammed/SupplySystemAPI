# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\f-cart.spec.ts >> F-12 cart survives a refresh (after the PIN)
- Location: tests\shelf-cart\f-cart.spec.ts:115:1

# Error details

```
Error: expect(locator).toBeVisible() failed

Locator: getByTestId('pos-line-PRD-2026-00003-1')
Expected: visible
Timeout: 30000ms
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByTestId('pos-line-PRD-2026-00003-1') with timeout 30000ms
  - waiting for getByTestId('pos-line-PRD-2026-00003-1')

```

```yaml
- banner:
  - text:  E2E Pharmacy Till 2 Shift open  Online  E2E Admin
  - navigation:
    - link "Sell":
      - /url: /pos/sell
      - text:  Sell
    - link "Shift":
      - /url: /pos/shift
      - text:  Shift
    - link "History":
      - /url: /pos/history
      - text:  History
    - link "Settings":
      - /url: /pos/settings
      - text: 
    - button "Lock":  Lock
- main:
  - region "Products":
    - textbox "Search products":
      - /placeholder: Search name, SKU or scan a barcode  (F2)
    - tablist:
      - tab " Favourites"
      - tab "All"
      - tab "Finished Goods"
      - tab "Medicine"
    - button "Abidol 500 35.00 Paracetamol 500 mg · Tablet  Out of stock"
    - button "AC Plain Item 100.00 494 in stock"
    - button "AC Plain Item B 250.00 498 in stock"
    - button "Augmentin 625 mg 450.00 Amoxicillin + Clavulanic acid 500 mg + 125 mg · Tablet 40 in stock"
    - button "BO Amoxil 250 mg Capsule 90.00 Amoxicillin 250 mg · Capsule 196 in stock"
    - button "BO Aspirin Protect 100 mg 25.00 Aspirin 100 mg · Tablet Exp 6 Jan 2027 8 in stock"
    - button "BO Flagyl 400 mg Tablet 55.00 Metronidazole 400 mg · Tablet 25 in stock"
    - button "BO Lasix 40 mg Tablet 30.00 Furosemide 40 mg · Tablet 40 in stock"
    - button "BO Voltral 50 mg Tablet 70.00 Diclofenac 50 mg · Tablet  Out of stock"
    - button "BO Zyrtec 10 mg Tablet 60.00 Cetirizine 10 mg · Tablet 20 in stock"
    - button "Brufen 400 mg 80.00 Ibuprofen 400 mg · Tablet  Expired"
    - button "Calpol 500 40.00 Paracetamol 500 mg · Tablet 30 in stock"
    - button "Calpol Syrup 120.00 Paracetamol 120 mg/5 ml · Syrup  Out of stock"
    - button "Consultation 500.00 Not stock-tracked"
    - button "Disprin 300 mg 20.00 Aspirin 300 mg · Tablet  Out of stock"
    - button "OF Brufen Test 200.00 OF Generic OF2 10 mg · Tablet 5,998 in stock"
    - button "OF Count 103015 60.00 OF Generic OF4 10 mg · Tablet  Out of stock"
    - button "OF Count 919254 60.00 OF Generic OF4 10 mg · Tablet 5 in stock"
    - button "OF Credit 103015 300.00 OF Generic OF5 10 mg · Tablet 498 in stock"
    - button "OF Credit 919254 300.00 OF Generic OF5 10 mg · Tablet 500 in stock"
    - button "OF Expiring 103015 80.00 OF Generic OF3 10 mg · Tablet  Expired"
    - button "OF Expiring 919254 80.00 OF Generic OF3 10 mg · Tablet Exp 19 Dec 2026 100 in stock"
    - button "OF Fefo 103015 70.00 OF Generic OF6 10 mg · Tablet 49 in stock"
    - button "OF Fefo 919254 70.00 OF Generic OF6 10 mg · Tablet Exp 16 Jan 2027 70 in stock"
    - button "OF Panadol Test 100.00 OF Generic OF1 10 mg · Tablet 5,978 in stock"
    - button "OF Svc 01 10.00 Not stock-tracked"
    - button "OF Svc 02 11.00 Not stock-tracked"
    - button "OF Svc 03 12.00 Not stock-tracked"
    - button "OF Svc 04 13.00 Not stock-tracked"
    - button "OF Svc 05 14.00 Not stock-tracked"
    - button "OF Svc 06 15.00 Not stock-tracked"
    - button "OF Svc 07 16.00 Not stock-tracked"
    - button "OF Svc 08 17.00 Not stock-tracked"
    - button "OF Svc 09 18.00 Not stock-tracked"
    - button "OF Svc 10 19.00 Not stock-tracked"
    - button "OF Svc 11 20.00 Not stock-tracked"
    - button "OF Svc 12 21.00 Not stock-tracked"
    - button "OF Svc 13 22.00 Not stock-tracked"
    - button "OF Svc 14 23.00 Not stock-tracked"
    - button "OF Svc 15 24.00 Not stock-tracked"
    - button "OF Svc 16 25.00 Not stock-tracked"
    - button "OF Svc 17 26.00 Not stock-tracked"
    - button "OF Svc 18 27.00 Not stock-tracked"
    - button "OF Svc 19 28.00 Not stock-tracked"
    - button "OF Svc 20 29.00 Not stock-tracked"
    - button "OF Svc 21 30.00 Not stock-tracked"
    - button "OF Svc 22 31.00 Not stock-tracked"
    - button "OF Svc 23 32.00 Not stock-tracked"
    - button "OF Svc 24 33.00 Not stock-tracked"
    - button "OF Svc 25 34.00 Not stock-tracked"
    - button "OF Svc 26 35.00 Not stock-tracked"
    - button "OF Svc 27 36.00 Not stock-tracked"
    - button "OF Svc 28 37.00 Not stock-tracked"
    - button "OF Svc 29 38.00 Not stock-tracked"
    - button "OF Svc 30 39.00 Not stock-tracked"
    - button "OF Svc 31 40.00 Not stock-tracked"
    - button "OF Svc 32 41.00 Not stock-tracked"
    - button "OF Svc 33 42.00 Not stock-tracked"
    - button "OF Svc 34 43.00 Not stock-tracked"
    - button "OF Svc 35 44.00 Not stock-tracked"
    - button "OF Svc 36 45.00 Not stock-tracked"
    - button "OF Svc 37 46.00 Not stock-tracked"
    - button "OF Svc 38 47.00 Not stock-tracked"
    - button "OF Svc 39 48.00 Not stock-tracked"
    - button "OF Svc 40 49.00 Not stock-tracked"
    - button "OF Svc 41 50.00 Not stock-tracked"
    - button "OF Svc 42 51.00 Not stock-tracked"
    - button "OF Svc 43 52.00 Not stock-tracked"
    - button "OF Svc 44 53.00 Not stock-tracked"
    - button "OF Svc 45 54.00 Not stock-tracked"
    - button "OF Svc 46 55.00 Not stock-tracked"
    - button "OF Svc 47 56.00 Not stock-tracked"
    - button "OF Svc 48 57.00 Not stock-tracked"
    - button "OF Svc 49 58.00 Not stock-tracked"
    - button "OF Svc 50 59.00 Not stock-tracked"
    - button "OF Svc 51 60.00 Not stock-tracked"
    - button "OF Svc 52 61.00 Not stock-tracked"
    - button "OF Svc 53 62.00 Not stock-tracked"
    - button "OF Svc 54 63.00 Not stock-tracked"
    - button "OF Svc 55 64.00 Not stock-tracked"
    - button "OF Svc 56 65.00 Not stock-tracked"
    - button "OF Svc 57 66.00 Not stock-tracked"
    - button "OF Svc 58 67.00 Not stock-tracked"
    - button "OF Svc 59 68.00 Not stock-tracked"
    - button "OF Svc 60 69.00 Not stock-tracked"
    - button "Panadol 500 mg Tablet 50.00 Paracetamol 500 mg · Tablet Exp 16 Jan 2027 70 in stock"
    - button "PY Alpha 100 100.00 PYgenericPY1 10 mg · Tablet 2,966 in stock"
    - button "PY Beta 500 500.00 PYgenericPY2 10 mg · Tablet 2,988 in stock"
    - button "PY Delta 1000 1,000.00 PYgenericPY4 10 mg · Tablet 3,000 in stock"
    - button "PY Gamma 250 250.00 PYgenericPY3 10 mg · Tablet 2,996 in stock"
    - button "RT Batchmed x2kbz69 200.00 RTGenericx2kbz69 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Batchmed x6i5c3wmk 200.00 RTGenericx6i5c3wmk 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Batchmed xj7ht4q7z 200.00 RTGenericxj7ht4q7z 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Batchmed y1q9m5fre 200.00 RTGenericy1q9m5fre 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Batchmed yruzds4w7 200.00 RTGenericyruzds4w7 10 mg · Tablet 48 in stock"
    - button "RT Batchmed zic8gcazy 200.00 RTGenericzic8gcazy 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Batchmed zliomtu9i 200.00 RTGenericzliomtu9i 10 mg · Tablet Exp 16 Jan 2027 55 in stock"
    - button "RT Paracetamol w88kg81 100.00 RTGenericw88kg81 10 mg · Tablet  Out of stock"
    - button "RT Paracetamol x2gdm98 100.00 RTGenericx2gdm98 10 mg · Tablet Exp 16 Jan 2027 400 in stock"
    - button "RT Paracetamol x6bjreogf 100.00 RTGenericx6bjreogf 10 mg · Tablet Exp 16 Jan 2027 398 in stock"
    - button "RT Paracetamol xivy72mw8 100.00 RTGenericxivy72mw8 10 mg · Tablet Exp 16 Jan 2027 3,992 in stock"
    - button "RT Probe w3gas4 100.00 RTGenericw3gas4 10 mg · Tablet Exp 16 Jan 2027 27 in stock"
    - button "RT Swapmed x2o2y16 250.00 RTGenericx2o2y16 10 mg · Tablet 100 in stock"
    - button "RT Swapmed x6swrdk09 250.00 RTGenericx6swrdk09 10 mg · Tablet 100 in stock"
    - button "RT Swapmed xjcibfbaz 250.00 RTGenericxjcibfbaz 10 mg · Tablet 999 in stock"
    - button "RT UiMed 0mfyy1f28 100.00 RTGeneric0mfyy1f28 10 mg · Tablet Exp 16 Jan 2027 2,477 in stock"
    - button "RT UiSwap 0n70tcyjy 250.00 RTGeneric0n70tcyjy 10 mg · Tablet 999 in stock"
    - button "SC Deactivate Me 20.00 Scdeact 1 mg · Tablet 10 in stock"
    - button "SC Expired Only 25.00 Scexp 7 mg · Tablet  Expired"
    - button "SC Expires Today 20.00 Sctoday 9 mg · Tablet Exp 18 Dec 2026 5 in stock"
    - button "SC Fivepack 100.00 Scfive 5 mg · Tablet 5 in stock"
    - button "SC Lastone 100.00 Sclast 1 mg · Tablet  Out of stock"
    - button "SC Never Received 55.00 Scnever 8 mg · Syrup  Out of stock"
    - button "SC Offline Five 40.00 Scofive 9 mg · Tablet 1 in stock"
    - button "SC Offline Mix 40.00 Scoff 9 mg · Tablet Exp 16 Jan 2027 70 in stock"
    - button "SC Plain Gadget 75.00 20 in stock"
    - button "SC Pricey 100.00 Scprice 4 mg · Tablet 50 in stock"
    - button "SC Recheck 60.00 Screchk 2 mg · Tablet 4 in stock"
    - button "SC Replay 80.00 Screplay 6 mg · Tablet  Out of stock"
    - button "SC Totals Item 33.33 Sctot 3 mg · Tablet 198 in stock"
    - button "SC Uniqum 10 mg 90.00 Scuniq 10 mg · Capsule 20 in stock"
    - button "SC Zedol 500 mg Tablet 50.00 Scedol 500 mg · Tablet Exp 16 Jan 2027 80 in stock"
    - button "SC Zedol 650 mg Tablet 70.00 Scedol 650 mg · Tablet 10 in stock"
    - button "SC Zedol Eco 500 30.00 Scedol 500 mg · Tablet 30 in stock"
    - button "SC Zedol Gen 500 35.00 Scedol 500 mg · Tablet  Out of stock"
    - button "SC Zedol Plus 500 45.00 Scedol 500 mg · Tablet 30 in stock"
    - button "SE Amoxil 500 Capsule 100.00 SE Amoxicillin 500 mg · Capsule 100 in stock"
    - button "SE Brand-A Para 500 60.00 SE Paracetamol 500 mg · Tablet  Out of stock"
    - button "SE Cetrizine 10 mg 30.00 SE Cetirizine 10 mg · Tablet 100 in stock"
    - button "SE Deliverex 100 150.00 SE Deliveramide 100 mg · Tablet Exp 15 Feb 2027 50 in stock"
    - button "SE Deliverex 81247 150.00 SE Deliveramide 200 mg · Tablet  Out of stock"
    - button "SE Deliverex 98106 150.00 SE Deliveramide 200 mg · Tablet  Out of stock"
    - button "SE Gen-B Para 500 45.00 SE Paracetamol 500 mg · Tablet 30 in stock"
    - button "SE Gen-C Para 500 40.00 SE Paracetamol 500 mg · Tablet 30 in stock"
    - button "SE Monthend 5 mg 70.00 SE Monthendol 5 mg · Tablet 20 in stock"
    - button "SE Offsyrup 100 ml 120.00 SE Offsyrupine 100 mg/5 ml · Syrup Exp 6 Jan 2027 50 in stock"
    - button "SE Toothpaste 200.00 50 in stock"
    - button "SE Trapmed 250 90.00 SE Trapmedicine 250 mg · Tablet  Expired"
    - button "Serenace Ampoules (The Searle Company Limited) [6's] 89.18 haloperidol 5 MG/ML · Injection  Out of stock"
    - button "Toothbrush 150.00 25 in stock"
    - button "Ventolin Inhaler 600.00 Albuterol / Salbutamol 100 mcg · Inhaler 12 in stock"
  - complementary "Cart":
    - button " Walk-in customer"
    - text:  Tap a product or scan a barcode. Subtotal 0.00 Tax 18% 0.00 Total PKR 0.00
    - button " Discount" [disabled]
    - button " Note"
    - button " Return"
    - button " Cash exact" [disabled]
    - button " Card" [disabled]
    - button "PAY PKR 0.00" [disabled]
```

# Test source

```ts
  20  |     await line(page, 'D3').getByTestId('pos-minus').click();
  21  |     await expect(qtyBtn(page, 'D3')).toHaveText('2');
  22  |     await expect(line(page, 'D3')).toContainText('900.00'); // 2 x 450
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
> 120 |     await expect(line(page, 'D3')).toBeVisible({ timeout: 30_000 });
      |                                    ^ Error: expect(locator).toBeVisible() failed
  121 |     await expect(line(page, 'D8')).toBeVisible();
  122 | });
  123 | 
  124 | test('F-13 totals match the server to the cent (line discount + order discount)', async ({ page }) => {
  125 |     await tap(page, 'SCK');
  126 |     await setQty(page, 'SCK', 3);
  127 |     await discount(page, 'SCK', 10);
  128 |     await discount(page, 'order', 5);
  129 |     const shown = (await total(page).innerText()).replace(/[^0-9.]/g, '');
  130 |     const localId = await sellCashExact(page);
  131 |     const { order, tok } = await serverOrderByLocal(localId);
  132 |     const full = await orderOf(tok, order.uuid);
  133 |     expect(Number(shown)).toBeCloseTo(full.grandTotal, 2);
  134 |     expect(full.grandTotal.toFixed(2)).toBe(shown.replace(/^0+(?=\d)/, ''));
  135 |     expect(full.flags).not.toContain('TOTALS_MISMATCH');
  136 |     expect(full.paidAmount).toBeCloseTo(full.grandTotal, 2);
  137 |     expect(full.balanceDue).toBe(0);
  138 | });
  139 | 
  140 | test('F-13b totals match the server: 7 x 33.33 with 12.5% order discount', async ({ page }) => {
  141 |     await tap(page, 'SCK');
  142 |     await setQty(page, 'SCK', 7);
  143 |     await discount(page, 'order', 12.5);
  144 |     const shown = (await total(page).innerText()).replace(/[^0-9.]/g, '');
  145 |     const localId = await sellCashExact(page);
  146 |     const { order, tok } = await serverOrderByLocal(localId);
  147 |     const full = await orderOf(tok, order.uuid);
  148 |     expect(full.grandTotal.toFixed(2)).toBe(Number(shown).toFixed(2));
  149 |     expect(full.discountAmount).toBeGreaterThan(0);
  150 | });
  151 | 
  152 | test('F-14 price changed in the back office: new price after sync; stale offline price is flagged PRICE_CHANGED', async ({ page }) => {
  153 |     const t = await adminToken();
  154 |     const v = SC.SCL;
  155 |     const set = (p: number) => call('PATCH', `variants/${v.variantUuid}`, { variantName: v.name, barcode: v.barcode, purchasePrice: 50, sellingPrice: p, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }, t);
  156 |     try {
  157 |         const r = await set(120);
  158 |         expect(r.status, JSON.stringify(r.body)).toBeLessThan(300);
  159 |         await syncTill(page);
  160 |         await find(page, 'SCL');
  161 |         await expect(tile(page, 'SCL')).toContainText('120.00', { timeout: 30_000 });
  162 |         await tile(page, 'SCL').click();
  163 |         await expect(line(page, 'SCL')).toContainText('120.00');
  164 |         await expect(total(page)).toContainText(money(141.6));
  165 |         // an offline till that still has the old price (100) pushes its sale later
  166 |         const stale = await replayOrder([{ key: 'SCL', qty: 1, price: 100 }], { offline: true });
  167 |         expect(stale.status, JSON.stringify(stale.body)).toBe(200);
  168 |         const order = await orderOf(stale.tok, stale.body.result.orderUuid);
  169 |         expect(order.flags, JSON.stringify(order.flags)).toContain('PRICE_CHANGED');
  170 |     } finally {
  171 |         await set(100);
  172 |     }
  173 | });
  174 | 
  175 | test('F-15 very large quantity: 999 of a service handled, 999 of a stocked item refused with the stock figure', async ({ page }) => {
  176 |     await tap(page, 'D9');
  177 |     await setQty(page, 'D9', 999);
  178 |     await expect(qtyBtn(page, 'D9')).toHaveText('999');
  179 |     await expect(total(page)).toContainText(money(500 * 999 * 1.18)); // 589,410.00
  180 |     await page.getByTestId('pos-clear').click();
  181 |     await tap(page, 'SCK');
  182 |     await setQty(page, 'SCK', 999);
  183 |     await expect(page.getByText(/only \d+ in stock/i).first()).toBeVisible();
  184 |     await expect(qtyBtn(page, 'SCK')).toHaveText('1');
  185 | });
  186 | 
```