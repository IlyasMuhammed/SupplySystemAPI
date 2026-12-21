import { TestBed } from '@angular/core/testing';
import { PosCart } from './pos-cart.service';
import { PosDb } from './pos-db';
import { PosState } from './pos-state.service';
import { mrpRefusal } from './pos-mrp';
import { catalogItem, clearPosStorage, dropDb, posTestProviders, syncConfig } from './pos-testing';

describe('MRP rule', () => {
    it('allows a price at or below the MRP and refuses above it, tax-inclusive store', () => {
        const item = { mrp: 52 };
        expect(mrpRefusal(item, 'Panadol', 52, null, 17, true)).toBeNull();
        expect(mrpRefusal(item, 'Panadol', 40, null, 17, true)).toBeNull();
        expect(mrpRefusal(item, 'Panadol', 60, null, 17, true)).toBe('Panadol: price 60.00 is above MRP 52.00.');
    });

    it('grosses a tax-exclusive price up before comparing (MRP includes tax)', () => {
        const item = { mrp: 52 };
        expect(mrpRefusal(item, 'Brufen', 44, null, 17, false)).toBeNull(); // 51.48
        expect(mrpRefusal(item, 'Brufen', 45, null, 17, false)).toContain('price 52.65 is above MRP 52.00');
    });

    it('compares a loose unit with its share of the pack MRP', () => {
        const item = { mrp: 52 };
        expect(mrpRefusal(item, 'Disprin', 5.2, 10, 0, true)).toBeNull();
        expect(mrpRefusal(item, 'Disprin', 5.21, 10, 0, true)).toBe('Disprin: price 5.21 is above MRP 5.20 per unit.');
    });

    it('has no limit without an MRP', () => {
        expect(mrpRefusal({ mrp: null }, 'X', 9999, null, 17, false)).toBeNull();
        expect(mrpRefusal({}, 'X', 9999, null, 17, false)).toBeNull();
    });
});

describe('MRP in the cart', () => {
    beforeEach(() => {
        clearPosStorage();
        TestBed.configureTestingModule({ providers: posTestProviders() });
        TestBed.inject(PosState).syncConfig.set(syncConfig());
    });

    afterEach(async () => {
        await dropDb(TestBed.inject(PosDb));
        clearPosStorage();
    });

    it('refuses a line priced above its MRP and sells one at or below it', () => {
        const cart = TestBed.inject(PosCart);
        expect(cart.add(catalogItem({ variantUuid: 'v-over', name: 'Panadol', price: 600, mrp: 52 }), 1)).toBeNull();
        expect(cart.refusal()).toContain('Panadol: price');
        expect(cart.refusal()).toContain('is above MRP 52.00');
        expect(cart.lines()).toEqual([]);

        expect(cart.add(catalogItem({ variantUuid: 'v-ok', name: 'Panadol', price: 40, mrp: 52 }), 1)).not.toBeNull();
        expect(cart.refusal()).toBeNull();
        expect(cart.lines().length).toBe(1);
    });

    it('does not limit an item without an MRP', () => {
        const cart = TestBed.inject(PosCart);
        expect(cart.add(catalogItem({ variantUuid: 'v-none', name: 'Plain', price: 600 }), 1)).not.toBeNull();
    });
});
