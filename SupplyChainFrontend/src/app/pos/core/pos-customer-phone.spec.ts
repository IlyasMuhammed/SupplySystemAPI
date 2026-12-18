import { findByPhone, looksLikePhone, matchesCustomer, phoneKey } from './pos-customer-phone';
import { SyncCustomer } from './pos.models';

const cust = (over: Partial<SyncCustomer>): SyncCustomer => ({
    uuid: 'u', code: 'C-1', name: 'Bilal Ahmed', creditLimit: 0, balance: 0, isActive: true, isSystem: false,
    allowPosCredit: false, requiresIdForCredit: false, modifiedAt: '2026-12-17T00:00:00Z', ...over
});

describe('pos customer phone helpers', () => {
    it('gives every formatting of one number the same key', () => {
        for (const t of ['0300-5551001', '03005551001', '+92 300 5551001', '0092-300-5551001', '3005551001']) expect(phoneKey(t)).toBe('3005551001');
    });

    it('does not treat short numbers or empty text as phones', () => {
        expect(phoneKey('123456')).toBeNull();
        expect(phoneKey('')).toBeNull();
        expect(phoneKey(null)).toBeNull();
    });

    it('recognises a typed phone but not a name or a name with digits', () => {
        expect(looksLikePhone('0300 555 1001')).toBeTrue();
        expect(looksLikePhone('+92-300-5551001')).toBeTrue();
        expect(looksLikePhone('Bilal 03005551001')).toBeFalse();
        expect(looksLikePhone('0300')).toBeFalse();
    });

    it('finds a customer by mobile or phone whatever the formatting', () => {
        const a = cust({ uuid: 'a', mobile: '0300-5551001' });
        const b = cust({ uuid: 'b', mobile: null, phone: '042-3555-1002' });
        expect(findByPhone([a, b], '03005551001')?.uuid).toBe('a');
        expect(findByPhone([a, b], '+92 42 35551002')?.uuid).toBe('b');
        expect(findByPhone([a, b], '03005550000')).toBeUndefined();
    });

    it('searches by name, code, email and by digits inside a formatted phone', () => {
        const c = cust({ mobile: '0300-5551001', email: 'Bilal@Example.com' });
        expect(matchesCustomer(c, 'bilal')).toBeTrue();
        expect(matchesCustomer(c, 'c-1')).toBeTrue();
        expect(matchesCustomer(c, 'example.com')).toBeTrue();
        expect(matchesCustomer(c, '03005551001')).toBeTrue();
        expect(matchesCustomer(c, '5551')).toBeTrue();
        expect(matchesCustomer(c, '9999')).toBeFalse();
        expect(matchesCustomer(c, '')).toBeTrue();
    });
});
