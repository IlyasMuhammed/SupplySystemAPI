import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideNoopAnimations } from '@angular/platform-browser/animations';
import { PosAuth } from '../core/pos-auth.service';
import { PosCart } from '../core/pos-cart.service';
import { PosDb } from '../core/pos-db';
import { PosShelf } from '../core/pos-shelf.service';
import { PosState } from '../core/pos-state.service';
import { catalogItem, clearPosStorage, customer, dropDb, posTestProviders, syncConfig } from '../core/pos-testing';
import { PosCounterComponent, parseDiscount } from './pos-counter.component';
import { stockText } from './pos-medicine-list.component';

const medicine = (id: string, name: string, over = {}) =>
    catalogItem({ variantUuid: id, sku: id, name, price: 100, genericName: 'Paracetamol', strength: '120 mg/5 ml', dosageForm: 'Syrup', matchKey: 'para|120|syrup', barcode: null, ...over });

describe('Counter: what is typed', () => {
    it('reads 5% as a percentage and 100 as money', () => {
        expect(parseDiscount('5%')).toEqual({ type: 'PERCENT', value: 5 });
        expect(parseDiscount(' 100 ')).toEqual({ type: 'AMOUNT', value: 100 });
        expect(parseDiscount('')).toEqual({ type: 'NONE', value: 0 });
        for (const bad of ['abc', '5%%', '-5', '%']) expect(parseDiscount(bad)).withContext(bad).toBeNull();
    });
    it('shows opened packs as packs and singles', () => {
        expect(stockText(42, 200)).toBe('42 packs');
        expect(stockText(15.7857, 14)).toBe('15 packs +11');
        expect(stockText(1)).toBe('1 pack');
    });
});

describe('Counter screen', () => {
    let fixture: ComponentFixture<PosCounterComponent>;
    let c: PosCounterComponent;
    let cart: PosCart;
    let db: PosDb;

    beforeEach(async () => {
        clearPosStorage();
        TestBed.configureTestingModule({ imports: [PosCounterComponent], providers: [...posTestProviders(), provideNoopAnimations()] });
        db = TestBed.inject(PosDb);
        const row = (variantUuid: string, n: number) => ({ variantUuid, available: n, undated: n, batches: [] });
        await db.catalog.bulkPut([medicine('a', 'Panadol Syrup'), medicine('b', 'Calpol Syrup', { price: 110 }), medicine('x', 'Gone Syrup')]);
        await db.stock.bulkPut([row('a', 3), row('b', 12), row('x', 0)]);
        await TestBed.inject(PosState).setSyncConfig(syncConfig({ cashierDiscountLimitPct: 10, defaultTaxPercent: 0 }));
        TestBed.inject(PosAuth).cashier.set({ userId: 7, name: 'Bilal', posRole: 'CASHIER', permissions: ['POS_ORDER_CREATE'], signedInAt: '', mode: 'offline' });
        await TestBed.inject(PosShelf).refresh();
        cart = TestBed.inject(PosCart);
        fixture = TestBed.createComponent(PosCounterComponent);
        c = fixture.componentInstance;
        fixture.detectChanges();
        await settle();
    });
    afterEach(async () => {
        fixture.destroy();
        clearPosStorage();
        await dropDb(db);
    });
    const settle = async () => { await new Promise(r => setTimeout(r, 60)); fixture.detectChanges(); };
    const qty = (n: string) => { const box = document.createElement('input'); box.value = n; return box; };
    const items = async (id: string) => (await db.catalog.get(id))!;
    const bill = () => cart.lines().map(l => [l.variantUuid, l.quantity]);

    it('wanting 5 of 3 keeps the 3 and makes up the rest from another brand', async () => {
        c.tap(await items('a'));
        expect(c.commit(cart.lines()[0].localLineId, qty('5'), true)).toBeTrue();
        await settle();
        expect(bill()).toEqual([['a', 3]]);
        expect(c.short()).toEqual(jasmine.objectContaining({ have: 3, missing: 2 }));
        expect(c.brands().map(b => [b.item.variantUuid, b.take])).toEqual([['b', 2]]);
        c.takeBrand(c.brands()[0]);
        expect(bill()).toEqual([['a', 3], ['b', 2]]);
        expect(c.short()).toBeNull();
        expect(await db.shortages.count()).toBe(0);
    });

    it('skipping notes the missing ones for the next order', async () => {
        c.tap(await items('x'));
        await settle();
        expect(cart.isEmpty()).toBeTrue();
        await c.skipShort();
        expect(c.toOrder().map(r => [r.sku, r.quantity])).toEqual([['x', 1]]);
    });

    it('a bill on hold comes back whole, and the one in hand takes its place', async () => {
        c.tap(await items('a'));
        c.pickCustomer(customer({ name: 'Ahmed', defaultDiscountPct: 5 }));
        await c.hold();
        expect(cart.isEmpty()).toBeTrue();
        c.tap(await items('b'));
        await c.bringBack(c.held()[0]);
        expect(bill()).toEqual([['a', 1]]);
        expect([cart.customer()?.name, cart.orderDiscountValue()]).toEqual(['Ahmed', 5]);
        expect(c.held().map(h => h.lineCount)).toEqual([1]);
    });

    it('fills in the customer’s own discount and takes it away with them, but leaves one the cashier typed', async () => {
        c.tap(await items('a'));
        const regular = customer({ defaultDiscountPct: 5 });
        c.pickCustomer(regular);
        expect(cart.totals().grandTotal).toBe(95);
        c.pickCustomer(null);
        expect(cart.totals().grandTotal).toBe(100);
        c.typeDiscount('10');
        c.pickCustomer(regular);
        expect(cart.totals().grandTotal).toBe(90);
    });

    it('asks for a PIN only above the cashier’s limit, and does not sell without it', async () => {
        c.tap(await items('a'));
        c.typeDiscount('10%');
        expect(cart.needsDiscountApproval()).toBeFalse();
        c.typeDiscount('11%');
        expect(cart.needsDiscountApproval()).toBeTrue();
        await c.finish();
        expect(c.pinOpen()).toBeTrue();
        expect(await db.orders.count()).toBe(0);
        cart.discountApprover.set({ userId: 1, name: 'Owner', pct: 11 });
        expect(cart.needsDiscountApproval()).toBeFalse();
        c.typeDiscount('15%');
        expect(cart.needsDiscountApproval()).withContext('okayed 11%, not 15%').toBeTrue();
        c.refusePin();
        expect(cart.orderDiscountValue()).toBe(10);
        c.typeDiscount('25%');
        expect(c.discountError()).toContain('20%');
    });

    it('needs the approval code for a card and a customer for credit', async () => {
        c.tap(await items('a'));
        c.setMethod('CARD');
        await c.finish();
        expect(c.payError()).toContain('approval code');
        c.setMethod('ON_ACCOUNT');
        await c.finish();
        expect(c.payError()).toContain('customer');
        expect(await db.orders.count()).toBe(0);
    });
});
