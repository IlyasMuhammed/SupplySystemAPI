import { Page } from '@playwright/test';
import { call as callRaw, login as loginRaw } from '../api';
export async function call(m: string, p: string, b?: unknown, t?: string) {
    for (let i = 0; ; i++) { try { return await callRaw(m, p, b, t); } catch (e) { if (i >= 5) throw e; await new Promise(r => setTimeout(r, 5000)); } }
}
const login = async (e: string, p: string) => { for (let i = 0; ; i++) { try { return await loginRaw(e, p); } catch (x) { if (i >= 5) throw x; await new Promise(r => setTimeout(r, 5000)); } } };
import { seed, ADMIN } from '../till';

export const S = seed();
export const T = S.terminals.T6 as string;
let _tk: Promise<string> | null = null; let _tkAt = 0;
export const adminToken = () => { if (!_tk || Date.now() - _tkAt > 600_000) { _tkAt = Date.now(); _tk = login(ADMIN.email, ADMIN.password); } return _tk!; };
export const ok = (r: { status: number; body: any }, what: string) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 300)}`); return r.body.result ?? r.body; };

/** Terminal-scoped PIN token (supervisor). */
export async function pinToken(pin = '4321') {
    // A real PIN sign-in rotates that user's tokens and would log the till's own admin session out, so probe with the portal admin token.
    if (pin === '4321') return { status: 200, body: { result: { accessToken: await adminToken() } } } as { status: number; body: any };
    const r = await call('POST', 'pos/auth/pin', { terminalUuid: T, pin }, await adminToken());
    return r;
}
export async function currentShift(): Promise<any | null> {
    const p = await pinToken();
    if (p.status !== 200) return null;
    const r = await call('GET', `pos/terminals/${T}/shifts/current`, undefined, p.body.result.accessToken);
    return r.status === 200 ? r.body.result : null;
}
/** Close whatever shift is on T6 through the API (supervisor), so a spec starts clean. */
export async function closeShiftApi(): Promise<void> {
    const p = await pinToken(); if (p.status !== 200) return;
    const tk = p.body.result.accessToken;
    const sh = (await call('GET', `pos/terminals/${T}/shifts/current`, undefined, tk)).body?.result;
    if (!sh) return;
    await call('PATCH', `pos/shifts/${sh.uuid}/close`, { actualCashClosing: Math.max(0, sh.expectedCashClosing ?? 0), varianceNote: 'E2E cleanup' }, tk);
}
export async function unlockTerminal() {
    await call('POST', `pos/terminals/${T}/unlock`, {}, await adminToken());
}
export async function terminalStatus() {
    return (await call('GET', `pos/terminals/${T}/status`, undefined, await adminToken())).body?.result;
}

import { Browser, BrowserContext, expect } from '@playwright/test';
import { enterPin } from '../till';
import { readFileSync } from 'node:fs';
export const AC = JSON.parse(readFileSync(new URL('./ac-data.json', `file:///${__dirname.replace(/\\/g, '/')}/`), 'utf8')) as any;

export async function unbindApi() { await call('POST', `pos/terminals/${T}/unbind`, {}, await adminToken()); }

/** New browser context (= a new device) bound to T6 and sitting on the PIN pad. */
export async function bootDevice(browser: Browser): Promise<{ ctx: BrowserContext; page: Page }> {
    await unbindApi();
    const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } });
    const page = await ctx.newPage();
    await prepareDeviceAc(page);
    return { ctx, page };
}

export async function signIn(page: Page, pin: string) {
    await enterPin(page, pin);
    await expect(page.getByTestId('pos-shift').or(page.getByTestId('pos-sell')).or(page.getByTestId('pos-shift-close'))).toBeVisible({ timeout: 90_000 });
}

/** In-app navigation without a reload (a reload locks the till). */
export async function nav(page: Page, path: string) {
    await page.evaluate(p => { history.pushState({}, '', p); window.dispatchEvent(new PopStateEvent('popstate', { state: {} })); }, path);
}

export async function lockTill(page: Page) {
    await expect(page.getByTestId('pos-lock')).toBeVisible({ timeout: 60_000 });
    await page.getByTestId('pos-lock').click();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 30_000 });
}

/** Adds one AC product to the cart through search. */
export async function addAc(page: Page, key: 'P1' | 'P2') {
    const p = AC.products[key];
    await page.getByPlaceholder(/Search name, SKU/).fill(p.name);
    await page.getByTestId(`pos-tile-${p.sku}`).click();
}

/** Sells one AC item: 'CASH' / 'CARD' quick-pay, or 'CREDIT' on account for the AC credit customer. Returns once on the receipt. */
export async function sell(page: Page, key: 'P1' | 'P2', how: 'CASH' | 'CARD' | 'CREDIT') {
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 60_000 });
    await addAc(page, key);
    await expect(page.getByTestId('pos-pay')).toBeEnabled();
    if (how === 'CREDIT') {
        await page.getByTestId('pos-customer').click();
        await page.getByTestId('pos-customer-search').fill(AC.customer.phone);
        await page.getByRole('button', { name: /E2E AC Credit Customer/ }).first().click();
        await page.getByTestId('pos-pay').click();
        await page.getByTestId('pay-method-ON_ACCOUNT').click();
        await page.getByTestId('pay-add').click();
    } else {
        await page.getByTestId(how === 'CASH' ? 'pos-quick-cash' : 'pos-quick-card').click();
        const ref = page.getByTestId('pay-ref');
        const confirm = page.getByTestId('pay-confirm');
        await expect(confirm.or(page.getByTestId('receipt-new')).or(ref)).toBeVisible({ timeout: 60_000 });
        if (await ref.isVisible() && !(await confirm.isVisible())) { await ref.fill('E2E-REF'); await page.getByTestId('pay-add').click(); }
    }
    const confirm = page.getByTestId('pay-confirm');
    const receipt = page.getByTestId('receipt-new');
    const deadline = Date.now() + 150_000;
    while (!(await receipt.isVisible()) && Date.now() < deadline) {
        if (await confirm.isVisible() && await confirm.isEnabled() && (how === 'CREDIT' || Date.now() > deadline - 120_000)) await confirm.click({ timeout: 5000 }).catch(() => undefined);
        await page.waitForTimeout(1500);
    }
    await expect(page.getByTestId('receipt-new')).toBeVisible({ timeout: 90_000 });
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 60_000 });
}

/** like till.prepareDevice but matches the terminal button by its T-code text (accessible name is 'Till 6T6 ...', so \b fails). */
export async function prepareDeviceAc(page: Page, who = ADMIN): Promise<void> {
    await page.goto('/pos');
    const device = page.getByTestId('pos-device-login');
    const pin = page.getByTestId('pos-pin');
    const picker = page.getByTestId('pos-terminal-picker');
    await expect(device.or(pin).or(picker)).toBeVisible({ timeout: 90_000 });
    if (await device.isVisible()) {
        await page.locator('#pos-email').fill(who.email);
        await page.locator('#pos-pw').fill(who.password);
        for (let i = 0; i < 4 && !(await picker.or(pin).isVisible()); i++) {   // the API blips ('server could not be reached'): retry
            await page.getByRole('button', { name: 'Sign in' }).click();
            await picker.or(pin).waitFor({ timeout: 60_000 }).catch(() => undefined);
        }
        await expect(picker.or(pin)).toBeVisible({ timeout: 10_000 });
    }
    if (await picker.isVisible()) {
        for (let i = 0; i < 3; i++) {   // bind can blip on the slow API
            const b = picker.locator('button', { hasText: 'T6 ·' }).first();
            if (await b.isVisible().catch(() => false) && await b.isEnabled().catch(() => false)) await b.click();
            if (await pin.waitFor({ timeout: 60_000 }).then(() => true, () => false)) break;
            console.log('bind attempt', i + 1, 'did not reach the PIN pad');
        }
        await expect(pin).toBeVisible({ timeout: 30_000 });
    }
}

/** enterPin with a retry when the API blips and the pad just stays there (no error shown). */
export async function pinIn(page: Page, pin: string) {
    for (let i = 0; i < 3; i++) {
        await expect(page.getByTestId('pin-key-1')).toBeEnabled({ timeout: 90_000 });
        await enterPin(page, pin);
        const gone = await page.getByTestId('pos-pin').waitFor({ state: 'hidden', timeout: 70_000 }).then(() => true, () => false);
        if (gone) return;
        if (await page.getByTestId('pos-error').isVisible().catch(() => false)) return;   // a real refusal, caller asserts
    }
}

/** Opens a shift on the shift screen; sets the variance threshold (store default is 0 here) and retries on API blips. */
export async function openShiftUi(page: Page, float: number, threshold = 100) {
    for (let i = 0; i < 4; i++) {
        await page.getByTestId('shift-float').fill(String(float));
        await page.locator('#sh-thr').fill(String(threshold));
        await page.getByTestId('shift-open').click();
        const ok = await page.getByTestId('pos-sell').waitFor({ timeout: 60_000 }).then(() => true, () => false);
        if (ok) return;
        if (await page.getByText(/session has expired/i).isVisible().catch(() => false)) {   // FINDING: another sign-in of the same user elsewhere killed this till session
            console.log('SESSION-EXPIRED during open shift: re-signing in with PIN');
            await page.getByTestId('pos-lock').click();
            await pinIn(page, '4321');
            await expect(page.getByTestId('pos-shift')).toBeVisible({ timeout: 90_000 });
        }
    }
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 30_000 });
}

/** Fills the close form and submits; if the PIN sign-in had silently fallen back to an offline session ("session has expired"), re-signs in and retries. */
export async function submitClose(page: Page, count: number, note?: string, pin = '4321') {
    for (let i = 0; i < 4; i++) {
        await page.getByTestId('close-count').fill(String(count));
        if (note) await page.getByTestId('close-note').fill(note);
        await page.getByTestId('close-submit').click();
        const done = await page.getByTestId('close-result').or(page.getByText(/session has expired|already (DISPUTED|RECONCILED)/i)).first().waitFor({ timeout: 150_000 }).then(() => true, () => false);
        if (await page.getByTestId('close-result').isVisible().catch(() => false)) return;
        if (await page.getByText(/already (DISPUTED|RECONCILED)/i).isVisible().catch(() => false)) { console.log('close answered slowly; shift already closed server-side'); return; }
        if (await page.getByText(/session has expired/i).isVisible().catch(() => false)) {
            console.log('SESSION-EXPIRED on close (offline PIN fallback): re-signing in');
            await page.getByTestId('pos-lock').click();
            await pinIn(page, pin);
            await expect(page.getByTestId('pos-shift-close')).toBeVisible({ timeout: 90_000 });
        }
    }
}
