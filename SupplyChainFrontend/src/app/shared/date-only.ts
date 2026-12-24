/** A calendar date as yyyy-MM-dd in the reader's own time zone, which is the day they picked. */
export function toDateOnly(date: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${p(date.getMonth() + 1)}-${p(date.getDate())}`;
}

/** "2026-09-30T00:00:00Z" is the 30th, wherever the reader is. */
export function fromDateOnly(iso: string): Date {
  const [y, m, d] = iso.slice(0, 10).split('-').map(Number);
  return new Date(y, m - 1, d);
}

/** The moment the reader's own day begins, as the server's UTC time: a day in Pakistan starts at 19:00 the day before. */
export function dayStartUtc(date: Date): string {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate()).toISOString();
}

/** The last moment of the reader's own day, as the server's UTC time. */
export function dayEndUtc(date: Date): string {
  return new Date(date.getFullYear(), date.getMonth(), date.getDate(), 23, 59, 59, 999).toISOString();
}

/** Whole days from today to a calendar date: 0 today, 3 in three days, -2 two days ago. */
export function daysUntil(iso: string, now: Date = new Date()): number {
  const d = fromDateOnly(iso);
  return Math.round((d.getTime() - new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime()) / 864e5);
}
