import { expect, test } from './mytill';
import { call, serverOrder, addPy, adminToken, freshTill, goPay, money, openCustomer, state, typeCustomer, verifyReceipt } from './helpers';

test.describe.configure({ mode: 'serial' });
test.beforeEach(async ({ page }) => freshTill(page));
const st = state();
const tender = (p, amt: number | string) => p.getByTestId('pay-amount').fill(String(amt));

async function pickCustomer(page, phone: string, name: RegExp) {
    await openCustomer(page);
    await typeCustomer(page, phone);
    await page.getByRole('button', { name }).click();
}
async function creditOf(uuid: string) {
    const t = await adminToken();
    return (await call('GET', `pos/customers/${uuid}/credit`, undefined, t)).body.result;
}

/** Sets the credit limit to (current balance + room) so the test does not depend on earlier runs. */
async function setRoom(room: number) {
    const t = await adminToken();
    const c = await creditOf(st.customers.credit.uuid);
    const r = await call('PUT', `customers/${st.customers.credit.uuid}`, { name: st.customers.credit.name, customerType: 'INDIVIDUAL', mobile: st.customers.credit.phone, phone: st.customers.credit.phone, creditLimit: Number(c.balance) + room }, t);
    expect(r.status, JSON.stringify(r.body).slice(0, 200)).toBeLessThan(300);
}

test('H-08 credit sale on account: CREDIT_SALE, receipt shows On account, customer balance rises', async ({ page }) => {
    await setRoom(2000);
    const before = await creditOf(st.customers.credit.uuid);
    await addPy(page, 'PY2'); // 590
    await pickCustomer(page, '03999700001', /E2E PY Credit Cust/);
    await goPay(page);
    const b = page.getByTestId('pay-method-ON_ACCOUNT');
    await expect(b).toBeEnabled();
    await b.click();
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-error')).toHaveCount(0);
    await page.getByTestId('pay-confirm').click();
    await expect(page.getByTestId('receipt-paper')).toContainText('On account');
    const o = await verifyReceipt(page, 590);
    expect(o.paymentStatus).toBe('CREDIT_SALE'); // TEST-CASES says PAID_CREDIT; the system's status code is CREDIT_SALE
    expect(o.customerName).toBe('E2E PY Credit Cust');
    const after = await creditOf(st.customers.credit.uuid);
    console.log('credit before/after', JSON.stringify(before), JSON.stringify(after));
    expect(Number(after.balance ?? after.outstanding ?? 0) - Number(before.balance ?? before.outstanding ?? 0)).toBeCloseTo(590, 2);
});

test('H-10 credit over the limit (room 600, sale 1180) is refused or flagged', async ({ page }) => {
    await setRoom(600);
    await addPy(page, 'PY4'); // 1180
    await pickCustomer(page, '03999700001', /E2E PY Credit Cust/);
    await goPay(page);
    await page.getByTestId('pay-method-ON_ACCOUNT').click();
    await page.getByTestId('pay-add').click();
    const err = page.getByTestId('pay-error');
    await expect(err.or(page.getByTestId('pay-confirm'))).toBeVisible({ timeout: 90_000 });
    if (await err.count()) {
        console.log('H-10 refused with:', await err.innerText());
        await expect(page.getByTestId('pay-tender')).toHaveCount(0);
    } else {
        await page.getByTestId('pay-confirm').click();
        const o = await verifyReceipt(page, 1180);
        expect(o.flags).toContain('CREDIT_OVER_LIMIT');
    }
});

test('H-09b on account for a customer without POS credit is refused', async ({ page }) => {
    await addPy(page, 'PY1');
    await pickCustomer(page, '03999700002', /E2E PY Plain Cust/);
    await goPay(page);
    const b = page.getByTestId('pay-method-ON_ACCOUNT');
    if (await b.count()) await expect(b).toBeDisabled();
});

test('H-12 unknown store credit note number gives a clear error', async ({ page }) => {
    await addPy(page, 'PY1');
    await goPay(page);
    const b = page.getByTestId('pay-method-STORE_CREDIT');
    if (!(await b.count())) test.skip(true, 'store credit not enabled');
    await b.click();
    await page.getByTestId('pay-sc-number').fill('CN-DOES-NOT-EXIST');
    await page.getByTestId('pay-sc-find').click();
    await expect(page.getByTestId('pay-error')).toBeVisible();
    console.log('H-12 message:', await page.getByTestId('pay-error').innerText());
});

test('H-11/H-12b refund to store credit, then pay with that credit note; a used note is refused', async ({ page }) => {
    // 1. sell PY3 (295) in cash
    await addPy(page, 'PY3');
    await page.getByTestId('pos-quick-cash').click();
    const sale = await verifyReceipt(page, 295);
    await page.getByTestId('receipt-new').click();
    // 2. return it to store credit
    await page.getByTestId('pos-return').click();
    await page.getByTestId('ret-receipt').fill(sale.orderNumber);
    await page.getByTestId('ret-find').click();
    await page.getByTestId(`ret-all-${st.products.PY3.sku}`).click();
    await page.getByTestId('ret-reason-' + (await page.locator('[data-testid^="ret-reason-"]').first().getAttribute('data-testid')).replace('ret-reason-', '')).click();
    await page.getByTestId('ret-next').click();
    await page.getByTestId('refund-method-STORE_CREDIT').click();
    await page.getByTestId('refund-confirm').click();
    await expect(page.getByTestId('ret-receipt-paper')).toBeVisible({ timeout: 90_000 });
    await expect(page.getByTestId('ret-receipt-sync')).toHaveText(/Synced/, { timeout: 150_000 });
    console.log('H-11 return receipt text after sync:', JSON.stringify((await page.getByTestId('ret-receipt-paper').innerText()).split('\n').filter(l => /CN-|No\./.test(l))));
    // the credit note number as the SERVER issued it (the receipt may still show the offline number)
    let cn: string | undefined;
    for (let i = 0; i < 12 && !cn; i++) {
        const orig = await serverOrder(sale.orderNumber);
        const ref = orig.returns?.[0];
        if (ref) {
            const t = await adminToken();
            const r = (await call('GET', `pos/orders/${ref.uuid}`, undefined, t)).body.result;
            cn = r.storeCredit?.number;
        }
        if (!cn) await new Promise(r => setTimeout(r, 5000));
    }
    expect(cn, 'credit note number on the return receipt').toBeTruthy();
    await page.getByTestId('ret-receipt-new').click();
    // 3. buy PY2 (590) with 295 of credit + rest cash
    await freshTill(page);
    await addPy(page, 'PY2');
    await goPay(page);
    await page.getByTestId('pay-method-STORE_CREDIT').click();
    await page.getByTestId('pay-sc-number').fill(cn!);
    await page.getByTestId('pay-sc-find').click();
    await expect(page.getByTestId('pay-sc-note')).toContainText('295.00');
    await page.getByTestId('pay-add').click();
    await expect(page.getByTestId('pay-due')).toContainText(money(295));
    await page.getByTestId('pay-method-CASH').click();
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    const o = await verifyReceipt(page, 590);
    expect(o.payments.map(p => p.method).sort()).toEqual(['CASH', 'STORE_CREDIT']);
    // 4. the note is now used up
    await page.getByTestId('receipt-new').click();
    await addPy(page, 'PY1');
    await goPay(page);
    await page.getByTestId('pay-method-STORE_CREDIT').click();
    await page.getByTestId('pay-sc-number').fill(cn!);
    await page.getByTestId('pay-sc-find').click();
    await expect(page.getByTestId('pay-error')).toBeVisible();
    console.log('H-12b used-note message:', await page.getByTestId('pay-error').innerText());
});

// ── receipt ────────────────────────────────────────────────────────────────
test('I-01/I-05/I-07 receipt content, time zone, New sale', async ({ page }) => {
    await addPy(page, 'PY2');
    await goPay(page);
    await tender(page, 1000);
    await page.getByTestId('pay-add').click();
    await page.getByTestId('pay-confirm').click();
    const paper = page.getByTestId('receipt-paper');
    await expect(paper).toBeVisible();
    const txt = await paper.innerText();
    expect(txt).toContain('E2E Pharmacy');
    expect(txt).toMatch(/POS-PHARM-E2E-(\d{8}-\d{4}|OFF-[A-F0-9]+)/); // offline number until the push lands
    expect(txt).toContain('PY Beta 500');
    expect(txt).toMatch(/1 × 500\.00/);
    expect(txt).toContain('Subtotal');
    expect(txt).toContain('Tax 18%');
    expect(txt).toContain('590.00');
    expect(txt).toContain('Cash');
    expect(txt).toContain('1,000.00');
    expect(txt).toContain('Change');
    expect(txt).toContain('410.00');
    expect(txt).toContain('E2E Admin');
    // I-07: the printed time is Karachi wall-clock time
    const m = txt.match(/(\d{2}) (\w{3}) (\d{4}) (\d{2}):(\d{2})/)!;
    const now = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Karachi', hour: '2-digit', minute: '2-digit', hour12: false }).format(new Date());
    const [h, mi] = now.split(':').map(Number);
    const diff = Math.abs((+m[4] * 60 + +m[5]) - (h * 60 + mi));
    expect(Math.min(diff, 1440 - diff), `receipt ${m[4]}:${m[5]} vs Karachi ${now}`).toBeLessThanOrEqual(6);
    await verifyReceipt(page, 590);
    await expect(page.getByTestId('receipt-number')).toHaveText(/^POS-PHARM-E2E-\d{8}-\d{4}$/);
    await page.getByTestId('receipt-new').click();
    await expect(page.getByTestId('pos-cart')).toContainText('Tap a product');
});

test('I-03 print: calls window.print and print view has no navigation chrome', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toBeVisible();
    await page.evaluate(() => { (window as any).__printed = 0; window.print = () => { (window as any).__printed++; }; });
    await page.getByTestId('receipt-print').click();
    expect(await page.evaluate(() => (window as any).__printed)).toBe(1);
    await page.emulateMedia({ media: 'print' });
    await expect(page.getByTestId('receipt-paper')).toBeVisible();
    const hidden = await page.locator('pos-topbar, .pos-topbar, header').first().isVisible().catch(() => false);
    console.log('I-03 topbar visible in print media:', hidden);
    expect(hidden, 'navigation bar must not print').toBe(false);
    await page.emulateMedia({ media: 'screen' });
});

test('I-04 email receipt: button is disabled ("Coming soon")', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-email')).toBeDisabled();
    test.info().annotations.push({ type: 'gap', description: 'Email receipt is not implemented (disabled button).' });
});

test('I-02 pharmacy receipt detail', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.getByTestId('pos-quick-cash').click();
    const txt = await page.getByTestId('receipt-paper').innerText();
    console.log('I-02 receipt line text:', JSON.stringify(txt.split('\n').slice(8, 12)));
    expect(txt).toContain('PY Alpha 100');
});

test('I-06 offline sale: "Waiting to sync" with offline number, then "Synced" with server number; stock and finance posted', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.context().setOffline(true);
    try {
        await page.getByTestId('pos-quick-cash').click();
        await expect(page.getByTestId('receipt-paper')).toBeVisible();
        await expect(page.getByTestId('receipt-sync')).toHaveText(/Waiting to sync/);
        await expect(page.getByTestId('receipt-paper')).toContainText('Offline receipt');
    } finally {
        await page.context().setOffline(false);
    }
    await expect(page.getByTestId('receipt-sync')).toHaveText(/Synced/, { timeout: 150_000 });
    await expect(page.getByTestId('receipt-paper')).not.toContainText('Offline receipt');
    const o = await verifyReceipt(page, 118);
    expect(o.isOffline).toBe(true);
});
