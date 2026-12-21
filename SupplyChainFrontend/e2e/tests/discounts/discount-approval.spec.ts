import { call, fresh, expect, currentShift, s, sellCashExact, serverOrderByLocal, syncTill, tap, test, tillToken, terminalUuid } from '../shelf-cart/sc';

test.beforeEach(async ({ page }) => fresh(page, 'cashier'));

const open = async (page, value: number, pin?: string) => {
    if (!(await page.getByTestId('pos-discount-value').isVisible())) await page.getByTestId('pos-order-discount').click();
    await page.getByTestId('pos-discount-value').fill(String(value));
    if (pin) await page.getByTestId('pos-discount-pin').fill(pin);
    await page.getByTestId('pos-discount-apply').click();
};

test('DX-01 cashier discount needs a supervisor PIN: no PIN is refused', async ({ page }) => {
    await tap(page, 'D3');
    await open(page, 10);
    await expect(page.getByTestId('pos-discount-error')).toBeVisible();
    await expect(page.getByTestId('pos-discount-error')).toContainText(/PIN/i);
});

test('DX-02 a wrong PIN and a cashier PIN are refused; the supervisor PIN approves', async ({ page }) => {
    await tap(page, 'D3');
    await open(page, 10, '9999');
    await expect(page.getByTestId('pos-discount-error')).toBeVisible();
    await open(page, 10, s.users.cashier.pin);
    await expect(page.getByTestId('pos-discount-error')).toContainText(/cannot approve/i);
    await open(page, 10, s.users.admin.pin);
    await expect(page.getByTestId('pos-discount-value')).toHaveCount(0);
    await expect(page.getByTestId('pos-grand-total')).not.toContainText('531.00');
});

test('DX-03 more than 20% of the bill is refused even with approval', async ({ page }) => {
    await tap(page, 'D3');
    await open(page, 25, s.users.admin.pin);
    await expect(page.getByTestId('pos-discount-error')).toContainText(/20%/);
});

test('DX-04 approved discounted sale completes and the server records the approval', async ({ page }) => {
    await tap(page, 'D3');
    await open(page, 10, s.users.admin.pin);
    const localId = await sellCashExact(page);
    await syncTill(page);
    const { order: o } = await serverOrderByLocal(localId);
    expect(o.discountAmount).toBeGreaterThan(0);
    expect(o.note ?? '').toMatch(/Discount approved by user #\d+/);
});

test('DX-05 server: cashier discount needs an approver with the right, and never above 20%', async () => {
    const tok = await tillToken('1234');
    const shift = await currentShift(tok);
    const d3 = s.products.D3;
    const sale = (pct: number, approver?: number) => {
        const localId = `DX-${Date.now()}-${Math.random().toString(16).slice(2, 6)}`;
        const net = 450 * (1 - pct / 100), total = Math.round(net * 1.18 * 100) / 100;
        return call('POST', 'pos/orders/sync', {
            localId, terminalUuid, shiftUuid: shift.uuid, isOffline: false, createdAtLocal: new Date().toISOString(),
            lines: [{ localLineId: localId + '-1', variantUuid: d3.variantUuid, quantity: 1, unitPrice: 450, discountType: 'NONE', discountValue: 0 }],
            orderDiscountType: 'PERCENT', orderDiscountValue: pct, discountApproverUserId: approver,
            payments: [{ localId: localId + '-p', method: 'CASH', amount: total, changeGiven: 0 }], offlineCredit: false
        }, tok);
    };
    const none = await sale(10);
    expect(none.status).toBe(400);
    const self = await sale(10, s.users.cashier.userId);
    expect(self.status).toBe(400);
    const tooMuch = await sale(25, s.users.admin.userId);
    expect(tooMuch.status).toBe(400);
    const ok = await sale(10, s.users.admin.userId);
    expect(ok.status).toBe(200);
    expect(ok.body.result.success).toBeTruthy();
});
