import { ProductUnit } from '../../../products/data-access/products.api';
import { lineAmounts, priceFor } from './sale-lines';

const unit = (over: Partial<ProductUnit>): ProductUnit => ({
  id: 'u', kind: 'Standard', unitId: null, code: 'PCS', unitName: null, group: 'Count', defQty: null, defRef: null, definition: '', factorToBase: 1,
  isBase: false, isOverride: false, byWeight: false, allowLineOverride: false, isPurchaseDefault: false, isSaleDefault: false, sortOrder: 0, isActive: true,
  retail: null, wholesale: null, dealer: null, ...over,
});

describe('sale lines', () => {
  it('works out a line like the server: qty × rate less a percent or an amount', () => {
    expect(lineAmounts({ qty: 3, rate: 2000, discount: 5, discountIsAmount: false })).toEqual({ gross: 6000, discount: 300, amount: 5700 });
    expect(lineAmounts({ qty: 2, rate: 100, discount: 15, discountIsAmount: true })).toEqual({ gross: 200, discount: 15, amount: 185 });
  });

  it('takes the unit price from the list, else base price × factor', () => {
    const pcs = unit({ id: 'pcs', isBase: true, retail: 15, wholesale: 14 });
    const gross = unit({ id: 'gross', code: 'GROSS', factorToBase: 144, wholesale: 1900 });
    const units = [pcs, gross];
    expect(priceFor(gross, units, 'Wholesale')).toBe(1900);   // set on the unit
    expect(priceFor(gross, units, 'Retail')).toBe(2160);      // 15 × 144
    expect(priceFor(gross, units, 'Dealer')).toBeNull();      // nothing set anywhere
  });
});
