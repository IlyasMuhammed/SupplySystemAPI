import { TestBed } from '@angular/core/testing';
import { PosCart } from './pos-cart.service';
import { PosDb } from './pos-db';
import { alternativesOf, expiredBlock, inStockOnly, outOfStockBlock, receiptName, saltLine, saltTerms, shelfOf } from './pos-pharmacy';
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

describe('Receipt name', () => {
    it('drops the company but keeps the pack size', () => {
        expect(receiptName("Metrogyl 400 Tabs. (UNEXOLABS (PVT) LTD.) [10x10's]")).toBe("Metrogyl 400 Tabs. [10x10's]");
        expect(receiptName('Medisol Peri-Iso Isotonic Solution (Medipak Limited) [1000ml]')).toBe('Medisol Peri-Iso Isotonic Solution [1000ml]');
    });
    it('handles a company with no pack size and leaves plain names alone', () => {
        expect(receiptName('Panadol (GSK)')).toBe('Panadol');
        expect(receiptName('Demo Paracetamol')).toBe('Demo Paracetamol');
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
        expect(outOfStockBlock(0.7, 0.8, 'Panadol', { unitsPerPack: 10, unit: 'strip' })).toBe('Panadol: only 7 strips in stock.');
        expect(outOfStockBlock(0.1, 0.2, 'Panadol', { unitsPerPack: 10, unit: 'strip' })).toBe('Panadol: only 1 strip in stock.');
        expect(outOfStockBlock(0.7, 0.7000001, 'Panadol', { unitsPerPack: 10, unit: 'strip' })).toBeNull();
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

    it('sells loose units: price per unit, stock in packs, blocked in units when the shelf runs short', async () => {
        const db = TestBed.inject(PosDb);
        const cart = TestBed.inject(PosCart);
        const shelf = TestBed.inject(PosShelf);
        const panadol = catalogItem({ variantUuid: 'v-loose', name: 'Panadol', genericName: 'Paracetamol', price: 150, looseUnitsPerPack: 10, looseUnitLabel: 'strip', loosePrice: 15 });
        await db.catalog.put(panadol);
        await db.stock.put({ variantUuid: 'v-loose', available: 0.7, batches: [{ batchNumber: 'B', expiryDate: '2099-01-01', quantity: 0.7 }] });
        await shelf.refresh();

        const line = cart.add(panadol, 5, null, true)!;
        expect(line.unitsPerPack).toBe(10);
        expect(line.unitPrice).toBe(15);
        expect(cart.quantityOf('v-loose')).toBe(0.5);
        expect(cart.add(panadol, 3, null, true)).toBeNull();
        expect(cart.refusal()).toBe('Panadol: only 7 strips in stock.');
        expect(cart.add(panadol, 2, null, true)).not.toBeNull();
        expect(cart.lines().length).toBe(1);
        expect(cart.lines()[0].quantity).toBe(7);
        expect(cart.add(panadol, 1, null, false)).toBeNull(); // 7 strips + a whole pack is more than 0.7
        expect(cart.refusal()).toBe('Panadol: only 0.7 in stock.');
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

describe('Cart survives a reload', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('is written to the tab session and removed when the cart is cleared', () => {
        const KEY = 'sms-pos.cart';
        const cart = TestBed.inject(PosCart);
        cart.lines.set([{ localLineId: 'l1', variantUuid: 'v-1', name: 'Panadol', sku: 'P', unitPrice: 50, quantity: 2, discountType: 'NONE', discountValue: 0, isWeighable: false }]);
        TestBed.flushEffects();
        expect(JSON.parse(sessionStorage.getItem(KEY)!).lines.length).toBe(1);
        cart.clear();
        TestBed.flushEffects();
        expect(sessionStorage.getItem(KEY)).toBeNull();
    });
});

describe('Pharmacy first sync', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('says stock is loading, not out of stock, until the first stock download', async () => {
        const db = TestBed.inject(PosDb);
        const cart = TestBed.inject(PosCart);
        const shelf = TestBed.inject(PosShelf);
        await db.catalog.put(catalogItem({ variantUuid: 'v-med', genericName: 'Paracetamol' }));
        await shelf.refresh();
        expect(shelf.awaitingStock()).toBe(true);
        expect(cart.add(catalogItem({ name: 'Panadol' }), 1)).toBeNull();
        expect(cart.refusal()).toContain('still loading');

        await db.setConfig('lastStockAt', '2026-12-18T00:00:00Z');
        await shelf.refresh();
        expect(shelf.awaitingStock()).toBe(false);
        expect(cart.add(catalogItem({ name: 'Panadol' }), 1)).toBeNull();
        expect(cart.refusal()).toBe('Panadol is out of stock.');
    });
});

describe('discount cap', () => {
    it('allows up to 20% of the bill and refuses more', async () => {
        const m = await import('./pos-pharmacy');
        expect(m.discountCapBlock(20, 100)).toBeNull();
        expect(m.discountCapBlock(20.01, 100)).toContain('20%');
        expect(m.discountCapBlock(0, 0)).toBeNull();
    });
});

describe('Loose units and unpriced medicines', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('sells all 24 tablets of a 24-pack one at a time, and not a 25th', () => {
        const loose = { unitsPerPack: 24, unit: 'tablet' };
        let have = 1;
        for (let n = 1; n <= 24; n++) {
            expect(outOfStockBlock(have, 0.0417, 'Panadol', loose)).withContext(`tablet ${n}`).toBeNull();
            have = Math.round((have - 0.0417) * 10000) / 10000;
        }
        expect(outOfStockBlock(have, 0.0417, 'Panadol', loose)).toBe('Panadol is out of stock.');
        expect(outOfStockBlock(0.0409, 0.0833, 'Panadol', loose)).toBe('Panadol: only 1 tablet in stock.');
    });

    it('still blocks expired stock for loose units, without losing the last good tablet', () => {
        const shelf = { sellable: 0.0409, expired: 3, nearExpiry: null };
        expect(expiredBlock(shelf, 0.0417, 'Panadol', { unitsPerPack: 24 })).toBeNull();
        expect(expiredBlock(shelf, 0.0833, 'Panadol', { unitsPerPack: 24 })).toContain('expired');
    });

    it('counts an unsynced loose sale in packs, so five tablets do not empty five packs', async () => {
        const db = TestBed.inject(PosDb);
        const shelf = TestBed.inject(PosShelf);
        await db.catalog.put(catalogItem({ variantUuid: 'v-med', genericName: 'Paracetamol' }));
        await db.stock.put({ variantUuid: 'v-med', available: 3, undated: 0, batches: [{ batchNumber: 'B1', expiryDate: '2099-01-01', quantity: 3 }] });
        await db.orders.put({ localId: 'o1', syncStatus: 'pending', createdAtLocal: '2026-12-22T00:00:00Z', payload: { lines: [{ variantUuid: 'v-med', quantity: 5, unitsPerPack: 24 }] } } as never);
        await shelf.refresh();
        expect(shelf.of('v-med')!.sellable).toBeCloseTo(3 - 5 / 24, 3);
        expect(shelf.block('v-med', 2, 'Panadol')).toBeNull();
    });

    it('refuses a medicine without a price, and still sells other free items', () => {
        const cart = TestBed.inject(PosCart);
        expect(cart.add(catalogItem({ variantUuid: 'v-1', name: 'Panadol', price: 0, genericName: 'Paracetamol' }), 1)).toBeNull();
        expect(cart.refusal()).toContain('no selling price');
        expect(cart.add(catalogItem({ variantUuid: 'v-2', name: 'Carry bag', price: 0 }), 1)).not.toBeNull();
    });
});
