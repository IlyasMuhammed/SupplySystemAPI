import { test, expect, bo, pageFor, day } from './portal';
import { as, okr, approvedPo, batches, qtyOf, readyGrn } from './bo-api';
import { pickFrom } from './ui';

const d = bo();
test.describe.configure({ mode: 'serial' });
test.setTimeout(420_000);
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
const SF = __dirname + '/bo-state-m04.json';
const st: any = existsSync(SF) ? JSON.parse(readFileSync(SF, 'utf8')) : {};
const toast = (p) => p.locator('.p-toast-message');

async function fillGrnLine(page, qty: number, batch?: string, expiryText?: string) {
    const row = page.locator('.lines-table-wrap tbody tr').first();
    await row.locator('p-inputnumber input').first().fill(String(qty));
    await row.locator('p-inputnumber input').first().blur();
    if (batch !== undefined) await row.locator('input.batch-field').fill(batch);
    if (expiryText !== undefined) { const e = row.locator('.expiry-field input, p-calendar input').first(); await e.click(); await e.pressSequentially(expiryText, { delay: 40 }); await e.press('Enter'); await e.press('Tab'); }
}
async function openGrnCreate(page, poNumber: string) {
    await page.goto('/portal/pages/warehouse/grn/create');
    const ac = page.getByRole('combobox', { name: /browse receivable POs/ });
    await expect(ac).toBeVisible({ timeout: 60_000 });
    await ac.fill(poNumber);
    let hits = 0; const onResp = (r) => { if (/api\/purchase-orders\/[0-9a-f-]{36}$/.test(r.url())) hits++; };
    page.on('response', onResp);
    await page.getByRole('option').filter({ hasText: poNumber }).first().click({ timeout: 60_000 });
    await expect(page.locator('.lines-table-wrap tbody tr').first()).toBeVisible({ timeout: 60_000 });
    // APP BUG BO-1: selecting a PO loads its lines twice; the 2nd response wipes whatever the clerk typed. Let both land first.
    await expect.poll(() => hits, { timeout: 60_000 }).toBeGreaterThanOrEqual(2).catch(() => undefined);
    await page.waitForTimeout(4000);
    page.off('response', onResp);
}
const poNo = async (po: string) => okr(await as('admin', 'GET', `purchase-orders/${po}`), 'po').poNumber as string;

test('setup: approved POs for the GRN cases (API)', async () => {
    if (st.a && st.b && st.c) return;
    st.a ??= await approvedPo([{ pKey: 'P1', qty: 100, price: 60 }]);   // M-04/05
    st.b ??= await approvedPo([{ pKey: 'P2', qty: 40, price: 40 }]);    // M-06
    st.c ??= await approvedPo([{ pKey: 'P3', qty: 30, price: 45 }]);    // M-07
    st.an ??= await poNo(st.a.po); st.bn = await poNo(st.b.po); st.cn ??= await poNo(st.c.po);
    writeFileSync(SF, JSON.stringify(st));
});

test('M-07 expired date on a GRN line is refused before any stock is posted', async ({ page }) => {
    await openGrnCreate(page, st.cn);
    await fillGrnLine(page, 30, 'BO-EXP-1', '01 Jan 2026');
    await page.getByRole('button', { name: 'Create GRN' }).click();
    await page.waitForTimeout(6000);
    const created = /grn\/[0-9a-f-]{36}/.test(page.url()) || (await toast(page).allInnerTexts()).join(' ').includes('GRN Created');
    console.log('M-07 draft with past expiry accepted at create:', created);
    let stage = 'create';
    if (created) {
        const l = okr(await as('admin', 'GET', 'grns?poUuid=' + st.c.po), 'list').data ?? [];
        const g = (okr(await as('admin', 'GET', 'grns?poUuid=' + st.c.po), 'list').data ?? [])[0]?.uuid;
        const gd = okr(await as('admin', 'GET', 'grns/' + g), 'g');
        const lu = gd.lines[0].uuid;
        const patch = await as('admin', 'PATCH', 'grns/' + g + '/lines/' + lu, { variantUuid: d.products.P3.variantUuid, qtyReceived: 30, qtyAccepted: 30, qtyRejected: 0, batchNumber: 'BO-EXP-1', expiryDate: '2026-01-01', unitCost: 45, qcResult: 'PASS' });
        console.log('M-07 line patch', patch.status, JSON.stringify(patch.body).slice(0, 200));
        stage = 'line-save';
        if (patch.status < 300) {
            const sub = await as('admin', 'POST', 'grns/' + g + '/submit'); stage = 'submit'; console.log('M-07 submit', sub.status, JSON.stringify(sub.body).slice(0, 200));
            if (sub.status < 300) {
                await as('wh', 'POST', 'grns/' + g + '/lines/' + lu + '/inspect', { inspectionResult: 'Pass', qtyAccepted: 30, qtyRejected: 0 });
                const qc = await as('wh', 'POST', 'grns/' + g + '/qc-confirm', { qcNotes: 'x' }); stage = 'qc'; console.log('M-07 qc', qc.status, JSON.stringify(qc.body).slice(0, 200));
                if (qc.status < 300) { const ap = await as('inv', 'POST', 'grns/' + g + '/approve', { qcPassed: true }); stage = 'approve'; console.log('M-07 approve', ap.status, JSON.stringify(ap.body).slice(0, 300)); expect(ap.status).toBeGreaterThanOrEqual(400); }
            } else { expect(sub.status).toBeGreaterThanOrEqual(400); }
        }
    }
    console.log('M-07 refused/ended at stage:', stage);
    expect(await batches('P3')).toHaveLength(0);
});

test('M-04 GRN: batch and expiry are required for a medicine, then saved', async ({ page }) => {
    await openGrnCreate(page, st.an);
    await expect(page.locator('.lines-table-wrap tbody tr').first()).toContainText('BO Amoxil');
    await expect(page.getByTestId('grn-batch-required')).toBeVisible();   // UI flags batch as required before typing it
    await fillGrnLine(page, 100, 'BO-M4', '30 Dec 2027');
    await page.getByRole('button', { name: 'Create GRN' }).click();
    await expect(page).toHaveURL(/grn\/[0-9a-f-]{36}/, { timeout: 90_000 });
    st.grn1 = page.url().split('/').pop();
    const g = okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g');
    expect(g.status).toBe('DRAFT');
    expect(g.lines[0].batchNumber).toBe('BO-M4');
    expect(String(g.lines[0].expiryDate)).toMatch(/^2027-12-(29|30)/);
    st.line1 = g.lines[0].uuid; writeFileSync(SF, JSON.stringify(st));
});
test('M-05 GRN cannot skip QC: no stock after submit, none after QC confirm, stock only after final approval', async ({ page, browser }) => {
    const status0 = okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status;   // resumable
    if (status0 === 'DRAFT') {
        okr(await as('admin', 'PATCH', `grns/${st.grn1}/lines/${st.line1}`, { variantUuid: d.products.P1.variantUuid, qtyReceived: 100, qtyAccepted: 100, qtyRejected: 0, batchNumber: 'BO-M4', expiryDate: '2027-12-30', unitCost: 60, qcResult: 'PASS' }), 'line');
        await page.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
        await page.getByRole('button', { name: /Submit for QC/ }).click({ timeout: 90_000 });
        await expect(page.locator('body')).toContainText(/Pending QC|PENDING_QC/i, { timeout: 90_000 });
        expect(await qtyOf('P1', 'BO-M4')).toBe(0);
    }
    if (status0 === 'DRAFT' || status0 === 'PENDING_QC') {
        okr(await as('wh', 'POST', `grns/${st.grn1}/lines/${st.line1}/inspect`, { inspectionResult: 'Pass', qtyAccepted: 100, qtyRejected: 0 }), 'inspect');
        const wh = await pageFor(browser, 'bo-wh@e2epharmacy.test');
        await wh.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
        await wh.getByRole('button', { name: /QC Confirm/ }).click({ timeout: 90_000 });
        await wh.getByRole('button', { name: 'Confirm QC Pass' }).click();
        await expect.poll(async () => okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status, { timeout: 90_000 }).toBe('PENDING_APPROVAL');
        expect(await qtyOf('P1', 'BO-M4')).toBe(0);                              // QC pass alone adds no stock
        await wh.context().close();
    }
    if (status0 !== 'APPROVED') {
        const inv = await pageFor(browser, 'bo-inv@e2epharmacy.test');
        await inv.goto(`/portal/pages/warehouse/grn/${st.grn1}`);
        await inv.getByRole('button', { name: /Approve GRN/ }).click({ timeout: 90_000 });
        await inv.getByRole('button', { name: 'Approve & Post Stock' }).click();
        await expect.poll(async () => okr(await as('admin', 'GET', `grns/${st.grn1}`), 'g').status, { timeout: 90_000 }).toBe('APPROVED');
        await inv.context().close();
    }
    await expect.poll(() => qtyOf('P1', 'BO-M4'), { timeout: 60_000 }).toBeGreaterThanOrEqual(1);
    const b = (await batches('P1')).find(x => x.batchNumber === 'BO-M4')!;
    expect(String(b.expiryDate)).toMatch(/^2027-12-(29|30)/);
});

test('M-06 QC reject: nothing is stocked and the reason is kept', async ({ page, browser }) => {
    const existing = (okr(await as('admin', 'GET', 'grns?poUuid=' + st.b.po), 'list').data as any[])[0];
    let g = existing?.uuid as string;
    if (!g) {
        g = okr(await as('admin', 'POST', 'grns', { poUuid: st.b.po, warehouseUuid: d.wh1.uuid, receivedAt: new Date().toISOString(), receivedDate: new Date().toISOString(), lines: [{ poLineUuid: st.b.poLines[0].uuid, qtyReceived: 40, qtyAccepted: 40, qtyRejected: 0, batchNumber: 'BO-REJ', expiryDate: day(200) }] }), 'grn2');
        const lu = okr(await as('admin', 'GET', 'grns/' + g), 'g').lines[0].uuid;
        await readyGrn(g, 'P2', { uuid: lu, qty: 40, batch: 'BO-REJ', expiry: day(200), cost: 40 });
        okr(await as('admin', 'POST', 'grns/' + g + '/submit'), 'submit');
    }
    if (existing?.status !== 'REJECTED') {
        const wh = await pageFor(browser, 'bo-wh@e2epharmacy.test');
        await wh.goto('/portal/pages/warehouse/grn/' + g);
        await wh.getByRole('button', { name: /QC Reject/ }).click({ timeout: 90_000 });
        await wh.locator('p-dialog textarea').fill('Damaged packaging - BO reject reason');
        await wh.locator('p-dialog button:has-text("Reject")').last().click();
        await expect.poll(async () => okr(await as('admin', 'GET', 'grns/' + g), 'g').status, { timeout: 90_000 }).toBe('REJECTED');
        await wh.context().close();
    }
    const got = okr(await as('admin', 'GET', 'grns/' + g), 'g');
    expect(got.status).toBe('REJECTED');
    expect.soft(JSON.stringify(got), 'BO-2: QC reject reason is kept on the GRN').toContain('Damaged packaging - BO reject reason');
    expect(await qtyOf('P2', 'BO-REJ')).toBe(0);
});
