import { round } from '../sale-form/sale-lines';

/** Longest amount the Received box takes, typed or pressed on the pad. */
export const MAX_TENDER = 12;

/** What is typed in the Received box: digits and one point, at most MAX_TENDER characters. */
export function cleanTender(raw: string): string {
  const [whole, ...rest] = raw.replace(/[^0-9.]/g, '').split('.');
  return (rest.length ? `${whole}.${rest.join('')}` : whole).slice(0, MAX_TENDER);
}

/** One key of the pay pad: a digit, '.' (once) or 'back'. */
export function pressKey(tendered: string, key: string): string {
  if (key === 'back') return tendered.slice(0, -1);
  if (key === '.' && tendered.includes('.')) return tendered;
  return (tendered + key).slice(0, MAX_TENDER);
}

/**
 * What the bill is paid with, or why it cannot be posted. `total` is the bill's size (positive); `tendered` is the
 * Received box ('' means the exact total). On credit nothing is received. A walk-in pays now and pays it all:
 * less in hand would put money in the books that is not in the till.
 */
export function payment(total: number, tendered: string, walkIn: boolean, onCredit: boolean):
  { received: number } | { short: number } | { problem: string } {
  if (onCredit) return walkIn ? { problem: 'A walk-in pays now: choose cash or bank, or choose a customer for credit.' } : { received: 0 };
  const given = Number(tendered || 0);
  if (walkIn && tendered && given < total) return { short: round(total - given, 2) };
  return { received: round(Math.min(given || total, total), 2) };
}
