
import { enterPin, money } from '../till';
import { call, fresh, SC, adminToken, cartIsEmpty, expect, line, orderOf, qtyBtn, replayOrder, s, sellCashExact, serverOrderByLocal, setQty, syncTill, tap, tile, test, find, nameOf } from './sc';

test.beforeEach(async ({ page }) => fresh(page));

const total = (page) => page.getByTestId('pos-grand-total');
const discount = async (page, target: 'order' | string, value: number, type: '%' | 'Amount' = '%') => {
    if (target === 'order') await page.getByTestId('pos-order-discount').click();
    else await line(page, target).getByTestId('pos-line-discount').click();
    if (type === 'Amount') await page.getByRole('button', { name: 'Amount' }).click();
    await page.getByTestId('pos-discount-value').fill(String(value));
    await page.getByTestId('pos-discount-apply').click();
};

test('F-01 add, plus x2, minus x1: qty 2, line total = 2 x price', async ({ page }) => {
    await tap(page, 'D3');
    await line(page, 'D3').getByTestId('pos-plus').click();
    await line(page, 'D3').getByTestId('pos-plus').click();
    await line(page, 'D3').getByTestId('pos-minus').click();
    await expect(qtyBtn(page, 'D3')).toHaveText('2');
    await expect(line(page, 'D3')).toContainText('2 × 450.00'); // unit price x qty
    await expect(line(page, 'D3')).toContainText('1,062.00'); // line total shown tax-inclusive: 900 + 18%
});

test('F-02 minus on quantity 1 removes the line and resets the totals', async ({ page }) => {
    await tap(page, 'D3');
    await line(page, 'D3').getByTestId('pos-minus').click();
    await expect(line(page, 'D3')).toHaveCount(0);
    await cartIsEmpty(page);
    await expect(total(page)).toContainText('0.00');
    await expect(page.getByTestId('pos-pay')).toBeDisabled();
});

test('F-03 same item added twice is one line with qty 2', async ({ page }) => {
    await tap(page, 'D3');
    await tap(page, 'D3');
    await expect(page.locator('[data-testid^="pos-line-PRD-"]')).toHaveCount(1);
    await expect(qtyBtn(page, 'D3')).toHaveText('2');
});

test('F-04 line discount 10%: net, tax, total recalculated', async ({ page }) => {
    await tap(page, 'D3');
    await discount(page, 'D3', 10);
    await expect(total(page)).toContainText(money(477.9)); // 405 + 18% = 477.90
    await expect(line(page, 'D3')).toContainText('−45.00');
    await expect(page.getByTestId('pos-totals')).toContainText(money(72.9)); // tax
});

test('F-04b rounding: 3 x 33.33 with 10% line discount rounds half away from zero (till = 106.19)', async ({ page }) => {
    await tap(page, 'SCK');
    await setQty(page, 'SCK', 3);
    await discount(page, 'SCK', 10);
    // gross 99.99, discount 9.999 -> 10.00, net 89.99, tax 16.1982 -> 16.20, total 106.19
    await expect(total(page)).toContainText(money(106.19));
});

test('F-05 amount discount larger than the line is capped at the gross', async ({ page }) => {
    await tap(page, 'D3');
    await discount(page, 'D3', 1000, 'Amount');
    await expect(line(page, 'D3')).toContainText('−450.00');
    await expect(total(page)).toContainText('0.00');
    await expect(page.getByTestId('pos-grand-total')).not.toContainText('-');
});

test('F-06 order discount 5% is allocated over the lines (450 + 50 -> 475 + 18% = 560.50)', async ({ page }) => {
    await tap(page, 'D3');
    await tap(page, 'D1');
    await discount(page, 'order', 5);
    await expect(total(page)).toContainText(money(560.5));
    await expect(page.getByTestId('pos-totals')).toContainText('25.00'); // 5% of 500
});

test('F-07 discount rights of a cashier (no "above the limit -> manager PIN" flow exists)', async ({ page }) => {
    await page.getByTestId('pos-lock').click();
    await fresh(page, 'cashier');
    await expect(page.getByTestId('pos-cashier')).toContainText(/cashier/i);
    await tap(page, 'D3');
    const canDiscount = await page.getByTestId('pos-order-discount').count();
    if (!canDiscount) {
        test.info().annotations.push({ type: 'finding', description: 'POS_CASHIER has no POS_ORDER_DISCOUNT: discount buttons are hidden for the cashier; there is no manager-authorisation prompt for large discounts (A39 manager auth exists for returns only).' });
        await expect(page.getByTestId('pos-line-discount')).toHaveCount(0);
    } else {
        await discount(page, 'order', 50);
        await expect(page.getByTestId('manager-auth'), 'APP GAP: a 50% cashier discount does not ask for a manager PIN').toBeVisible({ timeout: 5000 });
    }
    // back to the supervisor for the next tests
    await page.getByTestId('pos-lock').click();
});

test('F-08 tax exclusive store: tax added on top (2 x 450 -> 162.00 tax, total 1,062.00)', async ({ page }) => {
    await tap(page, 'D3');
    await line(page, 'D3').getByTestId('pos-plus').click();
    await expect(page.getByTestId('pos-totals')).toContainText('Tax 18%');
    await expect(page.getByTestId('pos-totals')).not.toContainText('included');
    await expect(page.getByTestId('pos-totals')).toContainText(money(162));
    await expect(total(page)).toContainText(money(1062));
});

test('F-09 tax inclusive store / F-10 store without a tax code', async () => {
    test.skip(true, 'Needs a differently configured store; the E2E org has one store (18% exclusive) shared by 7 agents. Covered by pos-calculator.spec.ts (unit). The API also cannot leave a store taxless (falls back to GST18).');
});

test('F-11 clear cart: one tap for up to two lines, two taps (armed) for three or more', async ({ page }) => {
    await tap(page, 'D3');
    await page.getByTestId('pos-clear').click();
    await cartIsEmpty(page);
    for (const k of ['D3', 'D1', 'D8']) await tap(page, k);
    await page.getByTestId('pos-clear').click();
    await expect(page.getByTestId('pos-clear')).toContainText(/Tap again to clear/);
    await expect(page.locator('[data-testid^="pos-line-PRD-"]')).toHaveCount(3);
    await page.getByTestId('pos-clear').click();
    await cartIsEmpty(page);
});

test('F-12 cart survives a refresh (after the PIN)', async ({ page }) => {
    await tap(page, 'D3');
    await tap(page, 'D8');
    await page.reload();
    // not fresh(): that helper clears the cart
    await expect(page.getByTestId('pos-pin')).toBeVisible({ timeout: 200_000 });
    await enterPin(page, s.users.admin.pin);
    await expect(page.getByTestId('pos-sell')).toBeVisible({ timeout: 300_000 });
    await expect(line(page, 'D3'), 'APP BUG #2: cart lives in memory only, a reload loses it').toBeVisible({ timeout: 30_000 });
    await expect(line(page, 'D8')).toBeVisible();
});

test('F-13 totals match the server to the cent (line discount + order discount)', async ({ page }) => {
    await tap(page, 'SCK');
    await setQty(page, 'SCK', 3);
    await discount(page, 'SCK', 10);
    await discount(page, 'order', 5);
    const shown = (await total(page).innerText()).replace(/[^0-9.]/g, '');
    const localId = await sellCashExact(page);
    const { order, tok } = await serverOrderByLocal(localId);
    const full = await orderOf(tok, order.uuid);
    expect(Number(shown)).toBeCloseTo(full.grandTotal, 2);
    expect(full.grandTotal.toFixed(2)).toBe(shown.replace(/^0+(?=\d)/, ''));
    expect(full.flags).not.toContain('TOTALS_MISMATCH');
    expect(full.paidAmount).toBeCloseTo(full.grandTotal, 2);
    expect(full.balanceDue).toBe(0);
});

test('F-13b totals match the server: 7 x 33.33 with 12.5% order discount', async ({ page }) => {
    await tap(page, 'SCK');
    await setQty(page, 'SCK', 7);
    await discount(page, 'order', 12.5);
    const shown = (await total(page).innerText()).replace(/[^0-9.]/g, '');
    const localId = await sellCashExact(page);
    const { order, tok } = await serverOrderByLocal(localId);
    const full = await orderOf(tok, order.uuid);
    expect(full.grandTotal.toFixed(2)).toBe(Number(shown).toFixed(2));
    expect(full.discountAmount).toBeGreaterThan(0);
});

test('F-14 price changed in the back office: new price after sync; stale offline price is flagged PRICE_CHANGED', async ({ page }) => {
    const t = await adminToken();
    const v = SC.SCL;
    const set = (p: number) => call('PATCH', `variants/${v.variantUuid}`, { variantName: v.name, barcode: v.barcode, purchasePrice: 50, sellingPrice: p, isDefault: true, isAvailableForRetail: true, isAvailableForPos: true, isAvailableForMirMiv: true }, t);
    try {
        const r = await set(120);
        expect(r.status, JSON.stringify(r.body)).toBeLessThan(300);
        await syncTill(page);
        await find(page, 'SCL');
        await expect(tile(page, 'SCL')).toContainText('120.00', { timeout: 30_000 });
        await tile(page, 'SCL').click();
        await expect(line(page, 'SCL')).toContainText('120.00');
        await expect(total(page)).toContainText(money(141.6));
        // an offline till that still has the old price (100) pushes its sale later
        const stale = await replayOrder([{ key: 'SCL', qty: 1, price: 100 }], { offline: true });
        expect(stale.status, JSON.stringify(stale.body)).toBe(200);
        const order = await orderOf(stale.tok, stale.body.result.orderUuid);
        expect(order.flags, JSON.stringify(order.flags)).toContain('PRICE_CHANGED');
    } finally {
        await set(100);
    }
});

test('F-15 very large quantity: 999 of a service handled, 999 of a stocked item refused with the stock figure', async ({ page }) => {
    await tap(page, 'D9');
    await setQty(page, 'D9', 999);
    await expect(qtyBtn(page, 'D9')).toHaveText('999');
    await expect(total(page)).toContainText(money(500 * 999 * 1.18)); // 589,410.00
    await page.getByTestId('pos-clear').click();
    await tap(page, 'SCK');
    await setQty(page, 'SCK', 999);
    await expect(page.getByText(/only \d+ in stock/i).first()).toBeVisible();
    await expect(qtyBtn(page, 'SCK')).toHaveText('1');
});
