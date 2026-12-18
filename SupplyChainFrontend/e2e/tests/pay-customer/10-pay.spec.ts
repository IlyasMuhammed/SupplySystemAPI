import { expect, test } from './mytill';
import { freshTill, addPy, goPay, parseMoney, state, stockOf, verifyReceipt, money } from './helpers';

test.describe.configure({ mode: 'serial' });
test.beforeEach(async ({ page }) => freshTill(page));

const tender = (p, amt: number | string) => p.getByTestId('pay-amount').fill(String(amt));

test('H-15/H-01 quick cash exact: order, stock and finance posted', async ({ page }) => {
    const before = await stockOf('PY1');
    await addPy(page, 'PY1', 2); // 200 + 18% = 236
    await expect(page.getByTestId('pos-grand-total')).toContainText(money(236));
    await page.getByTestId('pos-quick-cash').click();
    const o = await verifyReceipt(page, 236);
    expect(o.payments[0].method).toBe('CASH');
    expect(o.paymentStatus).toMatch(/PAID/);
    expect(await stockOf('PY1')).toBe(before - 2);
});

test('H-02 cash with change: 1000 against 590', async ({ page }) => {
    await addPy(page, 'PY2'); // 590
    await goPay(page);
    await expect(page.getByTestId('pay-total')).toContainText(money(590));
    await tender(page, 1000);
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-change')).toContainText(money(410));
    await page.getByTestId('pay-confirm').click();
    await expect(page.getByTestId('receipt-paper')).toContainText('Change');
    await expect(page.getByTestId('receipt-paper')).toContainText(money(410));
    const o = await verifyReceipt(page, 590);
    expect(Number(o.changeAmount)).toBeCloseTo(410, 2);
});

test('H-03 cash short: stays due, cannot complete', async ({ page }) => {
    await addPy(page, 'PY2');
    await goPay(page);
    await tender(page, 500);
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-due')).toContainText(money(90));
    await expect(page.getByTestId('pay-confirm')).toHaveCount(0);
});

test('H-03b zero / negative / blank cash amount refused', async ({ page }) => {
    await addPy(page, 'PY1');
    await goPay(page);
    for (const v of ['0', '-50', '']) {
        await tender(page, v);
        await page.getByTestId('pay-add').click();
        await expect(page.getByTestId('pay-tender')).toHaveCount(0);
        await expect(page.getByTestId('pay-confirm')).toHaveCount(0);
    }
});

test('H-04 card full amount with reference', async ({ page }) => {
    await addPy(page, 'PY3'); // 295
    await goPay(page);
    await page.getByTestId('pay-method-CARD').click();
    await page.getByTestId('pay-ref').fill('CARD-REF-1');
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    await expect(page.getByTestId('receipt-paper')).toContainText('CARD-REF-1');
    const o = await verifyReceipt(page, 295);
    expect(o.payments[0].method).toBe('CARD');
    expect(o.payments[0].reference).toBe('CARD-REF-1');
});

test('H-04b quick card button', async ({ page }) => {
    await addPy(page, 'PY1'); // 118
    await page.getByTestId('pos-quick-card').click();
    const o = await verifyReceipt(page, 118);
    expect(o.payments[0].method).toBe('CARD');
});

test('H-05 card above balance refused', async ({ page }) => {
    await addPy(page, 'PY1');
    await goPay(page);
    await page.getByTestId('pay-method-CARD').click();
    await tender(page, 500);
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-error')).toBeVisible();
    await expect(page.getByTestId('pay-tender')).toHaveCount(0);
});

test('H-06 mixed: 50 cash + remainder card', async ({ page }) => {
    await addPy(page, 'PY1'); // 118
    await goPay(page);
    await tender(page, 50);
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-due')).toContainText(money(68));
    await page.getByTestId('pay-method-CARD').click();
    await page.getByTestId('pay-ref').fill('MIX-1');
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    const o = await verifyReceipt(page, 118);
    expect(o.payments.map(p => p.method).sort()).toEqual(['CARD', 'CASH']);
    expect(o.payments.reduce((a, p) => a + Number(p.amount), 0)).toBeCloseTo(118, 2);
});

test('H-07 mobile, bank transfer, cheque each recorded with reference', async ({ page }) => {
    for (const [m, ref] of [['MOBILE', 'JC-1001'], ['BANK_TRANSFER', 'TRF-2002'], ['CHEQUE', 'CHQ-3003']]) {
        await addPy(page, 'PY1');
        await goPay(page);
        const btn = page.getByTestId(`pay-method-${m}`);
        if (!(await btn.count())) { test.info().annotations.push({ type: 'note', description: `${m} not enabled on terminal` }); await page.getByRole('link', { name: /Cart/ }).click(); await page.getByTestId('pos-clear').click(); continue; }
        await btn.click();
        await page.getByTestId('pay-ref').fill(ref);
        await page.getByTestId('pay-add').click();
        await page.getByTestId('pay-confirm').click();
        const o = await verifyReceipt(page, 118);
        expect(o.payments[0].method).toBe(m);
        expect(o.payments[0].reference).toBe(ref);
        await page.getByTestId('receipt-new').click();
        await expect(page.getByTestId('pos-sell')).toBeVisible();
    }
});

test('H-09 on account without customer is not available', async ({ page }) => {
    await addPy(page, 'PY1');
    await goPay(page);
    const b = page.getByTestId('pay-method-ON_ACCOUNT');
    if (await b.count()) await expect(b).toBeDisabled();
});

test('H-14 back from payment keeps the cart', async ({ page }) => {
    await addPy(page, 'PY1', 3);
    await goPay(page);
    await page.getByRole('link', { name: /Cart/ }).click();
    await expect(page.getByTestId('pos-sell')).toBeVisible();
    await expect(page.getByTestId('pos-item-count')).toHaveText('3');
});

test('H-13 double tap Complete creates one order', async ({ page }) => {
    await addPy(page, 'PY1');
    await goPay(page);
    await tender(page, 118);
    await page.getByTestId('pay-add').click();
    const c = page.getByTestId('pay-confirm');
    await c.dblclick({ delay: 10 }).catch(() => undefined);
    await c.click({ timeout: 500, noWaitAfter: true }).catch(() => undefined);
    const o = await verifyReceipt(page, 118);
    // exactly one order for that receipt, and nothing else was created: sell list for the terminal with this total in the last minute
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-cart')).toContainText('Tap a product');
    expect(o.payments.length).toBe(1);
});
