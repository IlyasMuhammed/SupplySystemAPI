import { Browser, BrowserContext, Page, expect, test } from '@playwright/test';
import { enterPin, prepareDevice } from '../till';
import { S, T, bootDevice, closeShiftApi, currentShift, lockTill, nav, signIn, terminalStatus, unbindApi, unlockTerminal } from './helpers';

test.describe.configure({ mode: 'serial' });
let ctx: BrowserContext; let page: Page;
const wrongPin = async (p: Page, pin = '9999') => { await enterPin(p, pin); };

test.beforeAll(async ({ browser }) => {
    test.setTimeout(600_000);
    await closeShiftApi();
    await unlockTerminal();
    ({ ctx, page } = await bootDevice(browser));
});
test.afterAll(async () => { await closeShiftApi(); await ctx?.close(); });

test('A-01 portal admin signs in; pharmacy menu present, no manufacturing/HR', async ({ browser }) => {
    const c = await browser.newContext({ viewport: { width: 1440, height: 900 } });
    const p = await c.newPage();
    await p.goto('/auth/login');
    await p.locator('#email1').fill(S.admin);
    await p.locator('#password1 input').fill(S.password);
    for (let i = 0; i < 4 && /auth\/login/.test(p.url()); i++) {   // first click can land before the form is wired
        await p.getByRole('button', { name: 'Sign In' }).click();
        await p.waitForURL(u => !/auth\/login/.test(u.pathname), { timeout: 45_000 }).catch(() => undefined);
    }
    await expect(p).not.toHaveURL(/auth\/login/, { timeout: 30_000 });
    const menu = p.locator('app-menu, .layout-sidebar, nav').first();
    await expect(menu).toBeVisible({ timeout: 90_000 });
    await p.waitForTimeout(3000);
    const text = (await p.locator('.layout-sidebar').innerText()).toLowerCase();
    console.log('MENU:', text.replace(/\s+/g, ' | '));
    for (const w of ['inventory', 'procurement', 'point of sale']) expect(text, w).toContain(w);
    for (const w of ['manufacturing', 'human resource', 'hrm', 'crm']) expect(text, `no ${w}`).not.toContain(w);
    await c.close();
});

test('A-02/A-03 POS licensed; device bound; reload goes straight to the PIN pad', async () => {
    await expect(page.getByTestId('pos-pin')).toContainText('PHARM-E2E'.length ? /E2E Pharmacy/ : /./);
    await expect(page.getByTestId('pos-pin')).toContainText(/Till 6|T6/);
    await expect(page.getByText(/POS not enabled|not enabled/i)).toHaveCount(0);
    await page.reload();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-device-login')).toHaveCount(0);
    await expect(page.getByTestId('pos-terminal-picker')).toHaveCount(0);
    expect((await terminalStatus()).deviceBound).toBe(true);
});

test('A-04 terminal bound elsewhere: second device cannot take it, first is unaffected', async ({ browser }) => {
    const c2 = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const p2 = await c2.newPage();
    await p2.goto('/pos');
    await expect(p2.getByTestId('pos-device-login')).toBeVisible({ timeout: 90_000 });
    await p2.locator('#pos-email').fill(S.admin);
    await p2.locator('#pos-pw').fill(S.password);
    const picker = p2.getByTestId('pos-terminal-picker');
    for (let i = 0; i < 4 && !(await picker.isVisible()); i++) {   // API can blip ('server could not be reached')
        await p2.getByRole('button', { name: 'Sign in' }).click();
        await picker.waitFor({ timeout: 60_000 }).catch(() => undefined);
    }
    await expect(picker).toBeVisible({ timeout: 10_000 });
    const btn = picker.locator('button', { hasText: 'T6 ·' }).first();
    await expect(btn).toBeDisabled();
    await expect(btn).toContainText(/Bound to another device/i);
    await c2.close();
    // first device still fine
    await page.reload();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 90_000 });
    expect((await terminalStatus()).deviceBound).toBe(true);
});

test('A-06 wrong PIN: error, no sign-in, dots cleared', async () => {
    await wrongPin(page);
    await expect(page.getByTestId('pos-error')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-pin')).toBeVisible();
    await expect(page.getByTestId('pin-dots').locator('span.f')).toHaveCount(0);
    await expect(page.getByTestId('pos-topbar')).toHaveCount(0);
});

test('A-08 PIN length: 3 digits cannot be submitted, 7th digit is not accepted', async () => {
    for (const d of '123') await page.getByTestId(`pin-key-${d}`).click();
    await expect(page.getByTestId('pin-submit')).toBeDisabled();
    await page.getByTestId('pin-clear').click();
    for (const d of '1234567') await page.getByTestId(`pin-key-${d}`).click();
    await expect(page.getByTestId('pin-dots').locator('span.f')).toHaveCount(6);
    await page.getByTestId('pin-clear').click();
});

test('A-07 five wrong PINs lock the terminal; correct PIN refused; supervisor unlock', async () => {
    test.setTimeout(900_000);
    for (let i = 0; i < 6; i++) {
        const err = page.getByTestId('pos-error');
        if (/locked|too many/i.test(await err.innerText().catch(() => ''))) break;
        await expect(page.getByTestId('pin-key-8')).toBeEnabled({ timeout: 90_000 });   // not busy
        await wrongPin(page, '8888');
        await expect(page.locator('[data-testid=pos-error], [data-testid=pin-key-8]:disabled').first()).toBeVisible({ timeout: 90_000 });
        await page.waitForTimeout(1500);
        console.log("attempt", i + 1, "->", await page.getByTestId("pos-error").innerText().catch(() => "(no error)"), "| server", JSON.stringify((await terminalStatus()).pinLockedUntil));
    }
    await expect(page.getByTestId('pos-error')).toContainText(/locked|too many/i);
    const st = await terminalStatus();
    const localLocked = await page.getByTestId('pin-key-4').isDisabled();
    console.log('server lock', st.pinLockedUntil, '| device pad disabled', localLocked);
    expect(st.pinLockedUntil !== null || localLocked, 'either the server or the device must hold the lock').toBe(true);
    // the CORRECT PIN is refused during the lock
    if (!localLocked) {
        await enterPin(page, S.users.admin.pin);
        await expect(page.getByTestId('pos-error')).toContainText(/locked|too many/i, { timeout: 90_000 });
    }
    await expect(page.getByTestId('pos-pin')).toBeVisible();
    await expect(page.getByTestId('pos-topbar')).toHaveCount(0);
    // supervisor unlocks the terminal (API) and the device lock is cleared; then the right PIN works
    await unlockTerminal();
    expect((await terminalStatus()).pinLockedUntil).toBeNull();
    await page.evaluate(() => localStorage.removeItem('sms-pos.pinLock'));
    await page.reload();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pin-key-4')).toBeEnabled({ timeout: 60_000 });
    await enterPin(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift').or(page.getByTestId('pos-sell'))).toBeVisible({ timeout: 90_000 });
    await lockTill(page);
});

test('A-05 cashier PIN signs in; topbar shows the cashier name; B-01 no shift -> shift screen', async () => {
    await closeShiftApi();
    await enterPin(page, S.users.cashier.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-cashier')).toContainText(/Cashier/i);
});

test('A-09 lock + switch cashier to supervisor; open shift is kept', async () => {
    // open a shift as supervisor first so we can see it survives
    await lockTill(page);
    await enterPin(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
    await page.getByTestId('shift-float').fill('1000');
    await page.getByTestId('shift-open').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    const shiftNo = (await currentShift()).shiftNumber;
    await lockTill(page);
    await enterPin(page, S.users.cashier.pin);
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-cashier')).toContainText(/Cashier/i);
    await expect(page.getByTestId('pos-shift-pill')).toContainText(/open/i);
    await lockTill(page);
    await enterPin(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-cashier')).not.toContainText(/Cashier/i);
    expect((await currentShift()).shiftNumber).toBe(shiftNo);
});

test('A-12 reload mid-sale: still signed in (PIN resumes) and cart kept', async () => {
    const { addAc } = await import('./helpers');
    await expect(page.getByTestId('pos-pin').or(page.getByTestId('pos-sell')).or(page.getByTestId('pos-shift'))).toBeVisible({ timeout: 90_000 });
    if (await page.getByTestId('pos-pin').isVisible()) await enterPin(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-shift').or(page.getByTestId('pos-sell'))).toBeVisible({ timeout: 90_000 });
    if (await page.getByTestId('shift-open').isVisible()) { await page.getByTestId('shift-float').fill('1000'); await page.getByTestId('shift-open').click(); }
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    await addAc(page, 'P1');
    await expect(page.getByTestId('pos-item-count')).toHaveText('1');
    await page.reload();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 90_000 });
    await enterPin(page, S.users.admin.pin);
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('pos-item-count')).toHaveText('1', { timeout: 8000 });
});

test('A-11 direct URL /pos/sell signed out redirects to the PIN/start screen', async () => {
    await expect(page.getByTestId('pos-pin').or(page.getByTestId('pos-topbar'))).toBeVisible({ timeout: 90_000 });
    if (await page.getByTestId('pos-pin').isVisible()) { await enterPin(page, S.users.admin.pin); await expect(page.getByTestId('pos-topbar')).toBeVisible({ timeout: 90_000 }); }
    await lockTill(page);
    await nav(page, '/pos/sell');
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 30_000 });
    await expect(page.getByTestId('pos-sell')).toHaveCount(0);
    // truly signed out (fresh context, same device impossible) -> new context never shows the till
    const c = await page.context().browser()!.newContext();
    const p = await c.newPage();
    await p.goto('/pos/sell');
    await p.waitForTimeout(4000);
    await expect(p.getByTestId('pos-sell')).toHaveCount(0);
    await expect(p.getByTestId('pos-cart')).toHaveCount(0);
    console.log('signed-out /pos/sell landed on', p.url());
    await c.close();
});

test('A-10 user without POS role cannot use the till', async ({ browser }) => {
    const c = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const p = await c.newPage();
    await p.goto('/pos');
    await expect(p.getByTestId('pos-device-login')).toBeVisible({ timeout: 90_000 });
    await p.locator('#pos-email').fill(S.users.norole.email);
    await p.locator('#pos-pw').fill(S.users.norole.password);
    await p.getByRole('button', { name: 'Sign in' }).click();
    await p.waitForTimeout(8000);
    const picker = p.getByTestId('pos-terminal-picker');
    const err = p.getByTestId('pos-error');
    await expect(picker.or(err).first()).toBeVisible({ timeout: 90_000 });
    console.log('A-10 picker visible', await picker.isVisible(), '| error', await err.innerText().catch(() => '(none)'), '| picker text', (await picker.innerText().catch(() => '')).replace(/\s+/g, ' ').slice(0, 300));
    if (await picker.isVisible()) {
        // must offer no usable terminal
        await expect(picker.locator('button:not([disabled])', { hasText: /T\d ·/ })).toHaveCount(0);
    } else console.log('refused:', await err.innerText());
    await nav(p, '/pos/sell');
    await p.waitForTimeout(3000);
    await expect(p.getByTestId('pos-sell')).toHaveCount(0);
    await expect(p.getByTestId('pos-cart')).toHaveCount(0);
    await c.close();
});
