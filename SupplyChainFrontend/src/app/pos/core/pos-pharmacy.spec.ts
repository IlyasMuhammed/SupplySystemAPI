import { TestBed } from '@angular/core/testing';
import { PosCart } from './pos-cart.service';
import { PosDb } from './pos-db';
import { alternativesOf, expiredBlock, inStockOnly, outOfStockBlock, saltLine, saltTerms, shelfOf } from './pos-pharmacy';
import { PosShelf } from './pos-shelf.service';
import { catalogItem, clearPosStorage, dropDb, posTestProviders, syncConfig } from './pos-testing';
import { PosState } from './pos-state.service';
import { StockRow } from './pos.models';

const TODAY = '2026-12-13';
const row = (batches: [string, number][], undated = 0): StockRow => ({
    variantUuid: 'v-1', available: 0, undated, batches: batches.map(([expiryDate, quantity], i) => ({ batchNumber: `B${i}`, expiryDate, quantity }))
});

describe('Pharmacy till rules', () => {
    it('does nothing without batches (any business that is not a pharmacy)', () => {
        expect(shelfOf({ variantUuid: 'v-1', available: 3 }, 0, TODAY)).toBeNull();
        expect(expiredBlock(null, 100, 'Tea')).toBeNull();
    });

    it('sells through the expiry date and not after', () => {
        expect(shelfOf(row([[TODAY, 2]]), 0, TODAY)!.sellable).toBe(2);
        const gone = shelfOf(row([['2026-12-12', 2]]), 0, TODAY)!;
        expect([gone.sellable, gone.expired]).toEqual([0, 2]);
        expect(expiredBlock(gone, 1, 'Panadol')).toContain('cannot be sold');
    });

    it('allows only the unexpired quantity while expired stock is on the shelf', () => {
        const shelf = shelfOf(row([['2020-01-01', 5], ['2027-06-01', 2]], 1), 0, TODAY);
        expect(expiredBlock(shelf, 3, 'Panadol')).toBeNull();
        expect(expiredBlock(shelf, 4, 'Panadol')).toContain('only 3 can be sold');
    });

    it('does not block an item that was simply never received', () => {
        expect(expiredBlock(shelfOf(row([]), 0, TODAY), 5, 'Panadol')).toBeNull();
    });

    it('takes unsynced sales off the earliest batch and points out one expiring within 90 days', () => {
        const stock = row([['2027-01-15', 2], ['2028-01-01', 5]]);
        expect(shelfOf(stock, 0, TODAY)!.nearExpiry).toBe('2027-01-15');
        const after = shelfOf(stock, 2, TODAY)!;
        expect([after.sellable, after.nearExpiry]).toEqual([5, null]);
    });

    it('finds a salt by either of its names', () => {
        expect(saltTerms('Paracet')).toContain('acetaminophen');
        expect(saltTerms('albuterol')).toContain('salbutamol');
        expect(saltTerms('pa')).toEqual(['pa']);
        expect(saltTerms('cefixime')).toEqual(['cefixime']);
        expect(saltTerms('aciclovir')).toContain('acyclovir');
        expect(saltTerms('chlorphenamine')).toContain('chlorpheniramine');
    });

    it('offers the same salt, strength and form, in stock first then cheapest', () => {
        const item = (sku: string, price: number, matchKey = 'k1') => catalogItem({ variantUuid: `v-${sku}`, sku, price, matchKey });
        const chosen = item('A', 50);
        const out = item('OUT', 10);
        const found = alternativesOf(chosen, [chosen, out, item('DEAR', 90), item('CHEAP', 30), item('OTHER', 1, 'k2')], v => (v === out.variantUuid ? 0 : 4));
        expect(found.map(i => i.sku)).toEqual(['CHEAP', 'DEAR', 'OUT']);
        expect(inStockOnly(found, v => (v === out.variantUuid ? 0 : 4)).map(i => i.sku)).toEqual(['CHEAP', 'DEAR']);
        expect(alternativesOf(catalogItem({ matchKey: null }), [chosen], () => 1)).toEqual([]);
        expect(saltLine({ genericName: 'Paracetamol', strength: '500 mg', dosageForm: 'Tablet' })).toBe('Paracetamol 500 mg · Tablet');
    });
});

describe('Pharmacy cart', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('refuses to add or raise past the unexpired stock, and counts what is not synced yet', async () => {
        const db = TestBed.inject(PosDb);
        const cart = TestBed.inject(PosCart);
        const shelf = TestBed.inject(PosShelf);
        await db.stock.put(row([['2020-01-01', 5], ['2099-01-01', 3]]));
        await db.orders.put({ localId: 'o1', syncStatus: 'pending', createdAtLocal: 'x', shiftUuid: 's', payload: { lines: [{ variantUuid: 'v-1', quantity: 1 }] } } as never);
        await shelf.refresh();
        const panadol = catalogItem({ name: 'Panadol' });

        expect(cart.add(panadol, 3)).toBeNull();
        expect(cart.refusal()).toContain('only 2 can be sold');
        const line = cart.add(panadol, 2)!;
        cart.increment(line.localLineId, 1);
        expect(cart.lines()[0].quantity).toBe(2);
        cart.increment(line.localLineId, -1);
        expect(cart.lines()[0].quantity).toBe(1);
    });
});

describe('Pharmacy out of stock', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('words the refusal', () => {
        expect(outOfStockBlock(0, 1, 'Panadol')).toBe('Panadol is out of stock.');
        expect(outOfStockBlock(2, 3, 'Panadol')).toBe('Panadol: only 2 in stock.');
        expect(outOfStockBlock(2, 2, 'Panadol')).toBeNull();
    });

    it('refuses an item with no stock row, zero stock, or more than is left; sells what is there', async () => {
        const db = TestBed.inject(PosDb);
        const cart = TestBed.inject(PosCart);
        const shelf = TestBed.inject(PosShelf);
        await db.catalog.put(catalogItem({ variantUuid: 'v-med', genericName: 'Paracetamol' }));
        await db.stock.put({ variantUuid: 'v-1', available: 3, batches: [{ batchNumber: 'B', expiryDate: '2099-01-01', quantity: 3 }] });
        await db.stock.put({ variantUuid: 'v-plain', available: 2 });
        await shelf.refresh();

        expect(cart.add(catalogItem({ variantUuid: 'v-never', name: 'Calpol' }), 1)).toBeNull();
        expect(cart.refusal()).toBe('Calpol is out of stock.');
        expect(cart.add(catalogItem({ variantUuid: 'v-plain', name: 'Plain' }), 3)).toBeNull();
        expect(cart.refusal()).toBe('Plain: only 2 in stock.');
        expect(cart.add(catalogItem({ variantUuid: 'v-plain', name: 'Plain' }), 2)).not.toBeNull();
        expect(cart.add(catalogItem({ name: 'Panadol' }), 3)).not.toBeNull();
    });

    it('lets an item that holds no stock through, and any business that is not a pharmacy', async () => {
        const db = TestBed.inject(PosDb);
        const cart = TestBed.inject(PosCart);
        const shelf = TestBed.inject(PosShelf);
        await db.catalog.put(catalogItem({ variantUuid: 'v-med', genericName: 'Paracetamol' }));
        await db.catalog.put(catalogItem({ variantUuid: 'v-svc', isStockable: false }));
        await db.stock.put({ variantUuid: 'v-1', available: 1, batches: [] });
        await shelf.refresh();
        expect(cart.add(catalogItem({ variantUuid: 'v-svc', name: 'Consultation', isStockable: false }), 1)).not.toBeNull();

        await db.catalog.clear();
        await db.stock.clear();
        await db.stock.put({ variantUuid: 'v-1', available: 0 });
        await shelf.refresh();
        expect(cart.add(catalogItem({ variantUuid: 'v-tea', name: 'Tea' }), 5)).not.toBeNull();
    });
});
