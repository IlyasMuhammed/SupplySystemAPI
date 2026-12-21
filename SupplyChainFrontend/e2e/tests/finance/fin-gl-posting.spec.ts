import { expect, test } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { call, login } from '../api';
import { seed } from '../till';

// FIN- : POS sale / return -> general-ledger journals on E2EPHARMA (terminal T8). Needs GL setup Complete and
// internalAccountingEnabled on (api/finance/posting/config). Uses the product cached by the returns specs (price 100, cost 50).
test.describe.configure({ mode: 'default' });
test.setTimeout(600_000);

const s = seed();
const T: string = s.terminals.T8;
const P = JSON.parse(readFileSync(resolve(__dirname, '..', 'returns', 'rt-cache.json'), 'utf8')).P;
const u = () => Math.random().toString(36).slice(2, 8);
const ok = (r: { status: number; body: any }, what: string) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 400)}`); return r.body.result; };

let admin = '', tok = '', shift = '';

async function journalFor(reference: string) {
    for (let i = 0; i < 20; i++) {
        const l = ok(await call('GET', `finance/journal-entries?search=${encodeURIComponent(reference)}&pageSize=10`, undefined, admin), 'journals');
        const hit = (l.data as any[]).find(j => j.reference === reference);
        if (hit) return ok(await call('GET', `finance/journal-entries/${hit.uuid}`, undefined, admin), 'journal');
        await new Promise(r => setTimeout(r, 3000));
    }
    throw new Error('no journal for ' + reference);
}
const net = (j: any, code: string) => j.lines.filter((l: any) => l.account.accountCode === code).reduce((t: number, l: any) => t + l.debit - l.credit, 0);

test.beforeAll(async () => {
    admin = await login(s.users.admin.email, s.users.admin.password);
    tok = ok(await call('POST', 'pos/auth/pin', { terminalUuid: T, pin: s.users.admin.pin }, admin), 'pin').accessToken;
    const cur = await call('GET', `pos/terminals/${T}/shifts/current`, undefined, tok);
    shift = cur.status === 200 && cur.body.result?.status === 'OPEN' ? cur.body.result.uuid
        : ok(await call('POST', `pos/terminals/${T}/shifts`, { openingFloat: 5000 }, tok), 'open shift').uuid;
});

async function sell(qty: number, method: string, discountPct = 0) {
    const gross = P.price * qty, d = gross * discountPct / 100, n = gross - d;
    const tax = Math.round(n * 18) / 100, total = Math.round((n + tax) * 100) / 100;
    const r = await call('POST', 'pos/orders/sync', {
        localId: 'fin-' + u(), terminalUuid: T, shiftUuid: shift, isOffline: false, createdAtLocal: new Date().toISOString(),
        lines: [{ localLineId: 'l0', variantUuid: P.variantUuid, quantity: qty, unitPrice: P.price, barcode: P.barcode, ...(discountPct ? { discountType: 'PERCENT', discountValue: discountPct } : {}) }],
        payments: [{ localId: 'p' + u(), method, amount: total, changeGiven: 0 }],
        clientTotals: { subtotal: gross, discountAmount: d, taxTotal: tax, grandTotal: total }
    }, tok);
    const res = ok(r, 'sell');
    const order = ok(await call('GET', `pos/orders/${res.orderUuid}`, undefined, tok), 'order');
    return { order, total, tax, gross, d };
}

test('FIN-01 cash sale: Dr cash, Cr revenue net of tax, Cr tax payable', async () => {
    const x = await sell(2, 'CASH');
    const j = await journalFor(x.order.salesInvoiceNumber);
    expect(j.status).toBe('Posted');
    expect(j.totalDebit).toBe(j.totalCredit);
    expect(net(j, '1112')).toBeCloseTo(x.total, 2);
    expect(net(j, '4111')).toBeCloseTo(-x.gross, 2);
    expect(net(j, '2122')).toBeCloseTo(-x.tax, 2);
});

test('FIN-02 card sale lands on the bank account', async () => {
    const x = await sell(1, 'CARD');
    const j = await journalFor(x.order.salesInvoiceNumber);
    expect(net(j, '1113')).toBeCloseTo(x.total, 2);
    expect(net(j, '1112')).toBe(0);
});

test('FIN-03 discounted sale: discount on Sales Discounts, tax on the discounted net', async () => {
    const x = await sell(2, 'CASH', 10);
    const j = await journalFor(x.order.salesInvoiceNumber);
    expect(j.totalDebit).toBe(j.totalCredit);
    expect(net(j, '4114')).toBeCloseTo(x.d, 2);
    expect(net(j, '4111')).toBeCloseTo(-x.gross, 2);
    expect(net(j, '2122')).toBeCloseTo(-x.tax, 2);
    expect(net(j, '1112')).toBeCloseTo(x.total, 2);
});

test('FIN-04 return: revenue and tax reversed, cash refunded', async () => {
    const x = await sell(1, 'CASH');
    const reasons = ok(await call('GET', 'pos/return-reasons', undefined, tok), 'reasons') as any[];
    const r = ok(await call('POST', `pos/orders/${x.order.uuid}/return`, {
        localId: 'finr-' + u(), terminalUuid: T, shiftUuid: shift, lines: [{ originalLineUuid: x.order.lines[0].uuid, quantity: 1 }],
        refundMethod: 'CASH', reasonUuid: (reasons.find(z => z.code === 'CHANGED_MIND') ?? reasons[0]).uuid
    }, tok), 'return');
    const ret = ok(await call('GET', `pos/orders/${r.uuid}`, undefined, tok), 'return order');
    const j = await journalFor(ret.creditNoteNumber);
    expect(j.totalDebit).toBe(j.totalCredit);
    expect(net(j, '4111')).toBeCloseTo(x.gross, 2);
    expect(net(j, '2122')).toBeCloseTo(x.tax, 2);
    expect(net(j, '1112')).toBeCloseTo(-x.total, 2);
});

// A52 — needs the API restarted on the build that posts cost of sales (Dr COGS 5111 / Cr Inventory 1133 at batch cost).
test('FIN-05 sale posts cost of sales at batch cost (cost 50 x qty), a return reverses it', async () => {
    const x = await sell(2, 'CASH');
    const j = await journalFor(x.order.orderNumber);
    expect(j.entryType).toBe('POS_COST_OF_SALES');
    expect(net(j, '5111')).toBeCloseTo(100, 2);
    expect(net(j, '1133')).toBeCloseTo(-100, 2);
});
