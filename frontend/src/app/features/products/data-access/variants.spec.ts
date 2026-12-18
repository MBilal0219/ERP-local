import { describe, expect, it } from 'vitest';
import { variantMatrix } from '../components/variant-grid/variant-grid';
import { guessValue } from '../pages/product-form/combine-products';
import { combinations } from '../pages/product-form/product-variants';
import { Product, ProductUnit, ProductVariant, VariantValue } from './products.api';
import { activeVariants, hasVariants, variantFactor, variantOf, variantOptions, variantPrice } from './variants';

const unit = (over: Partial<ProductUnit>): ProductUnit => ({
  id: 'u', kind: 'Standard', unitId: null, code: 'PCS', unitName: null, group: 'Count', defQty: null, defRef: null, definition: '', factorToBase: 1,
  isBase: false, isOverride: false, byWeight: false, allowLineOverride: false, isPurchaseDefault: false, isSaleDefault: false, sortOrder: 0, isActive: true,
  retail: null, wholesale: null, dealer: null, ...over,
});

const variant = (over: Partial<ProductVariant>): ProductVariant => ({
  id: 'v', sku: 'MORA', isDefault: false, isActive: true, values: [], name: null, weightPerPieceG: null, costRate: null, retailPrice: null,
  wholesalePrice: null, dealerPrice: null, used: false, ...over,
});

const value = (attributeId: string, valueId: string, text: string) => ({ attributeId, attribute: attributeId, valueId, value: text });

// Mora: base PCS at 100 g, retail 20 / PCS; KG sold by weight (10 PCS a KG).
const pcs = unit({ id: 'pcs', isBase: true, retail: 20 });
const kg = unit({ id: 'kg', code: 'KG', group: 'Weight', factorToBase: 10, byWeight: true });
const dozen = unit({ id: 'dz', code: 'DZ', factorToBase: 12, retail: 230 });
const red12 = variant({ id: 'r12', sku: 'MORA-RED-12', name: 'Red · 1/2"', weightPerPieceG: 80, retailPrice: 25, values: [value('c', 'red', 'Red'), value('s', '12', '1/2"')] });
const blue12 = variant({ id: 'b12', sku: 'MORA-BLUE-12', name: 'Blue · 1/2"', values: [value('c', 'blue', 'Blue'), value('s', '12', '1/2"')] });
const red34 = variant({ id: 'r34', sku: 'MORA-RED-34', name: 'Red · 3/4"', isActive: false, values: [value('c', 'red', 'Red'), value('s', '34', '3/4"')] });
const product = {
  id: 'p', sku: 'MORA', name: 'Mora', baseGroup: 'Count', weightPerPieceG: 100, costRate: 12, units: [pcs, kg, dozen],
  variants: [variant({ id: 'def', isDefault: true }), red12, blue12, red34],
} as unknown as Product;
const plain = { ...product, variants: [variant({ id: 'def', isDefault: true })] } as Product;

describe('variants', () => {
  it('lists active colours and sizes and needs a choice only when there are some', () => {
    expect(activeVariants(product).map((v) => v.id)).toEqual(['r12', 'b12']);
    expect(hasVariants(product)).toBe(true);
    expect(hasVariants(plain)).toBe(false);
    expect(variantOf(plain, '')?.id).toBe('def');
    expect(variantOf(product, '')).toBeNull();
    expect(variantOf(product, 'b12')?.sku).toBe('MORA-BLUE-12');
  });

  it('shows stock as the hint', () => {
    expect(variantOptions(product, new Map([['r12', 7]]), 'PCS')).toEqual([
      { id: 'r12', label: 'Red · 1/2"', hint: 'MORA-RED-12 · 7 PCS' },
      { id: 'b12', label: 'Blue · 1/2"', hint: 'MORA-BLUE-12' },
    ]);
  });

  it('converts by the variant weight like the server', () => {
    // 1 KG of 80 g pieces = 12.5 PCS (the product's 100 g makes 10).
    expect(variantFactor(product, kg, red12)).toBe(12.5);
    expect(variantFactor(product, kg, blue12)).toBe(10);
    expect(variantFactor(product, dozen, red12)).toBe(12);
  });

  it('prices from the variant, else the unit, else the base price × factor', () => {
    expect(variantPrice(product, kg, red12, 'Retail')).toBe(312.5);
    expect(variantPrice(product, dozen, red12, 'Retail')).toBe(300);
    expect(variantPrice(product, dozen, blue12, 'Retail')).toBe(230);
    expect(variantPrice(product, kg, blue12, 'Retail')).toBe(200);
    expect(variantPrice(product, pcs, blue12, 'Dealer')).toBeNull();
  });

  it('makes every combination in attribute order', () => {
    const v = (id: string, text: string): VariantValue => ({ id, value: text, code: id, sortOrder: 0, isActive: true, used: false });
    const combos = combinations([[v('red', 'Red'), v('blue', 'Blue')], [v('12', '1/2"'), v('34', '3/4"')]]);
    expect(combos.map((c) => c.map((x) => x.id).join('-'))).toEqual(['red-12', 'red-34', 'blue-12', 'blue-34']);
    expect(combinations([[v('red', 'Red')], []])).toEqual([]);
  });

  it('lays two attributes out as a colour × size matrix', () => {
    const m = variantMatrix(activeVariants(product))!;
    expect(m.rows.map((r) => r.label)).toEqual(['Red', 'Blue']);
    expect(m.cols.map((c) => c.label)).toEqual(['1/2"']);
    expect(m.cells.get('blue|12')?.id).toBe('b12');
    expect(variantMatrix([variant({ values: [value('c', 'red', 'Red')] })])).toBeNull();
  });

  it('guesses the colour from the product name', () => {
    const v = (id: string, text: string): VariantValue => ({ id, value: text, code: id, sortOrder: 0, isActive: true, used: false });
    const colour = { id: 'c', name: 'Colour', sortOrder: 0, isActive: true, productCount: 0, values: [v('red', 'Red'), v('ab', 'Antique brass'), v('b', 'Brass')] };
    expect(guessValue('Tap red', colour)).toBe('red');
    expect(guessValue('Tap antique brass 1/2"', colour)).toBe('ab');
    expect(guessValue('Tap reddish', colour)).toBe('');
  });
});
