import { toDateOnly } from '../../../shared/date-only';
import type { LabelKey } from '../../../layout/labels/labels.en';
import type { ReceiveItem, ReceiveLine, ReceiveOrderLine } from '../../../services/receive-stock.service';

/** A row of the bill as it is being typed. */
export interface Row {
  id: number;
  poLineUuid: string | null;
  item: ReceiveItem | null;
  name: string;
  unit: string;
  /** What the order still waits for; null when the item is not on the order (or there is none). */
  waiting: number | null;
  requiresInspection: boolean;
  batch: string;
  expiry: string;
  quantity: number | null;
  free: number | null;
  rejected: number | null;
  reason: string | null;
  price: number | null;
  salePrice: number | null;
}

export type Field = 'batch' | 'expiry' | 'quantity' | 'free' | 'rejected' | 'reason' | 'price' | 'salePrice';
/** What is wrong with a box: which label says it, and the number in it. */
export interface Problem { key: LabelKey; n?: number; }

let nextId = 1;
export function newRow(from: Partial<Row>): Row {
  return {
    id: nextId++, poLineUuid: null, item: null, name: '', unit: '', waiting: null, requiresInspection: false,
    batch: '', expiry: '', quantity: null, free: null, rejected: null, reason: null, price: null, salePrice: null, ...from
  };
}

export const rowOfItem = (item: ReceiveItem): Row => newRow({ item, name: item.name, unit: item.unit ?? '', price: item.lastPrice ?? null, salePrice: item.salePrice ?? null });

export const rowOfOrder = (line: ReceiveOrderLine): Row => newRow({
  poLineUuid: line.poLineUuid, item: line.item ?? null, name: line.description, unit: line.unit ?? line.item?.unit ?? '', waiting: line.waiting,
  requiresInspection: line.requiresInspection, quantity: line.waiting, price: line.price, salePrice: line.item?.salePrice ?? null
});

/** The same item again, for goods that came in more than one batch. */
export const anotherBatch = (r: Row): Row => newRow({
  poLineUuid: r.poLineUuid, item: r.item, name: r.name, unit: r.unit, waiting: r.waiting, requiresInspection: r.requiresInspection, price: r.price, salePrice: r.salePrice
});

/** "8/28", "08/2028", "0828" and "082028" are the last day of that month; "15/08/2028" is that day. Null when it is no date. */
export function parseExpiry(text: string): Date | null {
  const t = text.trim();
  let m = /^(\d{1,2})[/\-. ](\d{1,2})[/\-. ](\d{4})$/.exec(t);
  if (m) {
    const [d, mo, y] = [+m[1], +m[2], +m[3]];
    const date = new Date(y, mo - 1, d);
    return date.getMonth() === mo - 1 && date.getDate() === d ? date : null;
  }
  m = /^(\d{1,2})[/\-. ](\d{2}|\d{4})$/.exec(t) ?? /^(\d{2})(\d{2}|\d{4})$/.exec(t);
  if (!m) return null;
  const month = +m[1];
  const year = m[2].length === 2 ? 2000 + +m[2] : +m[2];
  return month >= 1 && month <= 12 && year >= 2000 && year <= 2099 ? new Date(year, month, 0) : null;
}

/** As the box shows it once typed: 08/2028, or the full day when one was given. */
export function expiryText(date: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  const monthEnd = new Date(date.getFullYear(), date.getMonth() + 1, 0).getDate() === date.getDate();
  return `${monthEnd ? '' : p(date.getDate()) + '/'}${p(date.getMonth() + 1)}/${date.getFullYear()}`;
}

export function expiresWithin(date: Date, months: number, today = new Date()): boolean {
  return date < new Date(today.getFullYear(), today.getMonth() + months, today.getDate());
}

/** "10 x 10's" is 100, "20 tablets" is 20; null for "60 ml" and anything else that is not a count. */
export function piecesPerPack(packSize: string | null | undefined): number | null {
  const m = /^\s*(\d+)(?:\s*[x×*]\s*(\d+))?(?:\s*[x×*]\s*(\d+))?\s*(?:['’]?s|tab\w*|cap\w*)?\.?\s*$/i.exec(packSize ?? '');
  if (!m) return null;
  const n = +m[1] * +(m[2] ?? 1) * +(m[3] ?? 1);
  return n > 1 ? n : null;
}

const cents = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;
export const arrived = (r: Row): boolean => (r.quantity ?? 0) > 0 || (r.free ?? 0) > 0;
export const accepted = (r: Row): number => Math.max(0, (r.quantity ?? 0) - (r.rejected ?? 0));
export const amount = (r: Row): number => cents((r.quantity ?? 0) * (r.price ?? 0));

export interface Totals { quantity: number; free: number; accepted: number; rejected: number; amount: number; }
export function totals(rows: Row[]): Totals {
  const sum = (of: (r: Row) => number) => rows.reduce((s, r) => s + of(r), 0);
  return { quantity: sum((r) => r.quantity ?? 0), free: sum((r) => r.free ?? 0), accepted: sum(accepted), rejected: sum((r) => r.rejected ?? 0), amount: cents(sum(amount)) };
}

/** The server's: a bill rounded to the rupee is right. */
export const ROUNDING_ALLOWED = 1;
export const matchesBill = (total: number, bill: number | null): boolean => bill !== null && Math.abs(total - bill) < ROUNDING_ALLOWED;
const OVER_RECEIPT = 1.03;

/** What is wrong in this row, box by box. An order line that brought nothing needs nothing; a row somebody added is there for a reason. */
export function rowProblems(r: Row, all: Row[], today = new Date()): Partial<Record<Field, Problem>> {
  if (!arrived(r)) return r.waiting === null ? { quantity: { key: 'receive.needQuantity' } } : {};
  const p: Partial<Record<Field, Problem>> = {};
  if (!r.item) p.batch = { key: 'receive.unlinked' };
  else if (r.item.batchRequired && !r.batch.trim()) p.batch = { key: 'receive.needBatch' };

  const date = parseExpiry(r.expiry);
  if (r.expiry.trim() && !date) p.expiry = { key: 'receive.badExpiry' };
  else if (r.item?.batchRequired && !date) p.expiry = { key: 'receive.needExpiry' };
  else if (r.item?.batchRequired && date && date < new Date(today.getFullYear(), today.getMonth(), today.getDate())) p.expiry = { key: 'receive.expired' };

  if (r.waiting !== null) {
    const got = all.filter((x) => x.poLineUuid === r.poLineUuid).reduce((s, x) => s + (x.quantity ?? 0), 0);
    if (got > r.waiting * OVER_RECEIPT) p.quantity = { key: 'receive.overOrder', n: r.waiting };
  }
  if ((r.rejected ?? 0) > (r.quantity ?? 0)) p.rejected = { key: 'receive.tooManyRejected' };
  else if ((r.rejected ?? 0) > 0 && !r.reason) p.reason = { key: 'receive.needReason' };
  if ((r.quantity ?? 0) > 0 && r.price === null) p.price = { key: 'receive.needPrice' };
  if (r.salePrice !== null && r.item?.mrp != null && r.salePrice > r.item.mrp) p.salePrice = { key: 'receive.aboveMrp', n: r.item.mrp };
  return p;
}

export function toLine(r: Row): ReceiveLine {
  const date = parseExpiry(r.expiry);
  return {
    poLineUuid: r.poLineUuid, variantUuid: r.item?.variantUuid ?? null, description: r.name, unit: r.unit || null, batchNumber: r.batch.trim() || null,
    expiryDate: date ? toDateOnly(date) : null, quantity: r.quantity ?? 0, free: r.free ?? 0, rejected: r.rejected ?? 0,
    rejectionReason: (r.rejected ?? 0) > 0 ? r.reason : null, price: r.price ?? 0, salePrice: r.salePrice
  };
}
