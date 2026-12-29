import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { MeasureUnit, UnitGroup } from './units.api';

export type ProductType = 'Raw' | 'Consumable' | 'SemiFinished' | 'Finished' | 'Scrap' | 'Trading' | 'Service';
export type ProductUnitKind = 'Standard' | 'Pack';

/** Product types (module 06) and the base unit a new product of the type usually starts with. */
export const PRODUCT_TYPES: { value: ProductType; label: string; hint: string; baseCode: string }[] = [
  { value: 'Raw', label: 'Raw material', hint: 'Bought, used in production (brass rod)', baseCode: 'KG' },
  { value: 'Consumable', label: 'Consumable', hint: 'Bought and used up (washers, boxes)', baseCode: 'Pcs' },
  { value: 'SemiFinished', label: 'Semi-finished', hint: 'Made, used again in production', baseCode: 'Pcs' },
  { value: 'Finished', label: 'Finished good', hint: 'Made and sold (mora mechanism)', baseCode: 'Pcs' },
  { value: 'Scrap', label: 'Scrap', hint: 'By-product, sold (brass chips)', baseCode: 'KG' },
  { value: 'Trading', label: 'Trading', hint: 'Bought and sold as is', baseCode: 'Pcs' },
  { value: 'Service', label: 'Service', hint: 'Sold, never stocked (polishing job work, labour)', baseCode: 'Pcs' },
];

export const productTypeLabel = (t: ProductType): string => PRODUCT_TYPES.find((x) => x.value === t)?.label ?? t;

/** api: Modules/Products/Import/ImportModels.cs. Exists: the SKU is already there, so the row is left alone. */
export type ImportRowStatus = 'Ready' | 'Exists' | 'Error';

export interface ImportRow {
  /** The row number on the Products sheet. */
  row: number;
  sku: string;
  name: string;
  type: string | null;
  category: string | null;
  family: string | null;
  baseUnit: string | null;
  /** "Pcs, Dozen, Box (12 Dozen)". */
  units: string;
  retailPrice: number | null;
  status: ImportRowStatus;
  errors: string[];
}

export interface ImportPreview {
  total: number;
  ready: number;
  existing: number;
  invalid: number;
  newCategories: string[];
  newFamilies: string[];
  /** Problems with the file itself: a missing column, a Units row of an unknown SKU. */
  fileErrors: string[];
  rows: ImportRow[];
}

export interface ImportResult {
  created: number;
  skipped: number;
  categoriesCreated: number;
  familiesCreated: number;
}

/** api: Modules/Products/Catalog/CatalogModels.cs. Path: "Finished goods › Mora mechanisms". */
/** The category tree's levels by depth: the top level is the department; everything deeper than a category is a sub category. */
export function categoryLevel(depth: number): 'Department' | 'Category' | 'Sub category' {
  return depth <= 0 ? 'Department' : depth === 1 ? 'Category' : 'Sub category';
}

/** How sales tax treats a product: zero-rated and exempt charge none. */
export type TaxCategory = 'Standard' | 'ZeroRated' | 'Exempt';
export const TAX_CATEGORIES: { value: TaxCategory; label: string; hint: string }[] = [
  { value: 'Standard', label: 'Standard', hint: 'Taxed at the company’s rate, or its own rate below.' },
  { value: 'ZeroRated', label: 'Zero-rated', hint: 'Taxable at 0% (exports and the like): no tax charged.' },
  { value: 'Exempt', label: 'Exempt', hint: 'Outside sales tax: no tax charged.' },
];

export interface ProductCategory {
  id: string;
  parentId: string | null;
  name: string;
  path: string;
  depth: number;
  sortOrder: number;
  isActive: boolean;
  productCount: number;
  /** Has sub-categories, families or products: cannot be deleted. */
  used: boolean;
}

export interface SaveCategory {
  parentId: string | null;
  name: string;
  sortOrder: number | null;
  isActive: boolean;
}

export interface ProductFamily {
  id: string;
  categoryId: string | null;
  categoryPath: string | null;
  name: string;
  description: string | null;
  isActive: boolean;
  productCount: number;
}

export interface SaveFamily {
  categoryId: string | null;
  name: string;
  description: string | null;
  isActive: boolean;
}

export interface ProductAttribute {
  name: string;
  value: string;
}

/** api: Modules/Products/Items/ProductModels.cs. */
/** A value of a variant attribute. Used: some variant has it (switch it off instead of removing it). */
export interface VariantValue {
  id: string;
  value: string;
  code: string;
  sortOrder: number;
  isActive: boolean;
  used: boolean;
}

/** Colour, Size, Finish… with its values (module 06, variants under one product). */
export interface VariantAttribute {
  id: string;
  name: string;
  sortOrder: number;
  isActive: boolean;
  productCount: number;
  values: VariantValue[];
}

export interface SaveVariantAttribute {
  name: string;
  sortOrder?: number | null;
  isActive: boolean;
  values: { id: string | null; value: string; code: string | null; isActive: boolean }[];
}

/** One value of a product's variant: "Colour = Red". */
export interface VariantValueRef {
  attributeId: string;
  attribute: string;
  valueId: string;
  value: string;
}

/** A variant of a product. The default variant carries the product's SKU and has no values. */
export interface ProductVariant {
  id: string;
  sku: string;
  isDefault: boolean;
  isActive: boolean;
  values: VariantValueRef[];
  /** "Red · 1/2""; null for the default variant. */
  name: string | null;
  /** Overrides; null = the product's. Prices are per base unit. */
  weightPerPieceG: number | null;
  costRate: number | null;
  retailPrice: number | null;
  wholesalePrice: number | null;
  dealerPrice: number | null;
  /** Stock or a document points at it: it keeps its values and can only be switched off. */
  used: boolean;
}

export interface SaveVariant {
  id: string | null;
  valueIds: string[];
  sku: string | null;
  isActive: boolean;
  weightPerPieceG: number | null;
  costRate: number | null;
  retailPrice: number | null;
  wholesalePrice: number | null;
  dealerPrice: number | null;
}

export interface SaveVariants {
  attributeIds: string[];
  variants: SaveVariant[];
}

export interface CombineProducts {
  attributeIds: string[];
  targetValueIds: string[];
  items: { productId: string; valueIds: string[] }[];
}

/** What a scanned or typed code points at. */
export interface ProductLookup {
  productId: string;
  productName: string;
  variantId: string;
  sku: string;
  variantName: string | null;
  isDefault: boolean;
  /** A pack's code (module 06b): the line takes this unit. */
  productUnitId?: string | null;
  unitCode?: string | null;
  /** Base units in one scan. */
  qty?: number;
}

export interface ProductListItem {
  id: string;
  sku: string;
  name: string;
  nameUr: string | null;
  type: ProductType;
  categoryId: string | null;
  categoryPath: string | null;
  familyId: string | null;
  familyName: string | null;
  baseUnitId: string;
  baseUnitCode: string;
  weightPerPieceG: number | null;
  /** "Pcs · Dozen · Gross · PKT500". */
  unitsText: string;
  /** The base unit's retail price. */
  retailPrice: number | null;
  isActive: boolean;
  branchIds: string[];
  /** Active colours / sizes; 0 = a plain product. */
  variantCount: number;
  brand: string | null;
  preferredVendorId: string | null;
  preferredVendorName: string | null;
  isBatchTracked: boolean;
  scanRequired: boolean;
  /** Active barcodes, so a scan in the search box finds the row. */
  barcodes: string[] | null;
  /** A picture is saved: `image(id)` reads it. */
  hasImage: boolean;
}

/**
 * A unit of the product. Definition: "1 Gross = 144 Pcs". FactorToBase: base units in one of it.
 * ByWeight: converts through the weight per piece. Prices: as set; null = base unit price × factor.
 */
export interface ProductUnit {
  id: string;
  kind: ProductUnitKind;
  unitId: string | null;
  code: string;
  unitName: string | null;
  group: UnitGroup;
  defQty: number | null;
  /** U:{unit id} or P:{packing name}. */
  defRef: string | null;
  definition: string;
  factorToBase: number;
  isBase: boolean;
  isOverride: boolean;
  byWeight: boolean;
  allowLineOverride: boolean;
  isPurchaseDefault: boolean;
  isSaleDefault: boolean;
  sortOrder: number;
  isActive: boolean;
  retail: number | null;
  wholesale: number | null;
  dealer: number | null;
}

export interface Product {
  id: string;
  sku: string;
  name: string;
  nameUr: string | null;
  type: ProductType;
  categoryId: string | null;
  categoryPath: string | null;
  familyId: string | null;
  familyName: string | null;
  baseUnitId: string;
  baseUnitCode: string;
  baseGroup: UnitGroup;
  weightPerPieceG: number | null;
  isBatchTracked: boolean;
  reorderLevel: number | null;
  /** Cost of one base unit, by hand until purchases keep it. A product with an active BOM costs what the BOM says. */
  costRate: number | null;
  /** Sales tax % of this product; null takes the company rate, 0 is exempt. */
  taxPercent: number | null;
  taxCategory: TaxCategory;
  /** The unit the minimum and reorder levels are entered in; null = the base unit. Levels are stored in the base unit. */
  levelUnitCode: string | null;
  notes: string | null;
  isActive: boolean;
  attributes: ProductAttribute[];
  branchIds: string[];
  units: ProductUnit[];
  /** Every product has its default variant; more come with colours and sizes. */
  variants: ProductVariant[];
  brand: string | null;
  hsCode: string | null;
  /** In the base unit: below it the stock is short. */
  minimumLevel: number | null;
  preferredVendorId: string | null;
  preferredVendorName: string | null;
  /** Document lines take it only by scanning its barcode. */
  scanRequired: boolean;
  /** A QR printed by the maker or vendor. */
  externalQr: string | null;
  hasImage: boolean;
  /** Vendor mode: bought from many vendors, each lot its own batch (batches and scanning on). */
  multiVendorBatch: boolean;
  /** The Measurement designer template its units came from; null = set by hand. */
  measureCombinationId: string | null;
}

/** A product picture as a data URL. */
export interface ProductImage {
  dataUrl: string;
  contentType: string;
  updatedAt: string;
}

export interface SaveProductUnit {
  kind: ProductUnitKind;
  unitId: string | null;
  packName: string | null;
  defQty: number | null;
  defRef: string | null;
  allowLineOverride: boolean;
  isActive: boolean;
  isPurchaseDefault: boolean;
  isSaleDefault: boolean;
  retail: number | null;
  wholesale: number | null;
  dealer: number | null;
}

export interface SaveProduct {
  sku: string;
  name: string;
  nameUr: string | null;
  type: ProductType;
  categoryId: string | null;
  familyId: string | null;
  baseUnitId: string;
  weightPerPieceG: number | null;
  isBatchTracked: boolean;
  reorderLevel: number | null;
  costRate: number | null;
  /** Sales tax % of this product; null takes the company rate, 0 is exempt. */
  taxPercent: number | null;
  taxCategory: TaxCategory;
  /** The unit the minimum and reorder levels are entered in; null = the base unit. Levels are stored in the base unit. */
  levelUnitCode: string | null;
  notes: string | null;
  isActive: boolean;
  attributes: ProductAttribute[];
  branchIds: string[];
  units: SaveProductUnit[];
  brand: string | null;
  hsCode: string | null;
  minimumLevel: number | null;
  preferredVendorId: string | null;
  scanRequired: boolean;
  externalQr: string | null;
  multiVendorBatch: boolean;
  measureCombinationId: string | null;
}

/** Semi-finished and finished products are made, so they have a bill of materials. */
export const isMade = (t: ProductType): boolean => t === 'SemiFinished' || t === 'Finished';

export type LabourRateType = 'PerPiece' | 'PerHour';
export type OverheadBasis = 'PerPiece' | 'PercentOfMaterial';

/** api: Modules/Products/Boms/BomModels.cs. */
export interface SaveBomLine {
  componentId: string;
  /** One of the component's units. */
  productUnitId: string;
  qty: number;
  scrapProductId: string | null;
  /** In the scrap product's base unit. */
  scrapQty: number | null;
}

export interface SaveBomLabour {
  operation: string;
  rateType: LabourRateType;
  rate: number;
  /** Per-hour rows: hours for the whole output. */
  hours: number | null;
}

export interface SaveBomOverhead {
  name: string;
  basis: OverheadBasis;
  value: number;
}

export interface SaveBom {
  /** In the product's base unit. */
  outputQty: number;
  notes: string | null;
  lines: SaveBomLine[];
  labour: SaveBomLabour[];
  overheads: SaveBomOverhead[];
  /** A new version becomes the one in use (the first always does). */
  activate?: boolean;
}

/** CostSource: 'bom' (its own active BOM), 'rate' (its cost rate) or 'none' (no cost, counted as 0). */
export interface BomLine {
  componentId: string;
  componentSku: string;
  componentName: string;
  productUnitId: string;
  unitCode: string;
  qty: number;
  factor: number;
  baseQty: number;
  baseUnitCode: string;
  unitCost: number | null;
  costSource: 'bom' | 'rate' | 'none';
  amount: number;
  scrapProductId: string | null;
  scrapName: string | null;
  scrapUnitCode: string | null;
  scrapQty: number | null;
  scrapRate: number | null;
  scrapValue: number;
}

export interface BomLabour extends SaveBomLabour {
  amount: number;
}

export interface BomOverhead extends SaveBomOverhead {
  amount: number;
}

/** Total = material + labour + overhead − scrap value; costPerUnit = total ÷ outputQty. Missing: what has no cost yet. */
export interface BomCost {
  material: number;
  labour: number;
  overhead: number;
  scrapValue: number;
  total: number;
  outputQty: number;
  costPerUnit: number;
  missing: string[];
}

/** A preview has an empty id and version 0. */
export interface Bom {
  id: string;
  productId: string;
  version: number;
  outputQty: number;
  baseUnitCode: string;
  isActive: boolean;
  notes: string | null;
  createdAt: string | null;
  updatedAt: string | null;
  lines: BomLine[];
  labour: BomLabour[];
  overheads: BomOverhead[];
  cost: BomCost;
}

export interface BomVersion {
  id: string;
  version: number;
  outputQty: number;
  baseUnitCode: string;
  isActive: boolean;
  lineCount: number;
  costPerUnit: number;
  missingCount: number;
  createdAt: string;
  updatedAt: string | null;
}

/**
 * Base units in one unit of `group` holding `groupFactor` of the group's smallest unit (same rule as the server's
 * ProductService.FactorToBase): same group = ratio; weight ↔ count through the weight per piece; otherwise null.
 */
export function factorToBase(group: UnitGroup, groupFactor: number, base: MeasureUnit, weightPerPieceG: number | null): number | null {
  const wpp = weightPerPieceG && weightPerPieceG > 0 ? weightPerPieceG : null;
  const smallest =
    group === base.group ? groupFactor
    : wpp && group === 'Weight' && base.group === 'Count' ? groupFactor / wpp
    : wpp && group === 'Count' && base.group === 'Weight' ? groupFactor * wpp
    : null;
  return smallest === null ? null : Math.round((smallest / base.baseFactor) * 1e10) / 1e10;
}

@Injectable({ providedIn: 'root' })
export class ProductsApi {
  private readonly http = inject(HttpClient);

  categories(): Observable<ProductCategory[]> {
    return this.http.get<ProductCategory[]>('/api/products/categories');
  }

  createCategory(body: SaveCategory): Observable<ProductCategory> {
    return this.http.post<ProductCategory>('/api/products/categories', body);
  }

  updateCategory(id: string, body: SaveCategory): Observable<ProductCategory> {
    return this.http.put<ProductCategory>(`/api/products/categories/${id}`, body);
  }

  deleteCategory(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/categories/${id}`);
  }

  families(): Observable<ProductFamily[]> {
    return this.http.get<ProductFamily[]>('/api/products/families');
  }

  createFamily(body: SaveFamily): Observable<ProductFamily> {
    return this.http.post<ProductFamily>('/api/products/families', body);
  }

  updateFamily(id: string, body: SaveFamily): Observable<ProductFamily> {
    return this.http.put<ProductFamily>(`/api/products/families/${id}`, body);
  }

  deleteFamily(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/families/${id}`);
  }

  variantAttributes(): Observable<VariantAttribute[]> {
    return this.http.get<VariantAttribute[]>('/api/products/variant-attributes');
  }

  createVariantAttribute(body: SaveVariantAttribute): Observable<VariantAttribute> {
    return this.http.post<VariantAttribute>('/api/products/variant-attributes', body);
  }

  updateVariantAttribute(id: string, body: SaveVariantAttribute): Observable<VariantAttribute> {
    return this.http.put<VariantAttribute>(`/api/products/variant-attributes/${id}`, body);
  }

  deleteVariantAttribute(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/variant-attributes/${id}`);
  }

  list(includeInactive = true): Observable<ProductListItem[]> {
    return this.http.get<ProductListItem[]>('/api/products', { params: new HttpParams().set('includeInactive', includeInactive) });
  }

  get(id: string): Observable<Product> {
    return this.http.get<Product>(`/api/products/${id}`);
  }

  saveVariants(id: string, body: SaveVariants): Observable<Product> {
    return this.http.put<Product>(`/api/products/${id}/variants`, body);
  }

  /** Other products become this one's colours / sizes, with their stock and documents (they are then deleted). */
  combine(id: string, body: CombineProducts): Observable<Product> {
    return this.http.post<Product>(`/api/products/${id}/combine`, body);
  }

  /** The product and variant an exact code (SKU) points at; 404 when none. */
  lookup(code: string): Observable<ProductLookup> {
    return this.http.get<ProductLookup>('/api/products/lookup', { params: { code } });
  }

  /** The product's picture, or null (204) when it has none. */
  image(id: string): Observable<ProductImage | null> {
    return this.http.get<ProductImage | null>(`/api/products/${id}/image`);
  }

  saveImage(id: string, file: File): Observable<ProductImage> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<ProductImage>(`/api/products/${id}/image`, form);
  }

  deleteImage(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/${id}/image`);
  }

  create(body: SaveProduct): Observable<Product> {
    return this.http.post<Product>('/api/products', body);
  }

  update(id: string, body: SaveProduct): Observable<Product> {
    return this.http.put<Product>(`/api/products/${id}`, body);
  }

  remove(id: string): Observable<void> {
    return this.http.delete<void>(`/api/products/${id}`);
  }

  boms(productId: string): Observable<BomVersion[]> {
    return this.http.get<BomVersion[]>(`/api/products/${productId}/boms`);
  }

  bom(productId: string, bomId: string): Observable<Bom> {
    return this.http.get<Bom>(`/api/products/${productId}/boms/${bomId}`);
  }

  /** The cost of a BOM being edited, not saved. */
  previewBom(productId: string, body: SaveBom): Observable<Bom> {
    return this.http.post<Bom>(`/api/products/${productId}/boms/preview`, body);
  }

  createBom(productId: string, body: SaveBom): Observable<Bom> {
    return this.http.post<Bom>(`/api/products/${productId}/boms`, body);
  }

  updateBom(productId: string, bomId: string, body: SaveBom): Observable<Bom> {
    return this.http.put<Bom>(`/api/products/${productId}/boms/${bomId}`, body);
  }

  activateBom(productId: string, bomId: string): Observable<Bom> {
    return this.http.post<Bom>(`/api/products/${productId}/boms/${bomId}/activate`, {});
  }

  removeBom(productId: string, bomId: string): Observable<void> {
    return this.http.delete<void>(`/api/products/${productId}/boms/${bomId}`);
  }

  /** The Excel template with the company's units, categories, families and branches on its Lists sheet. */
  importTemplate(): Observable<Blob> {
    return this.http.get('/api/products/import/template', { responseType: 'blob' });
  }

  /** Checks every row of the file; saves nothing. */
  previewImport(file: File): Observable<ImportPreview> {
    return this.http.post<ImportPreview>('/api/products/import/preview', fileForm(file));
  }

  /** Creates every new product of the file, or none while a row has a problem. */
  importProducts(file: File): Observable<ImportResult> {
    return this.http.post<ImportResult>('/api/products/import', fileForm(file));
  }
}

const fileForm = (file: File): FormData => {
  const form = new FormData();
  form.append('file', file, file.name);
  return form;
};
