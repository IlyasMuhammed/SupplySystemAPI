import { test, expect, bo, day } from './portal';
import { as, okr, adjust, batches, qtyOf, tillStock, tok } from './bo-api';
import { call } from '../api';
import { pickFrom } from './ui';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';

const d = bo();

test.setTimeout(420_000);
const SF = __dirname + '/bo-state-misc.json';
const st: any = existsSync(SF) ? JSON.parse(readFileSync(SF, 'utf8')) : {};
const save = () => writeFileSync(SF, JSON.stringify(st));

test('M-02 product details: medicine fields shown on the detail page and editable', async ({ page }) => {
    const p = d.products.P1;
    await page.goto(`/portal/pages/inventory/products/${p.id}`);
    await expect(page.getByTestId('view-med-genericName')).toContainText('Amoxicillin', { timeout: 90_000 });
    await expect(page.getByTestId('view-med-strength')).toContainText('250 mg');
    await expect(page.getByTestId('view-med-dosageForm')).toContainText('Capsule');
    await page.locator('[sfCmd] button:has-text("Edit"), .sf-cmd button:has-text("Edit")').first().click();
    await page.getByTestId('med-packSize').fill("10 x 10's");
    await page.getByTestId('med-drapRegNo').fill('012345');
    await page.getByRole('button', { name: 'Save Changes' }).click();
    await expect(page.getByTestId('view-med-packSize')).toContainText("10 x 10's", { timeout: 90_000 });
    const det = okr(await as('admin', 'GET', `products/${p.id}`), 'detail');
    expect(det.medicine.packSize).toBe("10 x 10's"); expect(det.medicine.drapRegNo).toBe('012345'); expect(det.medicine.genericName).toBe('Amoxicillin');
});

test('M-13 supplier return: batch chosen on the form, stock reduced at dispatch, cannot return more than the batch holds', async ({ page }) => {
    if (!st.ret) { await adjust('P2', 'wh1', 30, 'BO-RET1', day(300)); st.ret = true; save(); }
    expect(await qtyOf('P2', 'BO-RET1')).toBe(30);
    await page.goto('/portal/pages/warehouse/sro/create');
    await expect(page.getByRole('heading').first()).toBeVisible({ timeout: 60_000 });
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=supplierId]'), 'BO Supplier');
    await pickFrom(page, page.locator('p-dropdown[formcontrolname=warehouseUuid]'), 'Main');
    await page.getByRole('button', { name: 'Add Line' }).click();
    await page.locator('.line-card').nth(0).getByRole('button').filter({ has: page.locator('.pi-times') }).click();   // drop the blank first line
    const line = page.locator('.line-card').first();
    const ac = line.getByRole('combobox', { name: /Search by name/ });
    await ac.fill('BO Zyrtec');
    await page.getByRole('option').filter({ hasText: 'BO Zyrtec' }).first().click({ timeout: 60_000 });
    await expect(line.getByTestId('sro-batch')).toBeVisible({ timeout: 60_000 });
    await pickFrom(page, line.getByTestId('sro-batch').locator('p-dropdown'), 'BO-RET1');
    const q = line.locator('p-inputnumber input').first();
    await q.fill('10'); await q.blur();
    await page.screenshot({ path: 'test-results-bo/m13-form.png', fullPage: true });
    await page.getByRole('button', { name: 'Create Return Order' }).click();
    await expect(page).toHaveURL(/sro\/[0-9a-f-]{36}/, { timeout: 90_000 });
    const sro = page.url().split('/').pop()!;
    st.sro = sro; save();
    expect(await qtyOf('P2', 'BO-RET1')).toBe(30);               // nothing leaves before dispatch
    okr(await as('admin', 'POST', `sros/${sro}/approve`, {}), 'sro approve');
    okr(await as('admin', 'POST', `sros/${sro}/dispatch`, { rmaNumber: 'RMA-BO-1', dispatchDate: new Date().toISOString() }), 'sro dispatch');
    await expect.poll(() => qtyOf('P2', 'BO-RET1'), { timeout: 60_000 }).toBe(20);
    // over-return: more than the batch holds is refused (at create or at dispatch) and stock is untouched
    const over = await as('admin', 'POST', 'sros', { supplierId: d.supplier.uuid, supplierName: d.supplier.name, sroType: 'POST_RECEIPT_DEFECT', warehouseUuid: d.wh1.uuid, returnReason: 'DAMAGED',
        lines: [{ variantUuid: d.products.P2.variantUuid, productUuid: d.products.P2.productUuid, batchNumber: 'BO-RET1', itemDescription: d.products.P2.name, qtyToReturn: 500, returnReason: 'DAMAGED' }] });
    console.log('M-13 over-return create:', over.status, JSON.stringify(over.body).slice(0, 200));
    let refused = over.status >= 400;
    if (!refused) {
        okr(await as('admin', 'POST', `sros/${over.body.result}/approve`, {}), 'approve2');
        const dp = await as('admin', 'POST', `sros/${over.body.result}/dispatch`, { rmaNumber: 'RMA-BO-2', dispatchDate: new Date().toISOString() });
        console.log('M-13 over-return dispatch:', dp.status, JSON.stringify(dp.body).slice(0, 200));
        refused = dp.status >= 400;
    }
    expect(refused).toBe(true);
    expect(await qtyOf('P2', 'BO-RET1')).toBe(20);
});

test('M-15 shelf-batches lookup: user without inventory view gets 403; anonymous 401; admin 200', async () => {
    const q = `pharmacy/batches?productUuid=${d.products.P1.productUuid}&warehouseUuid=${d.wh1.uuid}`;
    const n = await as('norole', 'GET', q);
    const anon = await call('GET', q);
    const a = await as('admin', 'GET', q);
    console.log('M-15', n.status, anon.status, a.status);
    expect(n.status).toBe(403);
    expect(anon.status).toBe(401);
    expect(a.status).toBe(200);
    const e = await as('norole', 'GET', 'pharmacy/expiry-stock?days=30');
    expect(e.status).toBe(403);
});

test('M-16 stock report equals till availability for BO products', async () => {
    const levels = okr(await as('admin', 'GET', 'reports/stock-levels'), 'stock-levels') as any[];
    const till = await tillStock();
    const rows: string[] = [];
    for (const k of ['P1', 'P2', 'P4', 'P5', 'P6']) {
        const p = d.products[k];
        const rep = levels.filter(l => (l.sku ?? l.variantSku) === p.sku || l.variantName === p.name || l.productName === p.name);
        const repQty = rep.reduce((s, l) => s + (l.qtyOnHand ?? l.quantity ?? l.onHand ?? 0), 0);
        const apiQty = (await batches(k)).reduce((s, b) => s + b.quantity, 0);
        const t = till.find(x => x.variantUuid === p.variantUuid);
        // till availability excludes expired batches; BO products hold no expired stock except P6 BO-OLD
        const sellable = (t?.available ?? 0);
        rows.push(`${k} report=${repQty} batches=${apiQty} till=${sellable} repRow=${JSON.stringify(rep[0] ?? null).slice(0, 160)}`);
        if (k !== 'P6') { expect(repQty).toBe(apiQty); expect(sellable).toBe(apiQty); }
        else { expect(repQty).toBe(apiQty); expect(sellable).toBe(apiQty - 5); }   // 5 expired are not sellable
    }
    console.log('M-16\n' + rows.join('\n'));
});

test('M-17 customer created for the till appears in the back-office customer list with phone', async ({ page }) => {
    const phone = '039997001';
    const name = 'E2E BO Customer';
    const ex = okr(await as('admin', 'GET', `customers?search=${encodeURIComponent(name)}&pageSize=10`), 'cl').data.find(c => c.name === name);
    if (!ex) okr(await as('admin', 'POST', 'customers', { name, customerType: 'INDIVIDUAL', mobile: phone, phone }), 'cust');
    await page.goto('/portal/pages/customers');
    const box = page.getByPlaceholder(/search/i).first();
    await box.fill(name);
    const row = page.locator('tbody tr').filter({ hasText: name });
    await expect(row.first()).toBeVisible({ timeout: 90_000 });
    await expect(row.first()).toContainText(phone);
});

test('M-01 platform medicine catalogue is available to the pharmacy: salt/strength/form present, one import lands in inventory with medicine details', async ({ page }) => {
    const cats = okr(await as('admin', 'GET', 'product-catalog/categories'), 'cats') as any[];
    const med = cats.find(c => c.industryCode === 'PHARMACY');
    console.log('M-01 catalogue category', JSON.stringify(med));
    expect(med.productCount).toBeGreaterThan(1000);
    const list = okr(await as('admin', 'GET', `product-catalog/categories/${med.id}/products?pageSize=25`), 'items').items as any[];
    expect(list.length).toBeGreaterThan(0);
    for (const i of list) expect(i.medicine?.genericName, i.name).toBeTruthy();
    const complete = list.filter(i => i.medicine?.strength && i.medicine?.dosageForm);
    console.log('M-01 catalogue rows with salt+strength+form:', complete.length, 'of', list.length, '; without:', list.filter(i => !(i.medicine?.strength && i.medicine?.dosageForm)).map(i => i.name).join(' | '));
    expect(complete.length / list.length).toBeGreaterThan(0.8);
    // UI: the catalogue browser page opens for the org admin
    await page.goto('/portal/pages/inventory/catalog');
    await expect(page.locator('body')).toContainText(/Medicine/, { timeout: 90_000 });
    // import one that is not imported yet (own org only)
    if (!st.imported) {
        const pick = complete.find(i => !i.alreadyImported && !i.nameInUse);
        const r = await as('admin', 'POST', 'product-catalog/import', { catalogCategoryId: med.id, catalogProductIds: [pick.catalogProductId] });
        console.log('M-01 import', r.status, JSON.stringify(r.body).slice(0, 300));
        expect(r.status).toBeLessThan(300);
        st.imported = pick; save();
    }
    const nm = st.imported.name;
    const found = okr(await as('admin', 'GET', `products?search=${encodeURIComponent(nm.slice(0, 18))}&activeOnly=false&pageSize=20`), 'find').data.find((x: any) => x.name === nm);
    expect(found, 'imported product listed in inventory').toBeTruthy();
    const det = okr(await as('admin', 'GET', `products/${found.id}`), 'det');
    expect(det.medicine?.genericName?.toLowerCase()).toBe(st.imported.medicine.genericName.toLowerCase());
    expect(det.medicine?.strength).toBe(st.imported.medicine.strength);
    expect(det.medicine?.dosageForm).toBe(st.imported.medicine.dosageForm);
});
