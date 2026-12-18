import { BatchBalance, StockPart } from '../../data-access/stock.api';

/** One editable line of a stock document. Qty is in the chosen unit; rate is per that unit (opening, count gains). */
export interface DraftLine {
  key: number;
  productId: string;
  /** The colour / size; '' = none chosen (the default variant, for a product without them). */
  variantId: string;
  productUnitId: string;
  qty: number | null;
  rate: number | null;
  /** Transfers and count losses: '' = oldest first (FIFO). */
  batchId: string;
  /** Opening: the lot number on the bag; '' = document number / line. */
  batchNo: string;
  notes: string;
}

let nextKey = 1;

export const newLine = (patch: Partial<DraftLine> = {}): DraftLine => ({
  key: nextKey++, productId: '', variantId: '', productUnitId: '', qty: null, rate: null, batchId: '', batchNo: '', notes: '', ...patch,
});

export const round = (v: number, digits: number) => Math.round(v * 10 ** digits) / 10 ** digits;

export interface FifoResult {
  parts: StockPart[];
  value: number;
  /** Base units missing; 0 when the store has enough. */
  short: number;
}

/**
 * What an issue of `qty` base units takes from batches (oldest first), as the server does: the last of a batch takes
 * exactly what is left of its value, so rounding never strands a few paisa.
 */
export function fifo(batches: BatchBalance[], qty: number, batchId = ''): FifoResult {
  const pool = batchId ? batches.filter((b) => b.batchId === batchId) : batches;
  const parts: StockPart[] = [];
  let left = round(qty, 3);
  for (const b of pool) {
    if (left <= 0) break;
    const take = Math.min(left, b.qty);
    const value = take === b.qty ? b.value : Math.min(b.value, round(take * b.unitCost, 2));
    parts.push({ batchId: b.batchId, batchNo: b.batchNo, receivedDate: b.receivedDate, qty: take, unitCost: b.unitCost, value });
    left = round(left - take, 3);
  }
  return { parts, value: round(parts.reduce((s, p) => s + p.value, 0), 2), short: Math.max(0, left) };
}
