import { expect, test } from './mytill';
import { call, login, freshTill, addPy, adminToken, goPay, openCustomer, randPhone, state, typeCustomer, verifyReceipt } from './helpers';

test.describe.configure({ mode: 'serial' });
test.beforeEach(async ({ page }) => {
    await freshTill(page);
});

const st = state();
const plain = st.customers.nocredit; // 03999700002
const addBox = (p) => p.getByTestId('pos-customer-add');
const nameBox = (p) => p.getByTestId('pos-customer-new-name');
const saveBtn = (p) => p.getByTestId('pos-customer-add-save');
const customerBtn = (p) => p.getByTestId('pos-customer');

test('G-02/G-03/G-04 an existing customer is found by every phone format', async ({ page }) => {
    await openCustomer(page);
    for (const q of ['03999700002', '0399-9700002', '0399 970 0002', '+923999700002', '00923999700002', '923999700002', '+92 399 9700002']) {
        await typeCustomer(page, q);
        await expect(page.getByRole('button', { name: new RegExp(plain.name) }), q).toBeVisible();
        await expect(addBox(page), q).toHaveCount(0);
    }
});

test('G-05 find by name, code and email', async ({ page }) => {
    await openCustomer(page);
    await typeCustomer(page, 'PY Plain');
    await expect(page.getByRole('button', { name: new RegExp(plain.name) })).toBeVisible();
    await typeCustomer(page, 'py.mail@e2e');
    await expect(page.getByRole('button', { name: /E2E PY Mail Cust/ })).toBeVisible();
    await typeCustomer(page, 'PY PLAIN CUST'.toLowerCase());
    await expect(page.getByRole('button', { name: new RegExp(plain.name) })).toBeVisible();
});

test('G-14 short digits are searched as text, no add prompt', async ({ page }) => {
    await openCustomer(page);
    for (const q of ['3999', '39997', '399970']) {
        await typeCustomer(page, q);
        await expect(addBox(page), q).toHaveCount(0);
    }
    await typeCustomer(page, '39997');
    await expect(page.getByRole('button', { name: /E2E PY/ }).first()).toBeVisible();
});

test('G-15 text with no match: no add prompt', async ({ page }) => {
    await openCustomer(page);
    await typeCustomer(page, 'zzzzqq');
    await expect(page.getByText('No matching customers on this device.')).toBeVisible();
    await expect(addBox(page)).toHaveCount(0);
    await typeCustomer(page, 'Ali 03001234567'); // mixed text is a name search, not a phone
    await expect(addBox(page)).toHaveCount(0);
});

test('G-16 credit customer shows the Credit pill; G-17 change and remove', async ({ page }) => {
    await openCustomer(page);
    await typeCustomer(page, '03999700001');
    const row = page.getByRole('button', { name: /E2E PY Credit Cust/ });
    await expect(row).toBeVisible();
    await expect(row).toContainText('Credit');
    await row.click();
    await expect(customerBtn(page)).toContainText('E2E PY Credit Cust');
    await openCustomer(page);
    await page.getByRole('button', { name: /Walk-in customer/ }).last().click();
    await expect(customerBtn(page)).toContainText('Walk-in customer');
    await openCustomer(page);
    await typeCustomer(page, '03999700002');
    await page.getByRole('button', { name: new RegExp(plain.name) }).click();
    await page.getByRole('button', { name: 'Back to walk-in' }).click();
    await expect(customerBtn(page)).toContainText('Walk-in customer');
});

test('G-06/G-10/G-11/G-07/G-08/G-09 unknown phone: add prompt, blank name, long name, quick-add, found again, duplicate', async ({ page }) => {
    const phone = randPhone(); // 039997xxxxx
    await openCustomer(page);
    await typeCustomer(page, phone);
    await expect(addBox(page)).toContainText(`No customer has ${phone}`);
    await expect(saveBtn(page)).toBeDisabled();            // G-10
    await nameBox(page).fill('   ');
    await expect(saveBtn(page)).toBeDisabled();
    await nameBox(page).fill('x'.repeat(250));              // G-11
    expect((await nameBox(page).inputValue()).length).toBeLessThanOrEqual(200);
    const name = 'E2E PY Walkin ' + phone.slice(-5);
    await nameBox(page).fill(name);
    await saveBtn(page).click();                            // G-07
    await expect(customerBtn(page)).toContainText(name, { timeout: 60_000 });
    // back office has it, phone stored
    const t = await adminToken();
    const l = await call('GET', `customers?search=${encodeURIComponent(name)}&pageSize=5`, undefined, t);
    const c = l.body.result.data.find(x => x.name === name);
    expect(c, 'customer in back office').toBeTruthy();
    const d = (await call('GET', `customers/${c.uuid}`, undefined, t)).body.result;
    expect(String(d.mobile ?? d.phone)).toContain(phone.slice(-9));
    // G-08 searchable again
    await openCustomer(page);
    await typeCustomer(page, phone);
    await expect(page.locator('p-dialog .result').getByRole('button', { name: new RegExp(name) })).toBeVisible();
    await expect(addBox(page)).toHaveCount(0);
    // G-09 duplicate via the API in another format returns the same customer
    const pt = await posToken();
    const alt = '+92 ' + phone.slice(1, 4) + ' ' + phone.slice(4);
    const dup = await call('POST', 'pos/customers/quick', { name: 'Someone Else', phone: alt }, pt);
    expect(dup.status).toBe(200);
    expect(dup.body.result.created ?? dup.body.result.Created).toBe(false);
    expect(dup.body.result.customer.uuid).toBe(c.uuid);
    const l2 = await call('GET', `customers?search=${encodeURIComponent('Someone Else')}&pageSize=5`, undefined, t);
    expect(l2.body.result.data.filter(x => x.name === 'Someone Else').length).toBe(0);
    // sale with the new customer
    await page.keyboard.press('Escape');
    await freshTill(page);
});

test('G-07b quick-added customer is attached to the sale (server order carries the customer)', async ({ page }) => {
    const phone = randPhone();
    const name = 'E2E PY Sale ' + phone.slice(-5);
    await addPy(page, 'PY1');
    await openCustomer(page);
    await typeCustomer(page, phone);
    await nameBox(page).fill(name);
    await saveBtn(page).click();
    await expect(customerBtn(page)).toContainText(name, { timeout: 60_000 });
    await page.getByTestId('pos-quick-cash').click();
    await expect(page.getByTestId('receipt-paper')).toContainText(name);
    const o = await verifyReceipt(page, 118);
    expect(o.customerName).toBe(name);
    expect(o.isWalkIn).toBe(false);
});

test('G-01 walk-in sale has no customer', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.getByTestId('pos-quick-cash').click();
    const o = await verifyReceipt(page, 118);
    expect(o.isWalkIn).toBe(true);
});

test('G-13 server error on add: shown in dialog, dialog stays, sale unaffected', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.route('**/pos/customers/quick', r => r.fulfill({ status: 500, contentType: 'application/json', body: JSON.stringify({ success: false, message: 'boom' }) }));
    await openCustomer(page);
    await typeCustomer(page, randPhone());
    await nameBox(page).fill('E2E PY Fail');
    await saveBtn(page).click();
    await expect(page.getByTestId('pos-customer-error')).toBeVisible();
    await expect(addBox(page)).toBeVisible();
    await expect(saveBtn(page)).toBeEnabled();
    await page.unroute('**/pos/customers/quick');
    await page.keyboard.press('Escape');
    await expect(page.getByTestId('pos-pay')).toBeEnabled();
    await expect(customerBtn(page)).toContainText('Walk-in customer');
});

test('G-13b server lookup failure falls back to the add form', async ({ page }) => {
    await page.route('**/pos/customers/by-phone**', r => r.fulfill({ status: 500, contentType: 'application/json', body: '{}' }));
    await openCustomer(page);
    await typeCustomer(page, randPhone());
    await expect(addBox(page)).toBeVisible();
    await page.unroute('**/pos/customers/by-phone**');
});

test('G-06b customer added by another counter is found through the server lookup', async ({ page }) => {
    const t = await adminToken();
    const phone = randPhone();
    const name = 'E2E PY Remote ' + phone.slice(-5);
    const r = await call('POST', 'customers', { name, customerType: 'INDIVIDUAL', mobile: phone, phone }, t);
    expect(r.status).toBeLessThan(300);
    await openCustomer(page);
    await typeCustomer(page, phone);
    await expect(page.locator('p-dialog .result').getByRole('button', { name: new RegExp(name) })).toBeVisible({ timeout: 60_000 });
    await expect(addBox(page)).toHaveCount(0);
});

test('G-12 offline: add is disabled with a note, walk-in sale still possible', async ({ page }) => {
    await addPy(page, 'PY1');
    await page.context().setOffline(true);
    try {
        await openCustomer(page);
        await typeCustomer(page, randPhone());
        await expect(page.getByText(/Connect to the internet to add a new customer/)).toBeVisible();
        await expect(nameBox(page)).toHaveCount(0);
        await page.keyboard.press('Escape');
        await expect(page.getByTestId('pos-pay')).toBeEnabled();
    } finally {
        await page.context().setOffline(false);
    }
});

test('N-07 hostile name stored as text, no script runs', async ({ page }) => {
    const phone = randPhone();
    const name = `E2E <img src=x onerror="window.__xss=1"> ${phone.slice(-4)}`;
    await openCustomer(page);
    await typeCustomer(page, phone);
    await nameBox(page).fill(name);
    await saveBtn(page).click();
    await expect(customerBtn(page)).toContainText('<img src=x', { timeout: 60_000 });
    expect(await page.evaluate(() => (window as any).__xss)).toBeUndefined();
});

test('G-18/N-05 customer endpoints need POS permission (no-role user gets 403) and bad input is 400', async () => {
    const nr = await login('norole@e2epharmacy.test', 'E2e@Pharma2026');
    const a = await call('POST', 'pos/customers/quick', { name: 'Nope', phone: randPhone() }, nr);
    expect([401, 403]).toContain(a.status);
    const b = await call('GET', 'pos/customers/by-phone?phone=03999700002', undefined, nr);
    expect([401, 403]).toContain(b.status);
    const c = await call('POST', 'pos/customers/quick', { name: 'Nope', phone: randPhone() });
    expect(c.status).toBe(401);
    const pt = await posToken();
    expect((await call('POST', 'pos/customers/quick', { name: '', phone: randPhone() }, pt)).status).toBe(400);
    expect((await call('POST', 'pos/customers/quick', { name: 'Short', phone: '12345' }, pt)).status).toBe(400);
    expect((await call('POST', 'pos/customers/quick', { name: 'X'.repeat(300), phone: randPhone() }, pt)).status).toBeGreaterThanOrEqual(400);
});

/** Admin token is enough for pos/customers/* (avoids a PIN sign-in that could disturb the till session). */
const posToken = () => adminToken();

test('G-16b credit customer created elsewhere and found through the server lookup still shows Credit', async ({ page }) => {
    const t = await adminToken();
    const phone = randPhone();
    const name = 'E2E PY RemoteCredit ' + phone.slice(-5);
    const r = await call('POST', 'customers', { name, customerType: 'INDIVIDUAL', mobile: phone, phone, creditLimit: 5000 }, t);
    expect(r.status).toBeLessThan(300);
    const uuid = r.body.result?.uuid ?? r.body.result;
    expect((await call('PUT', `pos/customers/${uuid}/settings`, { allowPosCredit: true, requiresIdForCredit: false }, t)).status).toBeLessThan(300);
    await openCustomer(page);
    await typeCustomer(page, phone);
    const row = page.locator('p-dialog .result').getByRole('button', { name: new RegExp(name) });
    await expect(row).toBeVisible({ timeout: 60_000 });
    await expect(row, 'server lookup drops the credit setting').toContainText('Credit');
});
