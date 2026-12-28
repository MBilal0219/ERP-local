import { LandedCostBasis } from '../../data-access/purchasing.api';

/** One line being typed. Discount: a percent, or money when `discountIsAmount`. */
export interface DraftPurchaseLine {
  key: number;
  productId: string;
  /** The colour / size; '' = none chosen (the default variant, for a product without them). */
  variantId: string;
  productUnitId: string;
  qty: number | null;
  rate: number | null;
  discount: number | null;
  discountIsAmount: boolean;
  batchNo: string;
  /** Inventory control → batch expiry: the lot's dates (yyyy-mm-dd), '' = none. */
  expiry: string;
  mfgDate: string;
  weightSlipNo: string;
  notes: string;
  /** GRN: the purchase order line it receives against ('' = none). */
  orderLineId: string;
  /** Bill: the GRN line it bills ('' = none); its qty, unit and lot are fixed. */
  grnLineId: string;
  /** Return: the purchase or bill line it sends back ('' = none); unit and lot are fixed, the qty up to `grn.left`. */
  returnOfLineId: string;
  /**
   * Bill / return: the source line (GRN line, or purchase line sent back), shown in place of the product pickers.
   * Return only: `left` to send back, and `factor` to its base unit.
   */
  grn: { no: string; product: string; qtyText: string; rate: number; baseQty: number; baseUnitCode: string; storeId: string; left?: number; factor?: number; unitCode?: string } | null;
}

let nextKey = 1;

export function newPurchaseLine(init: Partial<DraftPurchaseLine> = {}): DraftPurchaseLine {
  return {
    key: nextKey++, productId: '', variantId: '', productUnitId: '', qty: null, rate: null, discount: null, discountIsAmount: false, batchNo: '', expiry: '', mfgDate: '', weightSlipNo: '',
    notes: '', orderLineId: '', grnLineId: '', returnOfLineId: '', grn: null, ...init,
  };
}

export const round = (v: number, places: number) => {
  const f = 10 ** places;
  return Math.round((v + Number.EPSILON) * f) / f;
};

const money = (v: number) => round(v, 2);

/** The same sums as the server (PurchaseService.FillAsync): gross, discount, amount. */
export function lineAmounts(line: Pick<DraftPurchaseLine, 'qty' | 'rate' | 'discount' | 'discountIsAmount'>): { gross: number; discount: number; amount: number } {
  const gross = money((line.qty ?? 0) * (line.rate ?? 0));
  const discount = line.discountIsAmount ? money(line.discount ?? 0) : money((gross * (line.discount ?? 0)) / 100);
  return { gross, discount, amount: money(gross - discount) };
}

/**
 * Freight + other charges − bill discount spread over the lines by amount or by base quantity; the rounding remainder
 * goes on the last line (PurchaseService.Spread).
 */
export function spread(lines: { amount: number; baseQty: number }[], extra: number, basis: LandedCostBasis): number[] {
  if (lines.length === 0 || extra === 0) return lines.map(() => 0);
  let weights = lines.map((l) => (basis === 'Quantity' ? l.baseQty : l.amount));
  let total = weights.reduce((s, w) => s + w, 0);
  if (total === 0) {
    weights = lines.map((l) => l.baseQty);
    total = weights.reduce((s, w) => s + w, 0);
  }
  if (total === 0) return lines.map(() => 0);
  const shares = weights.map((w) => money((extra * w) / total));
  const given = shares.slice(0, -1).reduce((s, v) => s + v, 0);
  shares[shares.length - 1] = money(extra - given);
  return shares;
}
