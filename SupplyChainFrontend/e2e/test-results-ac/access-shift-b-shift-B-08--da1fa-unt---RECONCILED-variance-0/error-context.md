# Instructions

- Following Playwright test failed.
- Explain why, be concise, respect Playwright best practices.
- Provide a snippet of code with the fix, if possible.

# Test info

- Name: access-shift\b-shift.spec.ts >> B-08 close with exact count -> RECONCILED, variance 0
- Location: tests\access-shift\b-shift.spec.ts:139:1

# Error details

```
Error: expect(locator).toContainText(expected) failed

Locator: getByTestId('close-result')
Expected pattern: /reconciled/i
Timeout: 90000ms
Error: element(s) not found

Call log:
  - Expect "toContainText" getByTestId('close-result') with timeout 90000ms
  - waiting for getByTestId('close-result')

```

```yaml
- banner:
  - text:  E2E Pharmacy Till 6 Shift closing  Online  E2E Admin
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
  - link "":
    - /url: /pos/shift
  - heading "Close SH-PHARM-E2E-20261218-14" [level=1]
  - text: Expected cash 4,118.00 Float 5,000.00 + cash 118.00 + in 1,000.00 − out 2,000.00 − refunds 0.00 Variance 0.00 Threshold ± 100.00 Counted cash in the drawer
  - spinbutton "Counted cash in the drawer": "4118"
  - text: Note (optional)
  - textbox "Note (optional)"
  - paragraph: The server could not be reached.
  - button "Resume selling"
  - button "Close shift"
```

# Test source

```ts
  47  |     await expect(page.getByTestId('pos-shift-pill')).toContainText(/open/i);
  48  |     const sh = await currentShift();
  49  |     expect(sh.status).toBe('OPEN'); expect(sh.openingFloat).toBe(5000);
  50  |     console.log('shift', sh.shiftNumber, 'threshold', sh.varianceThreshold);
  51  |     await nav(page, '/pos/shift');
  52  |     await expect(page.getByTestId('pos-shift')).toContainText(sh.shiftNumber);
  53  | });
  54  | 
  55  | test('B-03 second shift on the same terminal is refused', async () => {
  56  |     const p = await pinToken();
  57  |     const r = await call('POST', `pos/terminals/${T}/shifts`, { openingFloat: 100 }, p.body.result.accessToken);
  58  |     console.log('second shift ->', r.status, JSON.stringify(r.body).slice(0, 200));
  59  |     expect(r.status).toBeGreaterThanOrEqual(400);
  60  |     expect(JSON.stringify(r.body)).toMatch(/already has an active shift/i);
  61  | });
  62  | 
  63  | test('B-05/B-06 cash in 1,000 and cash out 2,000 move the expected cash', async () => {
  64  |     await expect(page.getByTestId('shift-expected')).toBeVisible({ timeout: 60_000 });
  65  |     expect(await expected()).toBe(5000);
  66  |     await page.getByTestId('shift-cash-in').click();
  67  |     await page.getByTestId('cash-amount').fill('1000');
  68  |     await page.getByTestId('cash-save').click();
  69  |     await expect(page.getByTestId('cash-save')).toBeHidden({ timeout: 60_000 });
  70  |     await page.getByTestId('shift-cash-out').click();
  71  |     await page.getByTestId('cash-amount').fill('2000');
  72  |     await page.getByTestId('cash-save').click();
  73  |     await expect(page.getByTestId('cash-save')).toBeHidden({ timeout: 60_000 });
  74  |     await expect.poll(async () => { await refresh(); return expected(); }, { timeout: 120_000, intervals: [1000] }).toBe(4000);
  75  |     const mv = page.getByTestId('shift-movements');
  76  |     await expect(mv).toContainText('IN'); await expect(mv).toContainText('OUT');
  77  |     await expect(mv).toContainText(/Float top up/i); await expect(mv).toContainText(/Safe drop/i);
  78  | });
  79  | 
  80  | test('B-13 shift tiles per tender: cash, card, on account, order count', async () => {
  81  |     test.setTimeout(600_000);
  82  |     await nav(page, '/pos/sell');
  83  |     await sell(page, 'P1', 'CASH');     // 100 + 18% = 118
  84  |     await sell(page, 'P2', 'CARD');     // 250 + 18% = 295
  85  |     await sell(page, 'P1', 'CREDIT');   // 118 on account
  86  |     await nav(page, '/pos/shift');
  87  |     await expect(page.getByTestId('shift-tiles')).toBeVisible();
  88  |     await expect.poll(async () => { await refresh(); return num(await tile('Orders').innerText()); }, { timeout: 180_000, intervals: [1000] }).toBe(3);
  89  |     expect(num(await tile('Cash sales').innerText())).toBe(118);
  90  |     expect(num(await tile('Card').innerText())).toBe(295);
  91  |     expect(num(await tile('On account').innerText())).toBe(118);
  92  |     expect(await expected()).toBe(4118);
  93  | });
  94  | 
  95  | test('B-10 start closing then resume: back to OPEN and selling works', async () => {
  96  |     await page.getByTestId('shift-start-close').click();
  97  |     await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
  98  |     expect((await currentShift()).status).toBe('CLOSING');
  99  |     await page.getByTestId('close-resume').click();
  100 |     await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
  101 |     expect((await currentShift()).status).toBe('OPEN');
  102 | });
  103 | 
  104 | test('B-12 sales blocked while CLOSING (till and API)', async () => {
  105 |     await nav(page, '/pos/shift');
  106 |     await page.getByTestId('shift-start-close').click();
  107 |     await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
  108 |     await nav(page, '/pos/sell');
  109 |     await page.waitForTimeout(2500);
  110 |     await expect(page.getByTestId('pos-sell')).toHaveCount(0);
  111 |     expect((await currentShift()).status).toBe('CLOSING');
  112 |     // cash movement refused by the server while closing
  113 |     const p = await pinToken(); const sh = await currentShift();
  114 |     const r = await call('POST', `pos/shifts/${sh.uuid}/cash-movements`, { direction: 'IN', amount: 5, reason: 'OTHER' }, p.body.result.accessToken);
  115 |     console.log('cash in while closing ->', r.status, JSON.stringify(r.body).slice(0, 160));
  116 |     expect(r.status).toBeGreaterThanOrEqual(400);
  117 | });
  118 | 
  119 | test('B-11 cashier without SHIFT_CLOSE cannot reach or call close', async () => {
  120 |     await lockTill(page);
  121 |     await pinIn(page, S.users.cashier.pin);
  122 |     await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });   // routed to shift screen, not the close page
  123 |     await expect(page.getByTestId('shift-start-close')).toHaveCount(0);
  124 |     await expect(page.getByRole('link', { name: /Continue closing/ })).toHaveCount(0);
  125 |     await nav(page, '/pos/shift/close');
  126 |     await page.waitForTimeout(2500);
  127 |     await expect(page.getByTestId('pos-shift-close')).toHaveCount(0);
  128 |     const c = await pinToken(S.users.cashier.pin);
  129 |     expect(c.status).toBe(200);
  130 |     const sh = await currentShift();
  131 |     const r = await call('PATCH', `pos/shifts/${sh.uuid}/close`, { actualCashClosing: 1 }, c.body.result.accessToken);
  132 |     console.log('cashier close ->', r.status);
  133 |     expect(r.status).toBe(403);
  134 |     const r2 = await call('PATCH', `pos/shifts/${sh.uuid}/start-close`, {}, c.body.result.accessToken);
  135 |     expect([400, 403]).toContain(r2.status);
  136 |     expect((await currentShift()).status).toBe('CLOSING');
  137 | });
  138 | 
  139 | test('B-08 close with exact count -> RECONCILED, variance 0', async () => {
  140 |     await lockTill(page);
  141 |     await pinIn(page, S.users.admin.pin);
  142 |     await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });   // CLOSING -> close screen
  143 |     await expect(page.getByTestId('close-expected')).toContainText('4,118.00', { timeout: 60_000 });
  144 |     await page.getByTestId('close-count').fill('4118');
  145 |     await expect(page.getByTestId('close-variance')).toContainText('0.00');
  146 |     await page.getByTestId('close-submit').click();
> 147 |     await expect(page.getByTestId('close-result')).toContainText(/reconciled/i, { timeout: 90_000 });
      |                                                    ^ Error: expect(locator).toContainText(expected) failed
  148 |     await page.getByTestId('close-done').click();
  149 |     await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 60_000 });
  150 |     expect(await currentShift()).toBeNull();
  151 | });
  152 | 
  153 | test('B-07 cash out above the drawer cash is refused or clearly warned', async () => {
  154 |     test.fail(true, 'APP BUG #2: a cash out larger than the drawer is accepted silently (expected cash goes negative)');
  155 |     await pinIn(page, S.users.admin.pin);
  156 |     await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
  157 |     await openShiftUi(page, 1000);
  158 |     await nav(page, '/pos/shift');
  159 |     await expect(page.getByTestId('shift-expected')).toBeVisible({ timeout: 60_000 });
  160 |     await page.getByTestId('shift-cash-out').click();
  161 |     await page.getByTestId('cash-amount').fill('50000');       // drawer holds 1,000
  162 |     const dlg = page.locator('p-dialog');
  163 |     await expect(dlg.getByText(/exceed|more than|above|insufficient|not enough|only .* in the drawer/i)).toBeVisible({ timeout: 3000 }).catch(() => undefined);
  164 |     await page.getByTestId('cash-save').click();
  165 |     await page.waitForTimeout(8000);
  166 |     const stillOpen = await page.getByTestId('cash-save').isVisible();
  167 |     const warned = await dlg.getByText(/exceed|more than|above|insufficient|not enough|drawer/i).isVisible().catch(() => false);
  168 |     await page.keyboard.press('Escape');
  169 |     await refresh(); await refresh();
  170 |     const exp = await expected();
  171 |     if (!stillOpen && !warned) {   // undo the accepted cash out so the next case has a sane drawer
  172 |         const sh = await currentShift();
  173 |         await call('POST', `pos/shifts/${sh.uuid}/cash-movements`, { direction: 'IN', amount: 50000, reason: 'OTHER', note: 'E2E undo B-07' }, await adminToken());
  174 |         await refresh(); await refresh();
  175 |     }
  176 |     console.log('after 50,000 cash out: dialog open', stillOpen, 'warned', warned, 'expected cash', exp);
  177 |     expect(stillOpen || warned, `APP BUG B-07: a 50,000 cash out from a 1,000 drawer was accepted (expected cash now ${exp})`).toBe(true);
  178 | });
  179 | 
  180 | test('B-09 short count over the threshold needs a note and ends DISPUTED', async () => {
  181 |     if (await page.getByTestId('pos-pin').isVisible()) await pinIn(page, S.users.admin.pin);
  182 |     await closeShiftApi();   // B-07's shift has a distorted drawer if the bug is present: start from a clean shift
  183 |     await nav(page, '/pos/shift');
  184 |     await page.waitForTimeout(1500);
  185 |     await page.locator('button:has(i.pi-refresh)').first().click();
  186 |     await expect(page.getByTestId('shift-open')).toBeVisible({ timeout: 60_000 });
  187 |     await openShiftUi(page, 1000);
  188 |     await sell(page, 'P1', 'CASH');
  189 |     await nav(page, '/pos/shift');
  190 |     let exp = 0;
  191 |     await expect.poll(async () => { await refresh(); exp = await expected(); return num(await tile('Orders').innerText()); }, { timeout: 120_000, intervals: [1000] }).toBe(1);
  192 |     await page.getByTestId('shift-start-close').click();
  193 |     await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
  194 |     await page.getByTestId('close-count').fill(String(exp - 150));
  195 |     await expect(page.getByTestId('close-variance')).toContainText('-150.00');
  196 |     await expect(page.getByTestId('close-submit')).toBeDisabled();       // note required (threshold 100)
  197 |     await page.getByTestId('close-note').fill('E2E short count: 150 missing');
  198 |     await expect(page.getByTestId('close-submit')).toBeEnabled();
  199 |     await page.getByTestId('close-submit').click();
  200 |     await expect(page.getByTestId('close-result')).toContainText(/disputed/i, { timeout: 90_000 });
  201 |     await page.getByTestId('close-done').click();
  202 |     const tk = await adminToken();
  203 |     const list = await call('GET', `pos/shifts?terminalUuid=${T}&status=DISPUTED&pageSize=5`, undefined, tk);
  204 |     expect(JSON.stringify(list.body)).toContain('DISPUTED');
  205 | });
  206 | 
  207 | test('B-09b short count within the threshold reconciles without a note', async () => {
  208 |     await pinIn(page, S.users.admin.pin);
  209 |     await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
  210 |     await openShiftUi(page, 500);
  211 |     await nav(page, '/pos/shift');
  212 |     await page.getByTestId('shift-start-close').click();
  213 |     await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
  214 |     await page.getByTestId('close-count').fill('450');      // 50 short, threshold 100
  215 |     await expect(page.getByTestId('close-submit')).toBeEnabled();
  216 |     await page.getByTestId('close-submit').click();
  217 |     await expect(page.getByTestId('close-result')).toContainText(/reconciled/i, { timeout: 90_000 });
  218 | });
  219 | 
```