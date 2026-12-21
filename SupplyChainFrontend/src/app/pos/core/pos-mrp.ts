// Maximum retail price (MRP). In Pakistan DRAP prints one on every medicine pack: sell at or below it, never above (a discount is
// fine). The catalogue carries `mrp` only for an item that has one. The server enforces the same rule on every sale.
import { CatalogItem } from './pos.models';

const money = (n: number) => n.toFixed(2);
const round2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;

/**
 * Why a line at `unitPrice` (the till's own price: pack price, or per-unit for a loose line) may not be sold, or null.
 * MRP is tax-inclusive, so a tax-exclusive store's price is grossed up by the tax percent before comparing. A loose unit is
 * compared with its share of the pack MRP (MRP / units per pack, 2 decimals), like the server.
 */
export function mrpRefusal(
    item: Pick<CatalogItem, 'mrp'>,
    label: string,
    unitPrice: number,
    unitsPerPack: number | null,
    taxPercent: number,
    taxInclusive: boolean
): string | null {
    const mrp = item.mrp;
    if (mrp == null || !(mrp > 0)) return null;
    const cap = unitsPerPack && unitsPerPack > 1 ? round2(mrp / unitsPerPack) : mrp;
    const gross = taxInclusive ? unitPrice : round2(unitPrice * (1 + taxPercent / 100));
    return gross > cap ? `${label}: price ${money(gross)} is above MRP ${money(cap)}` + (unitsPerPack && unitsPerPack > 1 ? ' per unit.' : '.') : null;
}
