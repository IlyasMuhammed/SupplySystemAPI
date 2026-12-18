# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: returns\20-returns-ui.spec.ts >> K-01/K-03 history lists this shift newest first with totals; detail shows lines, tender, status
- Location: tests\returns\20-returns-ui.spec.ts:205:1

# Error details

```
Error: expect(locator).toContainText(expected) failed

Locator: getByTestId('history-server').locator('tbody tr').first()
Expected substring: "POS-PHARM-E2E-20261218-0175"
Received string:    "No orders yet."
Timeout: 90000ms

Call log:
  - Expect "toContainText" getByTestId('history-server').locator('tbody tr').first() with timeout 90000ms
  - waiting for getByTestId('history-server').locator('tbody tr').first()
    179 × locator resolved to <tr class="ng-star-inserted">…</tr>
        - unexpected value "No orders yet."

```

```yaml
- row "No orders yet.":
  - cell "No orders yet."
```

# Test source

```ts
  111 | });
  112 | 
  113 | test('J-06 UI refund to store credit: credit note shown, printable, balance = refund', async ({ page }) => {
  114 |     const so = await sell([{ p: P, qty: 1 }], { customerUuid: s.customers.ali.uuid });
  115 |     await startReturn(page, so.number);
  116 |     await page.getByTestId(`ret-all-${P.sku}`).click();
  117 |     await reason(page);
  118 |     await page.getByTestId('ret-next').click();
  119 |     await page.getByTestId('refund-method-STORE_CREDIT').click();
  120 |     await expect(page.getByTestId('refund-store-credit-note')).toBeVisible();
  121 |     await page.getByTestId('refund-confirm').click();
  122 |     await expect(page.getByTestId('ret-receipt-paper')).toBeVisible({ timeout: 90_000 });
  123 |     await expect(page.getByTestId('ret-receipt-credit')).toBeVisible({ timeout: 120_000 });
  124 |     await page.getByTestId('ret-receipt-credit').click();
  125 |     await expect(page.getByTestId('cn-paper')).toBeVisible({ timeout: 90_000 });
  126 |     await expect(page.getByTestId('cn-balance')).toContainText(money(118));
  127 |     await expect(page.getByTestId('cn-status')).toContainText(/active/i);
  128 |     await expect(page.getByTestId('cn-print')).toBeEnabled();
  129 | });
  130 | 
  131 | test('J-07 UI restocking fee deducted from the refund', async ({ page }) => {
  132 |     await setStorePolicy({ restockingFeePct: 10 });
  133 |     try {
  134 |         const so = await sell([{ p: P, qty: 1 }]);
  135 |         await page.reload();                      // policy is cached per sign-in: reload + PIN
  136 |         await freshRt(page);
  137 |         await startReturn(page, so.number);
  138 |         await page.getByTestId(`ret-all-${P.sku}`).click();
  139 |         await reason(page, 'CHANGED_MIND');
  140 |         await expect(page.getByTestId('ret-fee')).toContainText(money(11.8));
  141 |         await expect(page.getByTestId('ret-refund')).toContainText(money(106.2));
  142 |     } finally { await clearStorePolicy(); }
  143 | });
  144 | 
  145 | test('J-12 UI return above the no-approval limit gets the manager prompt; supervisor PIN lets it through', async ({ page }) => {
  146 |     await setStorePolicy({ maxReturnNoAuth: 100 });
  147 |     try {
  148 |         const so = await sell([{ p: P, qty: 1 }]);
  149 |         await page.reload();
  150 |         await freshRt(page);
  151 |         await startReturn(page, so.number);
  152 |         await page.getByTestId(`ret-all-${P.sku}`).click();
  153 |         await reason(page);
  154 |         await expect(page.getByTestId('ret-manager-needed')).toBeVisible();
  155 |         await page.getByTestId('ret-next').click();
  156 |         const dlg = page.getByTestId('manager-auth');
  157 |         await expect(dlg).toBeVisible();
  158 |         await expect(page.getByTestId('manager-reason-AMOUNT')).toBeVisible();
  159 |         for (const d of '4321') await dlg.getByTestId(`pin-key-${d}`).click();
  160 |         await dlg.getByTestId('pin-submit').click();
  161 |         await expect(page.getByTestId('pos-return-refund')).toBeVisible({ timeout: 90_000 });
  162 |         await page.getByTestId('refund-method-CASH').click();
  163 |         await page.getByTestId('refund-confirm').click();
  164 |         await expect(page.getByTestId('ret-receipt-paper')).toBeVisible({ timeout: 90_000 });
  165 |         await expect.poll(async () => (await getOrder(so.uuid)).status, { timeout: 120_000 }).toBe('RETURNED');
  166 |         const o2 = await getOrder(so.uuid);
  167 |         const retUuid = (o2.returns ?? [])[0]?.uuid ?? (o2.returns ?? [])[0]?.orderUuid;
  168 |         console.log('J-12 UI original.returns', JSON.stringify(o2.returns).slice(0, 300));
  169 |         expect((await getOrder(retUuid)).authorizedByUserId).toBe(s.users.admin.userId);
  170 |     } finally { await clearStorePolicy(); }
  171 | });
  172 | 
  173 | test('J-10 UI customer-based lookup lists the customer orders', async ({ page }) => {
  174 |     const so = await sell([{ p: P, qty: 1 }], { customerUuid: s.customers.sara.uuid });
  175 |     await page.getByTestId('pos-return').click();
  176 |     await page.getByTestId('ret-customer-search').fill('E2E Sara');
  177 |     await page.getByRole('button', { name: /E2E Sara Ahmed/ }).first().click();
  178 |     await expect(page.getByTestId('ret-customer-orders')).toContainText(so.number, { timeout: 90_000 });
  179 |     await page.getByTestId('ret-customer-orders').getByText(so.number).click();
  180 |     await expect(page.getByTestId('pos-return-items')).toBeVisible({ timeout: 90_000 });
  181 | });
  182 | 
  183 | test('J-09 UI exchange: return 1, take a dearer item, pay the difference', async ({ page }) => {
  184 |     const so = await sell([{ p: P, qty: 1 }]);
  185 |     await startReturn(page, so.number);
  186 |     await page.getByTestId('ret-mode-exchange').click();
  187 |     await page.getByTestId(`ret-all-${P.sku}`).click();
  188 |     await reason(page, 'WRONG_SIZE');
  189 |     await page.getByTestId('ret-next').click();
  190 |     await expect(page.getByTestId('pos-exchange')).toBeVisible();
  191 |     await page.getByTestId('ex-search').fill(PX.name);
  192 |     await page.getByTestId(`ex-tile-${PX.sku}`).click();
  193 |     await expect(page.getByTestId('ex-net')).toContainText(money(177));       // 295 - 118
  194 |     await page.getByTestId('ex-settle').click();
  195 |     await expect(page.getByTestId('pos-payment')).toBeVisible({ timeout: 90_000 });
  196 |     await expect(page.getByTestId('pay-total')).toContainText(money(177));
  197 |     await page.getByTestId('pay-add').click();
  198 |     await expect(page.getByTestId('pay-due')).toContainText('0.00');
  199 |     await page.getByTestId('pay-confirm').click();
  200 |     await expect(page.getByTestId('ret-receipt-paper')).toBeVisible({ timeout: 90_000 });
  201 |     await expect(page.getByTestId('ret-receipt-net')).toContainText(money(177));
  202 |     await expect.poll(async () => (await getOrder(so.uuid)).status, { timeout: 120_000 }).toBe('RETURNED');
  203 | });
  204 | 
  205 | test('K-01/K-03 history lists this shift newest first with totals; detail shows lines, tender, status', async ({ page }) => {
  206 |     const a = await sell([{ p: P, qty: 1 }]);
  207 |     const b = await sell([{ p: P, qty: 2 }]);
  208 |     await page.getByRole('link', { name: 'History' }).click();
  209 |     await expect(page.getByTestId('pos-history')).toBeVisible();
  210 |     const rows = page.getByTestId('history-server').locator('tbody tr');
> 211 |     await expect(rows.first()).toContainText(b.number, { timeout: 90_000 });
      |                                ^ Error: expect(locator).toContainText(expected) failed
  212 |     const texts = await rows.allInnerTexts();
  213 |     const ia = texts.findIndex(t => t.includes(a.number)), ib = texts.findIndex(t => t.includes(b.number));
  214 |     expect(ib).toBeGreaterThanOrEqual(0); expect(ia).toBeGreaterThan(ib);          // newest first
  215 |     await expect(rows.nth(ib)).toContainText(money(236));
  216 |     await rows.nth(ib).click();
  217 |     const dlg = page.locator('p-dialog').filter({ hasText: b.number });
  218 |     await expect(dlg).toContainText(P.sku);
  219 |     await expect(dlg).toContainText(/Completed/i);
  220 |     await expect(dlg).toContainText(/Cash/i);
  221 |     await expect(dlg).toContainText(money(236));
  222 |     await expect(page.getByTestId('detail-return')).toBeVisible();
  223 | });
  224 | 
  225 | test('K-03 history badges a return and shows its reason/original; cashier cannot void', async ({ page }) => {
  226 |     const so = await sell([{ p: P, qty: 1 }]);
  227 |     const r = await (await import('./rt')).doReturn(so.uuid, [{ lineUuid: so.order.lines[0].uuid, qty: 1 }], { reasonCode: 'WRONG_ITEM' });
  228 |     expect(r.status).toBe(200);
  229 |     await page.getByRole('link', { name: 'History' }).click();
  230 |     await expect(page.getByTestId('history-badge-return').first()).toBeVisible({ timeout: 90_000 });
  231 |     await page.getByTestId('history-server').locator('tbody tr', { hasText: r.body.result.orderNumber }).click();
  232 |     const dlg = page.locator('p-dialog').filter({ hasText: r.body.result.orderNumber });
  233 |     await expect(dlg).toContainText(so.number);
  234 |     await expect(dlg).toContainText(/Wrong item/i);
  235 |     await expect(dlg).toContainText(/Refund/i);
  236 | });
  237 | 
  238 | test('J-13 UI void same shift (supervisor): reason needed, status Voided, stock back', async ({ page }) => {
  239 |     const before = await onHand(P);
  240 |     const so = await sell([{ p: P, qty: 1 }]);
  241 |     expect(await onHand(P)).toBe(before - 1);
  242 |     await page.getByRole('link', { name: 'History' }).click();
  243 |     await page.getByTestId('history-server').locator('tbody tr', { hasText: so.number }).click({ timeout: 90_000 });
  244 |     await page.getByTestId('detail-void').click();
  245 |     await expect(page.getByTestId('void-confirm')).toBeDisabled();
  246 |     await page.getByTestId('void-reason').fill('Rung twice by mistake');
  247 |     await page.getByTestId('void-confirm').click();
  248 |     await expect.poll(async () => (await getOrder(so.uuid)).status, { timeout: 90_000 }).toBe('VOIDED');
  249 |     expect(await onHand(P)).toBe(before);
  250 |     await expect(page.getByTestId('void-confirm'), 'void dialog closes after the void succeeded').toBeHidden({ timeout: 120_000 });
  251 |     await expect(page.getByTestId('history-server').locator('tbody tr', { hasText: so.number })).toContainText(/Voided/i, { timeout: 90_000 });
  252 | });
  253 | 
  254 | test('J-12b UI cashier (PIN 1234) has no Return button and no server order history', async ({ page }) => {
  255 |     await page.getByTestId('pos-lock').click();
  256 |     await page.reload();
  257 |     await freshRt(page, 'cashier');
  258 |     await expect(page.getByTestId('pos-return')).toHaveCount(0);
  259 |     await page.getByRole('link', { name: 'History' }).click();
  260 |     await expect(page.getByTestId('pos-history')).toBeVisible();
  261 |     await expect(page.getByTestId('history-new-return')).toHaveCount(0);
  262 |     await expect(page.getByTestId('detail-void')).toHaveCount(0);
  263 | });
  264 | 
  265 | test('K-02 offline sale is listed under "not synced yet" in history, then leaves that list once synced', async ({ page, context }) => {
  266 |     test.setTimeout(900_000);
  267 |     await search(page, P.name);
  268 |     await page.getByTestId(`pos-tile-${P.sku}`).click();
  269 |     await context.setOffline(true);
  270 |     await expect(page.getByTestId('pos-online')).toContainText(/offline/i, { timeout: 120_000 });
  271 |     await page.getByTestId('pos-pay').click();
  272 |     await expect(page.getByTestId('pos-payment')).toBeVisible();
  273 |     await page.getByTestId('pay-add').click();
  274 |     await page.getByTestId('pay-confirm').click();
  275 |     await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 90_000 });
  276 |     const num = (await page.getByTestId('receipt-number').innerText()).trim();
  277 |     await expect(page.getByTestId('receipt-sync')).not.toContainText(/^synced$/i);
  278 |     await page.getByTestId('receipt-new').click();
  279 |     await page.getByRole('link', { name: 'History' }).click();
  280 |     await expect(page.getByTestId('history-local')).toContainText(num);
  281 |     await context.setOffline(false);
  282 |     await expect(page.getByTestId('pos-online')).toContainText(/online/i, { timeout: 180_000 });
  283 |     await expect(page.getByTestId('history-local')).toHaveCount(0, { timeout: 300_000 });
  284 |     await page.getByRole('button', { name: 'Refresh' }).click();
  285 |     await expect(page.getByTestId('history-server')).toContainText(/POS-PHARM-E2E/, { timeout: 90_000 });
  286 | });
  287 | 
  288 | test.fixme('K-04 reprint a past sale from history (no reprint control exists for synced orders)', async () => {
  289 |     // History detail dialog (pos-history.component.ts) offers Void / Return / Exchange only. Receipts reopen only for
  290 |     // not-yet-synced local sales (openReceipt) and local returns. A pharmacy cannot reprint yesterday's receipt for a customer.
  291 | });
  292 | 
```