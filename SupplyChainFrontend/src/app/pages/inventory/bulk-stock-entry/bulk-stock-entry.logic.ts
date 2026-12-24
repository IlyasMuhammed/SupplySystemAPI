import { LabelValues, labelText } from '../../../layout/labels/labels';
import type { LabelKey } from '../../../layout/labels/labels.en';
import { BulkGridRow, BulkLine } from '../../../services/bulk-stock-entry.service';

/** Turns a label into the words the reader sees. */
export type Say = (key: LabelKey, values?: LabelValues) => string;
const english: Say = (key, values) => labelText(key, null, values);

/** A line as typed on the screen: text from the inputs, numbers where they parse. */
export interface BulkLineVm {
  quantity: number | null;
  batchNumber: string;
  /** yyyy-MM-dd from a date input. */
  expiryDate: string;
  unitCost: number | null;
  sellingPrice: number | null;
  reorderLevel: number | null;
}

export const emptyLine = (): BulkLineVm => ({ quantity: null, batchNumber: '', expiryDate: '', unitCost: null, sellingPrice: null, reorderLevel: null });

/** Anything typed at all. An untouched row is not part of the draft. */
export function hasInput(l: BulkLineVm): boolean {
  return l.quantity !== null || l.batchNumber.trim() !== '' || l.expiryDate !== '' || l.unitCost !== null
    || l.sellingPrice !== null || l.reorderLevel !== null;
}

/** A line as the server stores it. */
export function toServerLine(variantUuid: string, l: BulkLineVm): BulkLine {
  return {
    variantUuid,
    quantity: l.quantity,
    batchNumber: l.batchNumber.trim() || null,
    expiryDate: l.expiryDate || null,
    unitCost: l.unitCost,
    sellingPrice: l.sellingPrice,
    reorderLevel: l.reorderLevel
  };
}

export function fromServerLine(s: BulkLine): BulkLineVm {
  return {
    quantity: s.quantity ?? null,
    batchNumber: s.batchNumber ?? '',
    expiryDate: s.expiryDate ? s.expiryDate.slice(0, 10) : '',
    unitCost: s.unitCost ?? null,
    sellingPrice: s.sellingPrice ?? null,
    reorderLevel: s.reorderLevel ?? null
  };
}

/** Today as yyyy-MM-dd in the reader's own zone. */
export function today(now: Date = new Date()): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${now.getFullYear()}-${p(now.getMonth() + 1)}-${p(now.getDate())}`;
}

/**
 * The same rules the server applies when the draft is posted, as soon as they are typed: batch and expiry for
 * medicines and batch-tracked products, no expired date, a cost with every quantity, a price within the printed MRP.
 * The server stays the judge; this only saves a round trip.
 */
export function checkLine(row: BulkGridRow, l: BulkLineVm, day: string = today(), say: Say = english): string[] {
  if (!hasInput(l)) return [];
  const errors: string[] = [];
  const quantity = l.quantity ?? 0;
  if (quantity < 0) errors.push(say('stock.badQuantity'));
  if (l.sellingPrice !== null && l.sellingPrice < 0) errors.push(say('stock.badSalePrice'));
  else if (l.sellingPrice !== null && row.mrp != null && l.sellingPrice > row.mrp) errors.push(say('stock.aboveMrp', { price: row.mrp }));
  if (l.reorderLevel !== null && l.reorderLevel < 0) errors.push(say('stock.badReorder'));

  if (quantity > 0) {
    if (l.unitCost === null) errors.push(say('stock.needPrice'));
    else if (l.unitCost < 0) errors.push(say('stock.badPrice'));
    if (row.batchRequired && l.batchNumber.trim() === '') errors.push(say('stock.needBatch'));
    if (!row.batchRequired && l.batchNumber.trim() !== '') errors.push(say('stock.noBatch'));
    if (row.expiryRequired && l.expiryDate === '') errors.push(say('stock.needExpiry'));
    if (l.expiryDate !== '' && l.expiryDate < day) errors.push(say('stock.expired'));
  } else if (l.quantity === null || l.quantity === 0) {
    if (l.batchNumber.trim() !== '' || l.expiryDate !== '' || l.unitCost !== null) errors.push(say('stock.needQuantity'));
    else if (l.sellingPrice === null && l.reorderLevel === null) errors.push(say('stock.needSomething'));
  }
  return errors;
}

/**
 * Every line of one product: each line's own problems, plus those between its lines. The server posts one line per
 * batch and holds the price and reorder level on the product, so a repeated batch or two different prices are refused.
 */
export function checkLines(row: BulkGridRow, lines: BulkLineVm[], day: string = today(), say: Say = english): string[][] {
  const batches = new Set<string>();
  let price: number | null = null;
  let reorder: number | null = null;
  return lines.map(l => {
    const errors = checkLine(row, l, day, say);
    const batch = l.batchNumber.trim().toLowerCase();
    if ((l.quantity ?? 0) > 0 && batch !== '') {
      if (batches.has(batch)) errors.push(say('stock.sameBatch', { batch: l.batchNumber.trim() }));
      batches.add(batch);
    }
    if ((price !== null && l.sellingPrice !== null && l.sellingPrice !== price)
      || (reorder !== null && l.reorderLevel !== null && l.reorderLevel !== reorder))
      errors.push(say('stock.onePrice'));
    price ??= l.sellingPrice;
    reorder ??= l.reorderLevel;
    return errors;
  });
}

/** How many lines put stock in, and how many only change price / reorder level. */
export function summarize(lines: BulkLineVm[]): { stockLines: number; priceOnlyLines: number } {
  const used = lines.filter(hasInput);
  const stock = used.filter(l => (l.quantity ?? 0) > 0).length;
  return { stockLines: stock, priceOnlyLines: used.length - stock };
}
