import { ProductUnit } from '../../../products/data-access/products.api';
import { PriceList, ReturnableSaleLine } from '../../data-access/sales.api';

/** One line being typed. Discount: a percent, or money when `discountIsAmount`. batchId '' = FIFO. */
export interface DraftSaleLine {
  key: number;
  productId: string;
  /** The colour / size; '' = none chosen (the default variant, for a product without them). */
  variantId: string;
  productUnitId: string;
  qty: number | null;
  rate: number | null;
  /** True once the user typed a rate: a unit or price list change then leaves it alone. */
  rateTyped: boolean;
  discount: number | null;
  discountIsAmount: boolean;
  batchId: string;
  notes: string;
  /** The goods come back (an R line). */
  isReturn: boolean;
  /** Return line: the invoice line they were sold on (null = without invoice); product, unit and rate come from it. */
  src: ReturnableSaleLine | null;
}

let nextKey = 1;

/** Nothing typed yet: the entry bar's line is left out of the invoice. */
export const isBlankLine = (l: DraftSaleLine) => !l.productId && !l.src && l.qty === null && l.rate === null;

export function newSaleLine(init: Partial<DraftSaleLine> = {}): DraftSaleLine {
  return {
    key: nextKey++, productId: '', variantId: '', productUnitId: '', qty: null, rate: null, rateTyped: false, discount: null, discountIsAmount: false, batchId: '',
    notes: '', isReturn: false, src: null, ...init,
  };
}

export const round = (v: number, places: number) => {
  const f = 10 ** places;
  return Math.round((v + Number.EPSILON) * f) / f;
};

const money = (v: number) => round(v, 2);

/** The same sums as the server (SaleService.FillAsync): gross, discount, amount. */
export function lineAmounts(line: Pick<DraftSaleLine, 'qty' | 'rate' | 'discount' | 'discountIsAmount'>): { gross: number; discount: number; amount: number } {
  const gross = money((line.qty ?? 0) * (line.rate ?? 0));
  const discount = line.discountIsAmount ? money(line.discount ?? 0) : money((gross * (line.discount ?? 0)) / 100);
  return { gross, discount, amount: money(gross - discount) };
}

const KEY: Record<PriceList, 'retail' | 'wholesale' | 'dealer'> = { Retail: 'retail', Wholesale: 'wholesale', Dealer: 'dealer' };

/** A unit's price on a list: as set, else the base unit's price × the unit's factor (module 05 step 4); null when neither is set. */
export function priceFor(unit: ProductUnit, units: ProductUnit[], list: PriceList): number | null {
  const own = unit[KEY[list]];
  if (own !== null && own !== undefined) return own;
  const base = units.find((u) => u.isBase)?.[KEY[list]];
  return base === null || base === undefined ? null : round(base * unit.factorToBase, 4);
}
