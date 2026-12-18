# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: shelf-cart\d-shelf.spec.ts >> D-10j payment-time recheck: stock reduced elsewhere, pay is refused, cart kept
- Location: tests\shelf-cart\d-shelf.spec.ts:252:1

# Error details

```
Error: expect(locator).toBeVisible() failed

Locator: getByText(/out of stock|only \d+ in stock/i).first()
Expected: visible
Timeout: 60000ms
Error: element(s) not found

Call log:
  - Expect "toBeVisible" getByText(/out of stock|only \d+ in stock/i).first() with timeout 60000ms
  - waiting for getByText(/out of stock|only \d+ in stock/i).first()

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
  - text: Synced
  - button " Print"
  - button " Email" [disabled]
  - button " New sale"
  - text: E2E Pharmacy
  - separator
  - text: No. POS-PHARM-E2E-20261218-0162 Date 18 Dec 2026 02:35 Till Till 2 Cashier E2E Admin Customer Walk-in customer
  - separator
  - text: SC Recheck 2 × 60.00 141.60
  - separator
  - text: Subtotal 120.00 Tax 18% 21.60 TOTAL PKR 141.60
  - separator
  - text: Cash 141.60
```

# Test source

```ts
  164 |     await expect(page.getByText(/only 5 in stock/i).first()).toBeVisible();
  165 |     await expect(qtyBtn(page, 'SCG')).toHaveText('5');
  166 | });
  167 | 
  168 | test('D-10d quantity above what is left: SCG has 5', async ({ page }) => {
  169 |     await tap(page, 'SCG');
  170 |     for (let i = 0; i < 4; i++) await line(page, 'SCG').getByTestId('pos-plus').click();
  171 |     await expect(qtyBtn(page, 'SCG')).toHaveText('5');
  172 |     await tap(page, 'SCG'); // tapping the tile once more is also "one more"
  173 |     await expect(page.getByText(/only 5 in stock/i).first()).toBeVisible();
  174 |     await expect(qtyBtn(page, 'SCG')).toHaveText('5');
  175 | });
  176 | 
  177 | test('D-10e last unit sold flips the tile to Out of stock', async ({ page }) => {
  178 |     await find(page, 'SCH');
  179 |     await expect(tile(page, 'SCH')).toContainText(/1 in stock/);
  180 |     await tile(page, 'SCH').click();
  181 |     const localId = await sellCashExact(page);
  182 |     await search(page, nameOf('SCH'));
  183 |     await expect(tile(page, 'SCH')).toHaveAttribute('data-stock', 'out', { timeout: 60_000 });
  184 |     await expect(tile(page, 'SCH').getByTestId('pos-out-of-stock')).toBeVisible();
  185 |     await tile(page, 'SCH').click();
  186 |     await expect(oos(page)).toBeVisible();
  187 |     await cartIsEmpty(page);
  188 |     await serverOrderByLocal(localId);
  189 | });
  190 | 
  191 | test('D-10f offline sales count against stock: sell 4 of 5, then 2 is refused', async ({ page, context }) => {
  192 |     await tap(page, 'SCR');
  193 |     await setQty(page, 'SCR', 4);
  194 |     await context.setOffline(true);
  195 |     let localId = '';
  196 |     try {
  197 |         localId = await sellCashExact(page);
  198 |         await tap(page, 'SCR');
  199 |         await setQty(page, 'SCR', 2);
  200 |         await expect(page.getByText(/only 1 in stock/i).first()).toBeVisible();
  201 |         await expect(qtyBtn(page, 'SCR')).toHaveText('1');
  202 |     } finally {
  203 |         await context.setOffline(false);
  204 |     }
  205 |     await serverOrderByLocal(localId, 40);
  206 | });
  207 | 
  208 | test('D-10g expired differs from out of stock (different badge and wording, both blocked)', async ({ page }) => {
  209 |     await find(page, 'D2');
  210 |     await expect(tile(page, 'D2').getByTestId('pos-expired')).toContainText('Expired');
  211 |     await expect(tile(page, 'D2').getByTestId('pos-out-of-stock')).toHaveCount(0);
  212 |     await tile(page, 'D2').click();
  213 |     const e = page.getByText(/stock here is expired/i);
  214 |     await expect(e).toBeVisible();
  215 |     await expect(page.getByText(/out of stock\./i)).toHaveCount(0);
  216 |     await dismiss(page);
  217 |     await find(page, 'D5');
  218 |     await tile(page, 'D5').click();
  219 |     await expect(oos(page)).toBeVisible();
  220 |     await cartIsEmpty(page);
  221 | });
  222 | 
  223 | test('D-10h item that holds no stock (service) still sells', async ({ page }) => {
  224 |     await find(page, 'D9');
  225 |     await expect(tile(page, 'D9').getByTestId('pos-not-tracked')).toBeVisible();
  226 |     await tile(page, 'D9').click();
  227 |     await expect(line(page, 'D9')).toBeVisible();
  228 |     await setQty(page, 'D9', 3);
  229 |     await expect(qtyBtn(page, 'D9')).toHaveText('3');
  230 | });
  231 | 
  232 | test('D-10i mixed basket: only the out-of-stock line is refused, payment still works', async ({ page }) => {
  233 |     await tap(page, 'D3');
  234 |     await tap(page, 'D5');
  235 |     await expect(oos(page)).toBeVisible();
  236 |     await dismiss(page);
  237 |     await expect(line(page, 'D3')).toBeVisible();
  238 |     await expect(line(page, 'D5')).toHaveCount(0);
  239 |     await expect(qtyBtn(page, 'D3')).toHaveText('1');
  240 |     await expect(page.getByTestId('pos-pay')).toBeEnabled();
  241 |     // really pay it, with an SC product so only my stock moves
  242 |     await page.getByTestId('pos-clear').click(); // one line: a single tap clears
  243 |     await tap(page, 'SCK');
  244 |     await tap(page, 'D5');
  245 |     await expect(oos(page)).toBeVisible();
  246 |     await dismiss(page);
  247 |     const localId = await sellCashExact(page);
  248 |     const { order } = await serverOrderByLocal(localId);
  249 |     expect(order.lines).toHaveLength(1);
  250 | });
  251 | 
  252 | test('D-10j payment-time recheck: stock reduced elsewhere, pay is refused, cart kept', async ({ page }) => {
  253 |     const t = await adminToken();
  254 |     const v = SC.SCJ;
  255 |     await tap(page, 'SCJ');
  256 |     await setQty(page, 'SCJ', 2);
  257 |     const adj = (type: 'DECREASE' | 'INCREASE', qty: number) => call('POST', 'stock-adjustments', { variantId: v.variantId, warehouseId: s.warehouse.id, adjType: type, reason: 'SC test', qtyAdjusted: qty, unitCost: 10, batchNumber: 'S-J1', ...(type === 'INCREASE' ? { expiryDate: new Date(Date.now() + 400 * 864e5).toISOString().slice(0, 10) } : {}) }, t);
  258 |     const approve = async (r: any) => { if (r.body?.result?.status === 'PENDING_APPROVAL') await call('POST', `stock-adjustments/${r.body.result.uuid}/approve`, {}, t); return r; };
  259 |     try {
  260 |         const r = await approve(await adj('DECREASE', 3));
  261 |         expect(r.status, JSON.stringify(r.body)).toBeLessThan(300);
  262 |         await syncTill(page);
  263 |         await page.getByTestId('pos-quick-cash').click();
> 264 |         await expect(page.getByText(/out of stock|only \d+ in stock/i).first()).toBeVisible({ timeout: 60_000 });
      |                                                                                 ^ Error: expect(locator).toBeVisible() failed
  265 |         await expect(page.getByTestId('receipt-paper')).toHaveCount(0);
  266 |         await page.getByRole('link', { name: 'Sell' }).click();
  267 |         await expect(line(page, 'SCJ')).toBeVisible(); // cart kept
  268 |     } finally {
  269 |         const back = await batchQty('SCJ');
  270 |         if ((back['S-J1'] ?? 0) < 3) await approve(await adj('INCREASE', 3 - (back['S-J1'] ?? 0)));
  271 |     }
  272 | });
  273 | 
  274 | test('D-10m server is the safety net: an over-stock order is accepted and flagged NEGATIVE_STOCK', async () => {
  275 |     const before = await batchQty('SCN');
  276 |     const r = await replayOrder([{ key: 'SCN', qty: 5 }]);
  277 |     expect(r.status, JSON.stringify(r.body)).toBe(200);
  278 |     expect(r.body.result.success, JSON.stringify(r.body.result)).toBe(true);
  279 |     const order = await orderOf(r.tok, r.body.result.orderUuid);
  280 |     expect(order.flags).toContain('NEGATIVE_STOCK');
  281 |     expect(order.lines).toHaveLength(1);
  282 |     expect(order.grandTotal).toBeCloseTo(80 * 5 * 1.18, 2);
  283 |     expect(Object.keys(before).length).toBeGreaterThan(0);
  284 | });
  285 | 
  286 | test('D-11 stock updates after a sale: sell 2 of SCK, the tile count drops by 2', async ({ page }) => {
  287 |     await find(page, 'SCK');
  288 |     const read = async () => Number(((await tile(page, 'SCK').innerText()).match(/(\d+(?:\.\d+)?) in stock/) ?? [])[1]);
  289 |     const n0 = await read();
  290 |     expect(n0).toBeGreaterThan(10);
  291 |     await tile(page, 'SCK').click();
  292 |     await line(page, 'SCK').getByTestId('pos-plus').click();
  293 |     await sellCashExact(page);
  294 |     await search(page, nameOf('SCK'));
  295 |     await expect.poll(read, { timeout: 90_000 }).toBe(n0 - 2);
  296 | });
  297 | 
  298 | test('D-12 non-medicine item has no batch/expiry UI', async ({ page }) => {
  299 |     await find(page, 'D8');
  300 |     const t = tile(page, 'D8');
  301 |     await expect(t.getByTestId('pos-near-expiry')).toHaveCount(0);
  302 |     await expect(t.getByTestId('pos-expired')).toHaveCount(0);
  303 |     await expect(t.getByTestId('pos-salt')).toHaveCount(0);
  304 |     await t.click();
  305 |     await expect(line(page, 'D8')).toBeVisible();
  306 |     await expect(page.getByText(/expires on|expired/i)).toHaveCount(0);
  307 |     await expect(line(page, 'D8').getByTestId('pos-alternatives')).toHaveCount(0); // E-06: no swap control
  308 | });
  309 | 
  310 | test('D-13 weighed / pack item', async () => {
  311 |     test.skip(true, 'No weighable product is configured in the E2E org (isWeighable cannot be set through the product API used by the seed)');
  312 | });
  313 | 
  314 | test('D-14 server refuses an expired-only item and consumes no expired batch', async () => {
  315 |     const before = await batchQty('SCX');
  316 |     const r = await replayOrder([{ key: 'SCX', qty: 1 }]);
  317 |     const refused = r.status >= 400 || r.body.result?.success === false;
  318 |     expect(refused, `server accepted an expired sale: ${JSON.stringify(r.body).slice(0, 400)}`).toBe(true);
  319 |     const after = await batchQty('SCX');
  320 |     expect(after['S-EXP']).toBe(before['S-EXP']);
  321 | });
  322 | 
  323 | test('D-10l Euro Store (non-pharmacy) till is not blocked', async () => {
  324 |     test.skip(true, 'Brief: E2EPHARMA only, no other organisation may be touched. Covered by pos-pharmacy.spec.ts (unit).');
  325 | });
  326 | 
```