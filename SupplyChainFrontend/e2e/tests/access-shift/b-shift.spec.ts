import { BrowserContext, Page, expect, test } from '@playwright/test';
import { enterPin } from '../till';
import { submitClose, AC, S, T, call, adminToken, bootDevice, closeShiftApi, currentShift, lockTill, nav, openShiftUi, pinIn, pinToken, sell, signIn, unlockTerminal } from './helpers';

test.describe.configure({ mode: 'serial' });
let ctx: BrowserContext; let page: Page;
const num = (t: string) => Number((t.match(/-?[\d,]+\.\d+|-?[\d,]+/)?.[0] ?? 'NaN').replace(/,/g, ''));
const tile = (label: string) => page.locator('[data-testid="shift-tiles"] .pos-kpi', { hasText: label }).first().locator('.v');
const refresh = async () => { await page.locator('button:has(i.pi-refresh)').first().click({ timeout: 90_000 }); await page.waitForTimeout(2500); };
const expected = async () => num(await page.getByTestId('shift-expected').innerText());

test.beforeAll(async ({ browser }) => {
    test.setTimeout(600_000);
    await closeShiftApi();
    await unlockTerminal();
    ({ ctx, page } = await bootDevice(browser));
});
test.afterAll(async () => { await closeShiftApi(); await ctx?.close(); });

test('B-01 no shift: cashier is sent to the shift screen and cannot sell', async () => {
    await pinIn(page, S.users.cashier.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('shift-ask')).toBeVisible();          // cashier cannot open
    await nav(page, '/pos/sell');
    await page.waitForTimeout(2000);
    await expect(page.getByTestId('pos-sell')).toHaveCount(0);
    await expect(page.getByTestId('pos-shift')).toBeVisible();
});

test('B-04 blank / negative float rejected (UI and API)', async () => {
    await lockTill(page);
    await pinIn(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('shift-open')).toBeDisabled();          // blank
    await page.getByTestId('shift-float').fill('-1');
    await expect(page.getByTestId('shift-open')).toBeDisabled();
    await page.getByTestId('shift-float').fill('');
    const p = await pinToken();
    const r = await call('POST', `pos/terminals/${T}/shifts`, { openingFloat: -1 }, p.body.result.accessToken);
    console.log('API negative float ->', r.status, JSON.stringify(r.body).slice(0, 200));
    expect(r.status).toBeGreaterThanOrEqual(400);
    expect(await currentShift()).toBeNull();
});

test('B-02 open shift with float 5,000; pill shows OPEN', async () => {
    await openShiftUi(page, 5000);
    await expect(page.getByTestId('pos-shift-pill')).toContainText(/open/i);
    const sh = await currentShift();
    expect(sh.status).toBe('OPEN'); expect(sh.openingFloat).toBe(5000);
    console.log('shift', sh.shiftNumber, 'threshold', sh.varianceThreshold);
    await nav(page, '/pos/shift');
    await expect(page.getByTestId('pos-shift')).toContainText(sh.shiftNumber);
});

test('B-03 second shift on the same terminal is refused', async () => {
    const p = await pinToken();
    const r = await call('POST', `pos/terminals/${T}/shifts`, { openingFloat: 100 }, p.body.result.accessToken);
    console.log('second shift ->', r.status, JSON.stringify(r.body).slice(0, 200));
    expect(r.status).toBeGreaterThanOrEqual(400);
    expect(JSON.stringify(r.body)).toMatch(/already has an active shift/i);
});

test('B-05/B-06 cash in 1,000 and cash out 2,000 move the expected cash', async () => {
    await expect(page.getByTestId('shift-expected')).toBeVisible({ timeout: 60_000 });
    expect(await expected()).toBe(5000);
    await page.getByTestId('shift-cash-in').click();
    await page.getByTestId('cash-amount').fill('1000');
    await page.getByTestId('cash-save').click();
    await expect(page.getByTestId('cash-save')).toBeHidden({ timeout: 60_000 });
    await page.getByTestId('shift-cash-out').click();
    await page.getByTestId('cash-amount').fill('2000');
    await page.getByTestId('cash-save').click();
    await expect(page.getByTestId('cash-save')).toBeHidden({ timeout: 60_000 });
    await expect.poll(async () => { await refresh(); return expected(); }, { timeout: 120_000, intervals: [1000] }).toBe(4000);
    const mv = page.getByTestId('shift-movements');
    await expect(mv).toContainText('IN'); await expect(mv).toContainText('OUT');
    await expect(mv).toContainText(/Float top up/i); await expect(mv).toContainText(/Safe drop/i);
});

test('B-13 shift tiles per tender: cash, card, on account, order count', async () => {
    test.setTimeout(600_000);
    await nav(page, '/pos/sell');
    await sell(page, 'P1', 'CASH');     // 100 + 18% = 118
    await sell(page, 'P2', 'CARD');     // 250 + 18% = 295
    await sell(page, 'P1', 'CREDIT');   // 118 on account
    await nav(page, '/pos/shift');
    await expect(page.getByTestId('shift-tiles')).toBeVisible();
    await expect.poll(async () => { await refresh(); return num(await tile('Orders').innerText()); }, { timeout: 180_000, intervals: [1000] }).toBe(3);
    expect(num(await tile('Cash sales').innerText())).toBe(118);
    expect(num(await tile('Card').innerText())).toBe(295);
    expect(num(await tile('On account').innerText())).toBe(118);
    expect(await expected()).toBe(4118);
});

test('B-10 start closing then resume: back to OPEN and selling works', async () => {
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    expect((await currentShift()).status).toBe('CLOSING');
    await page.getByTestId('close-resume').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    expect((await currentShift()).status).toBe('OPEN');
});

test('B-12 sales blocked while CLOSING (till and API)', async () => {
    await nav(page, '/pos/shift');
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    await nav(page, '/pos/sell');
    await page.waitForTimeout(2500);
    await expect(page.getByTestId('pos-sell')).toHaveCount(0);
    expect((await currentShift()).status).toBe('CLOSING');
    // cash movement refused by the server while closing
    const p = await pinToken(); const sh = await currentShift();
    const r = await call('POST', `pos/shifts/${sh.uuid}/cash-movements`, { direction: 'IN', amount: 5, reason: 'OTHER' }, p.body.result.accessToken);
    console.log('cash in while closing ->', r.status, JSON.stringify(r.body).slice(0, 160));
    expect(r.status).toBeGreaterThanOrEqual(400);
});

test('B-11 cashier without SHIFT_CLOSE cannot reach or call close', async () => {
    await lockTill(page);
    await pinIn(page, S.users.cashier.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });   // routed to shift screen, not the close page
    await expect(page.getByTestId('shift-start-close')).toHaveCount(0);
    await expect(page.getByRole('link', { name: /Continue closing/ })).toHaveCount(0);
    await nav(page, '/pos/shift/close');
    await page.waitForTimeout(2500);
    await expect(page.getByTestId('pos-shift-close')).toHaveCount(0);
    const c = await pinToken(S.users.cashier.pin);
    expect(c.status).toBe(200);
    const sh = await currentShift();
    const r = await call('PATCH', `pos/shifts/${sh.uuid}/close`, { actualCashClosing: 1 }, c.body.result.accessToken);
    console.log('cashier close ->', r.status);
    expect(r.status).toBe(403);
    const r2 = await call('PATCH', `pos/shifts/${sh.uuid}/start-close`, {}, c.body.result.accessToken);
    expect([400, 403]).toContain(r2.status);
    expect((await currentShift()).status).toBe('CLOSING');
});

test('B-08 close with exact count -> RECONCILED, variance 0', async () => {
    await lockTill(page);
    await pinIn(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });   // CLOSING -> close screen
    await expect(page.getByTestId('close-expected')).toContainText('4,118.00', { timeout: 60_000 });
    await page.getByTestId('close-count').fill('4118');
    await expect(page.getByTestId('close-variance')).toContainText('0.00');
    await submitClose(page, 4118);
    await expect(page.getByTestId('close-result')).toContainText(/reconciled/i, { timeout: 90_000 });
    await page.getByTestId('close-done').click();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 60_000 });
    expect(await currentShift()).toBeNull();
});

test('B-07 cash out above the drawer cash is refused or clearly warned', async () => {
    test.setTimeout(480_000);
    test.fail(true, 'APP BUG #2: a cash out larger than the drawer is accepted silently (expected cash goes negative)');
    await pinIn(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await openShiftUi(page, 1000);
    await nav(page, '/pos/shift');
    await expect(page.getByTestId('shift-expected')).toBeVisible({ timeout: 60_000 });
    await page.getByTestId('shift-cash-out').click();
    await page.getByTestId('cash-amount').fill('50000');       // drawer holds 1,000
    const dlg = page.locator('p-dialog');
    await expect(dlg.getByText(/exceed|more than|above|insufficient|not enough|only .* in the drawer/i)).toBeVisible({ timeout: 3000 }).catch(() => undefined);
    await page.getByTestId('cash-save').click();
    await page.waitForTimeout(8000);
    const stillOpen = await page.getByTestId('cash-save').isVisible();
    const warned = await dlg.getByText(/exceed|more than|above|insufficient|not enough|drawer/i).isVisible().catch(() => false);
    await page.keyboard.press('Escape');
    await refresh(); await refresh();
    const exp = await expected();
    if (!stillOpen && !warned) {   // undo the accepted cash out so the next case has a sane drawer
        const sh = await currentShift();
        await call('POST', `pos/shifts/${sh.uuid}/cash-movements`, { direction: 'IN', amount: 50000, reason: 'OTHER', note: 'E2E undo B-07' }, await adminToken());
        await refresh(); await refresh();
    }
    console.log('after 50,000 cash out: dialog open', stillOpen, 'warned', warned, 'expected cash', exp);
    expect(stillOpen || warned, `APP BUG B-07: a 50,000 cash out from a 1,000 drawer was accepted (expected cash now ${exp})`).toBe(true);
});

test('B-09 short count over the threshold needs a note and ends DISPUTED', async () => {
    test.setTimeout(480_000);
    if (await page.getByTestId('pos-pin').isVisible()) await pinIn(page, S.users.admin.pin);
    await closeShiftApi();   // B-07's shift has a distorted drawer if the bug is present: start from a clean shift
    await nav(page, '/pos/shift');
    await page.waitForTimeout(1500);
    await page.locator('button:has(i.pi-refresh)').first().click();
    await expect(page.getByTestId('shift-open')).toBeVisible({ timeout: 60_000 });
    await openShiftUi(page, 1000);
    await sell(page, 'P1', 'CASH');
    await nav(page, '/pos/shift');
    let exp = 0;
    await expect.poll(async () => { await refresh(); exp = await expected(); return num(await tile('Orders').innerText()); }, { timeout: 120_000, intervals: [1000] }).toBe(1);
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    await page.getByTestId('close-count').fill(String(exp - 150));
    await expect(page.getByTestId('close-variance')).toContainText('-150.00');
    await expect(page.getByTestId('close-submit')).toBeDisabled();       // note required (threshold 100)
    await page.getByTestId('close-note').fill('E2E short count: 150 missing');
    await expect(page.getByTestId('close-submit')).toBeEnabled();
    await submitClose(page, exp - 150, 'E2E short count: 150 missing');
    if (await page.getByTestId('close-result').isVisible().catch(() => false)) {
        await expect(page.getByTestId('close-result')).toContainText(/disputed/i);
        await page.getByTestId('close-done').click();
    }
    if (!(await page.getByTestId('pos-pin').isVisible().catch(() => false)) && await page.getByTestId('pos-lock').isVisible().catch(() => false)) await page.getByTestId('pos-lock').click();
    const tk = await adminToken();
    const list = await call('GET', `pos/shifts?terminalUuid=${T}&status=DISPUTED&pageSize=5`, undefined, tk);
    expect(JSON.stringify(list.body)).toContain('DISPUTED');
});

test('B-09b short count within the threshold reconciles without a note', async () => {
    await pinIn(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await openShiftUi(page, 500);
    await nav(page, '/pos/shift');
    await page.getByTestId('shift-start-close').click();
    await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
    await page.getByTestId('close-count').fill('450');      // 50 short, threshold 100
    await expect(page.getByTestId('close-submit')).toBeEnabled();
    await submitClose(page, 450);
    await expect(page.getByTestId('close-result')).toContainText(/reconciled/i, { timeout: 90_000 });
});
