import { SyncCustomer } from './pos.models';

/** Fewest digits that identify a person; shorter text is searched as plain text, never treated as a phone number. */
export const MIN_PHONE_DIGITS = 7;
const COMPARE_DIGITS = 10;

export function digitsOf(text: string | null | undefined): string {
    return (text ?? '').replace(/\D/g, '');
}

/** The last 10 digits of a phone (0300-5551001, 03005551001 and +92 300 5551001 give the same key); null when too short. */
export function phoneKey(text: string | null | undefined): string | null {
    const d = digitsOf(text);
    if (d.length < MIN_PHONE_DIGITS) return null;
    return d.length > COMPARE_DIGITS ? d.slice(-COMPARE_DIGITS) : d;
}

/** True when what the cashier typed is a whole phone number rather than a name or a few digits. */
export function looksLikePhone(query: string): boolean {
    return phoneKey(query) !== null && /^[\d\s+()\-.]+$/.test(query.trim());
}

/** The customer whose phone or mobile is that number, ignoring formatting and country prefix. */
export function findByPhone(customers: readonly SyncCustomer[], query: string): SyncCustomer | undefined {
    const key = phoneKey(query);
    return key ? customers.find(c => phoneKey(c.mobile) === key || phoneKey(c.phone) === key) : undefined;
}

/**
 * Whether a customer matches the search box: by name, code or email as typed, or by phone — digits only, so typing
 * 03005551001 finds 0300-5551001 and typing 5551 finds it too.
 */
export function matchesCustomer(c: SyncCustomer, query: string): boolean {
    const q = query.trim().toLowerCase();
    if (!q) return true;
    if (c.name.toLowerCase().includes(q) || c.code.toLowerCase().includes(q) || (c.email ?? '').toLowerCase().includes(q)) return true;
    if ((c.phone ?? '').includes(q) || (c.mobile ?? '').includes(q)) return true;
    const d = digitsOf(q);
    if (d.length >= 3 && /^[\d\s+()\-.]+$/.test(q)) {
        const tail = d.length > COMPARE_DIGITS ? d.slice(-COMPARE_DIGITS) : d;
        return digitsOf(c.phone).includes(tail) || digitsOf(c.mobile).includes(tail);
    }
    return false;
}
