// Pharmacy module on the till. The server sends medicine details and stock batches only to a pharmacy, so everything here
// does nothing for any other business.
import { CatalogItem, StockRow } from './pos.models';

/** A batch expiring within this many days is pointed out to the cashier. */
export const NEAR_EXPIRY_DAYS = 90;

export interface Shelf {
    /** Units that may be sold: unexpired and undated stock, less what this till sold and has not synced yet. */
    sellable: number;
    /** Units on the shelf past their expiry date. */
    expired: number;
    /** Expiry date (yyyy-mm-dd) of the batch that goes out next, when it expires within {@link NEAR_EXPIRY_DAYS}. */
    nearExpiry: string | null;
}

/** The till's own calendar date, yyyy-mm-dd. A batch can be sold through its expiry date. */
export function todayIso(now: Date = new Date()): string {
    const p = (n: number) => String(n).padStart(2, '0');
    return `${now.getFullYear()}-${p(now.getMonth() + 1)}-${p(now.getDate())}`;
}

export function addDays(iso: string, days: number): string {
    const d = new Date(`${iso}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() + days);
    return d.toISOString().slice(0, 10);
}

/** "2027-01-31" → "31 Jan 2027". */
export function expiryLabel(iso: string): string {
    const [y, m, d] = iso.slice(0, 10).split('-').map(Number);
    return `${d} ${['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'][m - 1]} ${y}`;
}

/** Null when the stock row carries no batches (not a pharmacy, or nothing was ever received). */
export function shelfOf(row: StockRow | undefined, pending = 0, today: string = todayIso()): Shelf | null {
    if (!row?.batches) return null;
    const dated = [...row.batches].sort((a, b) => a.expiryDate.localeCompare(b.expiryDate));
    const expired = dated.filter(b => b.expiryDate < today).reduce((s, b) => s + b.quantity, 0);

    // Unsynced sales take the earliest-expiring batch first, as the server will.
    let taken = pending;
    let good = 0;
    let next: string | null = null;
    for (const batch of dated.filter(b => b.expiryDate >= today)) {
        const used = Math.min(taken, batch.quantity);
        taken -= used;
        const left = batch.quantity - used;
        if (left > 0) next ??= batch.expiryDate;
        good += left;
    }
    const sellable = good + Math.max(0, (row.undated ?? 0) - taken);
    return { sellable, expired, nearExpiry: next !== null && next <= addDays(today, NEAR_EXPIRY_DAYS) ? next : null };
}

/**
 * Why this quantity may not be sold, or null. Only expired stock blocks: an item that was never received still sells
 * (the server books it below zero). Nobody can override this.
 */
export function expiredBlock(shelf: Shelf | null, quantity: number, name: string, loose?: { unitsPerPack: number } | null): string | null {
    if (!shelf || shelf.expired <= 0 || quantity <= shelf.sellable + looseSlack(loose)) return null;
    return shelf.sellable > 0
        ? `${name}: only ${shelf.sellable} can be sold. The rest of the stock is expired.`
        : `${name} cannot be sold: the stock here is expired.`;
}

/** Other medicines with the same salt, strength and form, those that can be sold first, then cheapest. */
export function alternativesOf(item: Pick<CatalogItem, 'variantUuid' | 'matchKey'>, items: CatalogItem[], available: (variantUuid: string) => number): CatalogItem[] {
    if (!item.matchKey) return [];
    return items
        .filter(i => i.isActive && i.matchKey === item.matchKey && i.variantUuid !== item.variantUuid)
        .sort((a, b) => Number(available(b.variantUuid) > 0) - Number(available(a.variantUuid) > 0) || a.price - b.price || a.name.localeCompare(b.name));
}

/**
 * What the alternatives list shows before "show all": those with stock to sell. The catalogue can hold well over a hundred
 * makes of one medicine, most of them never bought by this shop.
 */
export function inStockOnly(all: CatalogItem[], available: (variantUuid: string) => number): CatalogItem[] {
    return all.filter(i => available(i.variantUuid) > 0);
}

/** "Paracetamol 500 mg · Tablet". */
export function saltLine(i: Pick<CatalogItem, 'genericName' | 'strength' | 'dosageForm'>): string {
    return [[i.genericName, i.strength].filter(Boolean).join(' '), i.dosageForm].filter(Boolean).join(' · ');
}

/**
 * The name as printed on the customer's receipt: the supplier / company in brackets is dropped
 * ("Metrogyl 400 Tabs. (UNEXOLABS (PVT) LTD.) [10x10's]" → "Metrogyl 400 Tabs. [10x10's]"). The pack size stays.
 */
export function receiptName(name: string): string {
    const cleaned = name.replace(/\s*\((?:[^()]|\([^()]*\))*\)(?=\s*(?:\[[^\]]*\])?\s*$)/, '').replace(/\s{2,}/g, ' ').trim();
    return cleaned || name;
}

// The medicine data names salts as RxNorm does (US); pharmacists here use the British / international name.
const SALT_ALIASES: [string, string][] = [
    ['paracetamol', 'acetaminophen'],
    ['salbutamol', 'albuterol'],
    ['adrenaline', 'epinephrine'],
    ['noradrenaline', 'norepinephrine'],
    ['lignocaine', 'lidocaine'],
    ['frusemide', 'furosemide'],
    ['glibenclamide', 'glyburide'],
    ['pethidine', 'meperidine'],
    ['rifampicin', 'rifampin'],
    ['ciclosporin', 'cyclosporine'],
    ['amoxycillin', 'amoxicillin'],
    ['cefalexin', 'cephalexin'],
    ['cefradine', 'cephradine'],
    ['aciclovir', 'acyclovir'],
    ['chlorphenamine', 'chlorpheniramine'],
    ['hyoscine', 'scopolamine'],
    ['glyceryl trinitrate', 'nitroglycerin'],
    ['colecalciferol', 'cholecalciferol'],
    ['beclometasone', 'beclomethasone'],
    ['suxamethonium', 'succinylcholine'],
    ['hydroxycarbamide', 'hydroxyurea'],
    ['mesalazine', 'mesalamine'],
    ['phenobarbitone', 'phenobarbital'],
    ['calcipotriol', 'calcipotriene'],
    ['ergometrine', 'ergonovine'],
    ['methylergometrine', 'methylergonovine'],
    ['sulphamethoxazole', 'sulfamethoxazole'],
    ['sulphasalazine', 'sulfasalazine'],
    ['aspirin', 'acetylsalicylic'],
    ['thyroxine', 'levothyroxine']
];

/** What a typed salt may be called in the data: the text itself, and its other name once three letters of it are typed. */
export function saltTerms(query: string): string[] {
    const q = query.trim().toLowerCase();
    if (q.length < 3) return [q];
    const also = SALT_ALIASES.flatMap(([a, b]) => [...(a.startsWith(q) ? [b] : []), ...(b.startsWith(q) ? [a] : [])]);
    return [q, ...also];
}

/** A pharmacy does not sell what is not on the shelf: nothing is sold below zero. Null when the quantity is covered. */
export function outOfStockBlock(have: number, quantity: number, name: string, loose?: { unitsPerPack: number; unit: string } | null): string | null {
    if (quantity <= have + looseSlack(loose)) return null;
    if (loose) {
        // Said in what is being sold: "only 7 strips in stock", not "0.7".
        const left = Math.max(0, Math.round(have * loose.unitsPerPack));
        return left > 0 ? `${name}: only ${left} ${pluralUnit(loose.unit, left)} in stock.` : `${name} is out of stock.`;
    }
    return have > 0 ? `${name}: only ${have} in stock.` : `${name} is out of stock.`;
}

/**
 * Stock is kept in packs to 4 decimals, so one tablet of a 24-pack leaves as 0.0417 and the shelf drifts a little with every
 * loose sale. Loose units are whole, so a gap of less than half a unit is only that drift: the last tablet can still be sold.
 */
export function looseSlack(loose?: { unitsPerPack: number } | null): number {
    return loose && loose.unitsPerPack > 1 ? 0.5 / loose.unitsPerPack - 1e-6 : 1e-6;
}

/** A medicine without a selling price is not sold: it would leave the shop for nothing. Null when there is a price. */
export function noPriceBlock(item: Pick<CatalogItem, 'genericName' | 'matchKey'>, price: number, name: string): string | null {
    return (item.genericName || item.matchKey) && !(price > 0) ? `${name} has no selling price. Set its price before selling it.` : null;
}

/** "strip" -> "strips" (one of them stays singular). */
export function pluralUnit(unit: string, count: number): string {
    return count === 1 || /s$/i.test(unit) ? unit : `${unit}s`;
}

/** Packs in a loose quantity, to the 4 decimals stock is kept in (the server rounds the same way). */
export function packsOf(quantity: number, unitsPerPack?: number | null): number {
    return unitsPerPack && unitsPerPack > 1 ? Math.round((quantity / unitsPerPack) * 10000) / 10000 : quantity;
}

/**
 * Discount policy (Lahore pharmacy default): no order may be discounted by more than this share of its subtotal, whoever
 * gives it. A cashier without the discount right needs a supervisor's PIN for any discount. The server enforces the same cap.
 */
export const MAX_DISCOUNT_PERCENT = 20;

export function discountCapBlock(discountAmount: number, subtotal: number): string | null {
    if (!(discountAmount > 0) || !(subtotal > 0)) return null;
    return discountAmount / subtotal * 100 > MAX_DISCOUNT_PERCENT + 1e-9
        ? `A discount of more than ${MAX_DISCOUNT_PERCENT}% of the bill is not allowed.`
        : null;
}
