import { lineAmounts, spread } from './purchase-lines';

describe('purchase lines', () => {
  it('works out a line like the server: qty × rate less a percent or an amount', () => {
    expect(lineAmounts({ qty: 500, rate: 1900, discount: 2, discountIsAmount: false })).toEqual({ gross: 950000, discount: 19000, amount: 931000 });
    expect(lineAmounts({ qty: 100, rate: 2100, discount: 500, discountIsAmount: true })).toEqual({ gross: 210000, discount: 500, amount: 209500 });
    expect(lineAmounts({ qty: null, rate: 10, discount: null, discountIsAmount: false }).amount).toBe(0);
  });

  it('spreads charges by weight with the remainder on the last line', () => {
    const lines = [{ amount: 931000, baseQty: 500 }, { amount: 210000, baseQty: 100 }];
    expect(spread(lines, 6200, 'Quantity')).toEqual([5166.67, 1033.33]);
    expect(spread(lines, 0, 'Value')).toEqual([0, 0]);
  });

  it('spreads by value, and a bill discount lowers the cost', () => {
    const lines = [{ amount: 300, baseQty: 1 }, { amount: 100, baseQty: 9 }];
    expect(spread(lines, 40, 'Value')).toEqual([30, 10]);
    expect(spread(lines, -40, 'Value')).toEqual([-30, -10]);
  });
});
