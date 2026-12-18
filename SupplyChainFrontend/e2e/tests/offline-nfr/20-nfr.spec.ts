import { Page } from '@playwright/test';
import { fresh, search, seed } from '../till';
import { expect, test } from './fixture';
import { ofSeed, pinToken, stockOf } from './data';
import { addTile, backToSell, goOffline, goOnline, drained, localOrders, newSale, sellCash } from './helpers';
import { call } from '../api';

const s = seed();
const of = ofSeed();
const P = of.products;

async function begin(page: Page) {
    await page.context().setOffline(false);
    if (await page.getByTestId('receipt-new').isVisible().catch(() => false)) await page.getByTestId('receipt-new').click();
    if (await page.getByTestId('pos-settings').isVisible().catch(() => false)) await backToSell(page);
    if (await page.getByTestId('pos-payment').isVisible().catch(() => false)) await page.locator('a.pos-btn[href="/pos/sell"]').first().click();
    await fresh(page);
    // first boot of a fresh device: wait for the initial pull (stock arrives with it)
    await expect(page.getByTestId('pos-stale')).toHaveCount(0, { timeout: 240_000 });
}
test.beforeEach(async ({ page }) => begin(page));
test.afterEach(async ({ page }) => { await page.context().setOffline(false); await page.setViewportSize({ width: 1280, height: 800 }); });

const noHScroll = async (page: Page) => expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(1);
async function inViewport(page: Page, testid: string) {
    const b = await page.getByTestId(testid).first().boundingBox();
    const vp = page.viewportSize()!;
    expect(b, testid + ' has a box').toBeTruthy();
    expect(b!.x).toBeGreaterThanOrEqual(-1);
    expect(b!.y).toBeGreaterThanOrEqual(-1);
    expect(b!.x + b!.width).toBeLessThanOrEqual(vp.width + 1);
    expect(b!.y + b!.height).toBeLessThanOrEqual(vp.height + 1);
}

for (const [w, h, id] of [[1024, 768, 'P-01 tablet landscape 1024x768'], [768, 1024, 'P-01 tablet portrait 768x1024']] as const) {
    test(`${id}: full sale, nothing clipped`, async ({ page }) => {
        await page.setViewportSize({ width: w, height: h });
        await page.waitForTimeout(300);
        await noHScroll(page);
        await inViewport(page, 'pos-topbar');
        await search(page, P.OF1.name);
        await expect(page.getByTestId(`pos-tile-${P.OF1.sku}`)).toBeVisible();
        await inViewport(page, `pos-tile-${P.OF1.sku}`);
        await page.getByTestId(`pos-tile-${P.OF1.sku}`).click();
        for (const t of ['pos-cart', 'pos-pay', 'pos-quick-cash', 'pos-grand-total', 'pos-customer']) { await expect(page.getByTestId(t)).toBeVisible(); await inViewport(page, t); }
        await noHScroll(page);
        await page.screenshot({ path: `${__dirname}/shots/p01-${w}x${h}-sell.png` });
        await page.getByTestId('pos-pay').click();
        await expect(page.getByTestId('pos-payment')).toBeVisible();
        for (const t of ['pay-total', 'pay-add']) { await inViewport(page, t); }
        await noHScroll(page);
        await page.screenshot({ path: `${__dirname}/shots/p01-${w}x${h}-pay.png` });
        await page.getByTestId('pay-add').click();
        await page.getByTestId('pay-confirm').click();
        await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
        await inViewport(page, 'receipt-new');
        await noHScroll(page);
        await page.screenshot({ path: `${__dirname}/shots/p01-${w}x${h}-receipt.png` });
    });
}

test('P-02 phone 390x844: usable (bottom nav, cart, pay)', async ({ page }) => {
    await page.setViewportSize({ width: 390, height: 844 });
    await page.waitForTimeout(300);
    await noHScroll(page);
    await search(page, P.OF1.name);
    await expect(page.getByTestId(`pos-tile-${P.OF1.sku}`)).toBeVisible();
    await page.getByTestId(`pos-tile-${P.OF1.sku}`).click();
    await page.screenshot({ path: `${__dirname}/shots/p02-products.png` });
    await page.locator('.pos-bottom button', { hasText: 'Cart' }).click();
    await expect(page.getByTestId('pos-pay')).toBeVisible();
    await inViewport(page, 'pos-pay');
    await expect(page.getByTestId(`pos-line-${P.OF1.sku}`)).toBeVisible();
    await noHScroll(page);
    await page.screenshot({ path: `${__dirname}/shots/p02-cart.png` });
    await page.getByTestId('pos-pay').click();
    await expect(page.getByTestId('pos-payment')).toBeVisible();
    await inViewport(page, 'pay-add');
    await page.screenshot({ path: `${__dirname}/shots/p02-pay.png` });
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    await noHScroll(page);
    await page.screenshot({ path: `${__dirname}/shots/p02-receipt.png` });
});

test('P-03 keyboard: search focused on load, barcode+Enter adds, F8 pays, Tab order sane', async ({ page }) => {
    // focus: after the till loads, the search box has focus
    await page.reload();
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 90_000 });
    await fresh(page);
    // first boot of a fresh device: wait for the initial pull (stock arrives with it)
    await expect(page.getByTestId('pos-stale')).toHaveCount(0, { timeout: 240_000 });
    const box = page.getByPlaceholder(/Search name, SKU/);
    await expect(box).toBeFocused({ timeout: 10_000 });
    // scanner: type barcode quickly + Enter
    await page.keyboard.type(P.OF1.barcode, { delay: 5 });
    await page.keyboard.press('Enter');
    await expect(page.getByTestId(`pos-line-${P.OF1.sku}`)).toBeVisible();
    await expect(page.getByTestId('pos-item-count')).toHaveText('1');
    // scan same again: quantity 2, still one line
    await page.keyboard.type(P.OF1.barcode, { delay: 5 });
    await page.keyboard.press('Enter');
    await expect(page.getByTestId(`pos-line-${P.OF1.sku}`).getByRole('button', { name: 'Quantity' })).toHaveText('2');
    // F8 -> payment
    await page.keyboard.press('F8');
    await expect(page.getByTestId('pos-payment')).toBeVisible();
    // Enter in the amount field adds the cash tender; then the confirm button is reachable by keyboard
    await page.getByTestId('pay-amount').focus();
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('pay-tender')).toHaveCount(1);
    const confirm = page.getByTestId('pay-confirm');
    await confirm.focus();
    await expect(confirm).toBeFocused();
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    await newSale(page);
    // Tab order on the till: walk 40 tabs, every stop must be a visible, enabled control (no trap on hidden elements)
    await search(page, P.OF1.name);
    await page.getByTestId(`pos-tile-${P.OF1.sku}`).click();
    await page.getByPlaceholder(/Search name, SKU/).focus();
    const stops: string[] = [];
    for (let i = 0; i < 40; i++) {
        await page.keyboard.press('Tab');
        stops.push(await page.evaluate(() => {
            const e = document.activeElement as HTMLElement | null;
            if (!e || e === document.body) return 'BODY';
            const r = e.getBoundingClientRect();
            const visible = r.width > 0 && r.height > 0;
            return `${e.tagName.toLowerCase()}[${e.getAttribute('aria-label') || e.getAttribute('data-testid') || (e.textContent || '').trim().slice(0, 20)}]${visible ? '' : ' HIDDEN'}`;
        }));
    }
    console.log('P-03 tab stops:', stops.join(' > '));
    expect(stops.filter(x => x.endsWith('HIDDEN'))).toEqual([]);
    expect(new Set(stops).size).toBeGreaterThan(5);
    // Pay button reachable by Tab
    expect(stops.some(x => /PAY|pos-pay/i.test(x))).toBe(true);
});

test('P-04 zero console errors across a full sale flow (online + offline + sync)', async ({ page }) => {
    const errors: string[] = [];
    const failed: string[] = [];
    page.on('console', m => { if (m.type() === 'error') errors.push(m.text().slice(0, 300)); });
    page.on('pageerror', e => errors.push('PAGEERROR ' + String(e).slice(0, 300)));
    page.on('response', r => { if (r.status() >= 400) failed.push(`${r.status()} ${r.request().method()} ${r.url().replace(/^.*\/api\//, '')}`); });
    // lock + unlock, search, add 2 products, qty change, line discount, customer, card sale, history, settings
    await addTile(page, P.OF1, 1);
    await addTile(page, P.OF2, 1);
    await page.getByTestId(`pos-line-${P.OF1.sku}`).getByTestId('pos-plus').click();
    await page.getByTestId('pos-customer').click();
    await page.getByTestId('pos-customer-search').fill(of.customer.phone);
    await page.getByRole('button', { name: new RegExp(of.customer.name) }).first().click();
    await page.getByTestId('pos-pay').click();
    await page.getByTestId('pay-method-CARD').click();
    await page.getByTestId('pay-ref').fill('P04-REF');
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    await newSale(page);
    await page.locator('a[aria-label="History"]').click();
    await expect(page.getByTestId('history-server').or(page.getByTestId('history-local')).first()).toBeVisible({ timeout: 60_000 });
    await page.locator('a[aria-label="Sell"]').click(); await expect(page.getByTestId('pos-sell')).toBeVisible();
    // offline sale and reconnect
    await goOffline(page);
    await sellCash(page, P.OF1, 1);
    await newSale(page);
    await goOnline(page);
    await drained(page, 150_000);
    await page.getByTestId('pos-lock').click();
    await expect(page.getByTestId('pos-pin')).toBeVisible();
    console.log('P-04 console errors:', JSON.stringify(errors, null, 1));
    console.log('P-04 failed http responses:', JSON.stringify(failed, null, 1));
    // offline phases legitimately log network failures from the browser; app errors must be zero
    const appErrors = errors.filter(e => !/ERR_INTERNET_DISCONNECTED|Failed to load resource|net::ERR/i.test(e));
    expect(appErrors).toEqual([]);
    const serverErrs = failed.filter(f => /^5\d\d/.test(f));
    expect(serverErrs).toEqual([]);
});

test('P-05 performance: add-to-cart latency and payment completion time', async ({ page }) => {
    const prods = [P.OF1, P.OF2, P.OF5, P.OF6, ...of.services.slice(0, 8)];
    const times: number[] = [];
    for (const p of prods) {
        await search(page, p.name);
        const tile = page.getByTestId(`pos-tile-${p.sku}`);
        await expect(tile).toBeVisible();
        const ms = await page.evaluate(async (sku) => {
            const tileEl = document.querySelector(`[data-testid="pos-tile-${sku}"]`) as HTMLElement;
            const t0 = performance.now();
            tileEl.click();
            await new Promise<void>(res => {
                const check = () => document.querySelector(`[data-testid="pos-line-${sku}"]`) ? res() : requestAnimationFrame(check);
                check();
            });
            return performance.now() - t0;
        }, p.sku);
        times.push(ms);
    }
    times.sort((a, b) => a - b);
    const median = times[Math.floor(times.length / 2)];
    console.log('P-05 add-to-cart ms:', times.map(t => t.toFixed(0)).join(','), 'median', median.toFixed(0), 'max', times[times.length - 1].toFixed(0));
    expect(median).toBeLessThan(100);
    // payment completion: offline (pure local) and online (API bound)
    await page.getByTestId('pos-clear').click(); await page.getByTestId('pos-clear').click();
    await addTile(page, P.OF1, 1);
    await goOffline(page);
    let t0 = Date.now();
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    const offlineMs = Date.now() - t0;
    await newSale(page);
    await goOnline(page);
    await drained(page, 150_000);
    await addTile(page, P.OF1, 1);
    t0 = Date.now();
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    const onlineMs = Date.now() - t0;
    console.log(`P-05 payment complete: offline(local) ${offlineMs} ms, online ${onlineMs} ms (API is ~4-6 s/call in this env)`);
    expect(offlineMs).toBeLessThan(2000);
    test.info().annotations.push({ type: 'perf', description: `online payment ${onlineMs} ms; add-to-cart median ${median.toFixed(0)} ms` });
});

test('P-05b payment complete online < 2 s (API-bound; fails in this loaded environment)', async ({ page }) => {
    await addTile(page, P.OF1, 1);
    const t0 = Date.now();
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 60_000 });
    const ms = Date.now() - t0;
    console.log('P-05b online payment complete ms:', ms);
    expect(ms).toBeLessThan(2000);
});

test('P-06 large basket: 60 lines sell and total correctly', async ({ page }) => {
    test.setTimeout(480_000);
    const svc = of.services as any[];
    expect(svc.length).toBe(60);
    let expected = 0;
    for (const p of svc) {
        await search(page, p.name);
        await page.getByTestId(`pos-tile-${p.sku}`).click();
        expected += p.price;
    }
    await page.getByPlaceholder(/Search name, SKU/).fill('');
    await expect(page.getByTestId('pos-item-count')).toHaveText('60');
    const grand = Math.round(expected * 1.18 * 100) / 100;
    await expect(page.getByTestId('pos-grand-total')).toContainText(grand.toLocaleString('en-US', { minimumFractionDigits: 2 }));
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible({ timeout: 120_000 });
    await expect(page.getByTestId('receipt-total')).toContainText(grand.toLocaleString('en-US', { minimumFractionDigits: 2 }));
    const num = (await page.getByTestId('receipt-number').innerText()).trim();
    const o = (await localOrders(page)).find(x => x.payload.offlineNumber === num || x.orderNumber === num);
    expect(o.payload.lines.length).toBe(60);
    await expect.poll(async () => (await localOrders(page)).find(x => x.localId === o.localId)?.syncStatus, { timeout: 150_000 }).toBe('synced');
    const t = await pinToken();
    const sv = (await localOrders(page)).find(x => x.localId === o.localId);
    const r = await call('GET', `pos/orders/${sv.orderUuid}`, undefined, t);
    const body = r.body.result ?? r.body;
    expect((body.lines ?? []).length).toBe(60);
    expect(Math.abs(Number(body.grandTotal) - grand)).toBeLessThan(0.02);
});
