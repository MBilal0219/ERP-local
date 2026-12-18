import { EntityOption } from '../../../shared/components/entity-select/entity-select';
import { Product, ProductLookup, ProductUnit, ProductVariant } from './products.api';

/**
 * Colours and sizes on a line (module 06, variants). The same rules as the server: ProductService.VariantOf, FactorFor and
 * ConvertToBaseAsync.
 */

export type VariantPriceList = 'Retail' | 'Wholesale' | 'Dealer';

const round = (v: number, places: number) => {
  const f = 10 ** places;
  return Math.round((v + Number.EPSILON) * f) / f;
};

/** Active colours / sizes (not the hidden default variant). */
export function activeVariants(product: Product | null | undefined): ProductVariant[] {
  return (product?.variants ?? []).filter((v) => !v.isDefault && v.isActive);
}

/** True when a line of this product must say which colour or size. */
export function hasVariants(product: Product | null | undefined): boolean {
  return activeVariants(product).length > 0;
}

/** The variant a line uses: the chosen one, else the default variant when the product has no colours or sizes. */
export function variantOf(product: Product | null | undefined, variantId: string | null | undefined): ProductVariant | null {
  if (!product) return null;
  if (variantId) return product.variants.find((v) => v.id === variantId) ?? null;
  return hasVariants(product) ? null : (product.variants.find((v) => v.isDefault) ?? null);
}

/** Options for the colour / size select; stock (base qty by variant id) shows as the hint. */
export function variantOptions(product: Product | null | undefined, stock?: Map<string, number> | null, baseUnitCode?: string): EntityOption[] {
  return activeVariants(product).map((v) => {
    const qty = stock?.get(v.id);
    const hint = qty === undefined ? v.sku : `${v.sku} · ${qty} ${baseUnitCode ?? ''}`.trim();
    return { id: v.id, label: v.name ?? v.sku, hint };
  });
}

/** A unit's factor for a variant: a unit converted by weight uses the variant's own weight per piece. */
export function variantFactor(product: Product, unit: ProductUnit, variant: ProductVariant | null | undefined): number {
  const vw = variant?.weightPerPieceG;
  const pw = product.weightPerPieceG;
  if (!unit.byWeight || !vw || !pw || vw === pw) return unit.factorToBase;
  return round(product.baseGroup === 'Weight' ? (unit.factorToBase * vw) / pw : (unit.factorToBase * pw) / vw, 10);
}

const UNIT_KEY: Record<VariantPriceList, 'retail' | 'wholesale' | 'dealer'> = { Retail: 'retail', Wholesale: 'wholesale', Dealer: 'dealer' };
const VARIANT_KEY: Record<VariantPriceList, 'retailPrice' | 'wholesalePrice' | 'dealerPrice'> = {
  Retail: 'retailPrice', Wholesale: 'wholesalePrice', Dealer: 'dealerPrice',
};

/**
 * The rate per typed unit on a list: the variant's own base price × factor when set, else the unit's own price
 * (when the factor is the unit's), else the base unit's price × factor; null when none is set.
 */
export function variantPrice(product: Product, unit: ProductUnit, variant: ProductVariant | null | undefined, list: VariantPriceList): number | null {
  const factor = variantFactor(product, unit, variant);
  const vp = variant?.[VARIANT_KEY[list]];
  if (vp !== null && vp !== undefined) return round(vp * factor, 4);
  const own = factor === unit.factorToBase ? unit[UNIT_KEY[list]] : null;
  if (own !== null && own !== undefined) return own;
  const base = product.units.find((u) => u.isBase)?.[UNIT_KEY[list]];
  return base === null || base === undefined ? null : round(base * factor, 4);
}

/** The cost of one typed unit for a variant: its own cost rate, else the product's, × factor. */
export function variantCost(product: Product, unit: ProductUnit, variant: ProductVariant | null | undefined): number | null {
  const cost = variant?.costRate ?? product.costRate;
  return cost === null || cost === undefined ? null : round(cost * variantFactor(product, unit, variant), 4);
}

/** The toast after a scan: "Mixer tap · Red · 1/2\"", plus the pack for a pack's code ("· DOZEN"). */
export function scanTitle(hit: ProductLookup): string {
  return [hit.productName, hit.variantName, hit.productUnitId ? hit.unitCode : null].filter((x) => !!x).join(' · ');
}
