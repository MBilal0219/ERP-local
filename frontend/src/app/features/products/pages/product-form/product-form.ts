import { NgTemplateOutlet } from '@angular/common';
import { afterRenderEffect, ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleAlert, lucideCircleCheck, lucideImagePlus, lucidePackagePlus, lucidePlus, lucidePrinter, lucideTrash2 } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import {
  BomVersion, factorToBase, isMade, PRODUCT_TYPES, Product, ProductCategory, ProductFamily, ProductsApi, ProductType, ProductUnitKind, SaveProduct,
  SaveProductUnit, TAX_CATEGORIES, TaxCategory,
} from '../../data-access/products.api';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import { formatQty, MeasureUnit, UNIT_GROUPS, UnitGroup, UnitsApi } from '../../data-access/units.api';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { ProductVariants } from './product-variants';
import { ProductBarcodes } from './product-barcodes';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { Party } from '../../../accounts/data-access/accounts.models';
import { today } from '../../../accounts/util/accounts.util';
import { SeriesApi } from '../../../company/series/data-access/series.api';
import { StockApi, Store } from '../../../stock/data-access/stock.api';
import { systemQr } from '../../data-access/product-qr';
import { MeasureCombination, MeasurementsApi, planFromTemplate } from '../../data-access/measurements.api';
import { FormDesign, FormFieldDirective } from '../../../../shared/form-design/form-design';
import { PRODUCT_FORM } from '../../data-access/product-form-fields';
import { DEFAULT_INVENTORY_SETTINGS, InventorySettings, InventorySettingsApi } from '../../data-access/inventory-settings.api';
import { ProductPrintService } from '../../data-access/product-print.service';

/** A row of the unit grid while editing. The base unit is not a row here: it is fixed at the top of the grid. */
interface DraftUnit {
  key: number;
  kind: ProductUnitKind;
  /** Standard rows. */
  unitId: string;
  /** Pack rows. */
  packName: string;
  /** Pack, or a standard row's own factor: "1 X = defQty × defRef". */
  defQty: number | null;
  /** U:{unit id} or P:{packing name}; '' = the master's factor. */
  defRef: string;
  allowLineOverride: boolean;
  isActive: boolean;
  retail: number | null;
  wholesale: number | null;
  dealer: number | null;
}

interface Prices {
  retail: number | null;
  wholesale: number | null;
  dealer: number | null;
}

/** What a row works out to: base units in one of it, or why it cannot convert. */
interface RowResult {
  code: string;
  group: UnitGroup | null;
  /** Group's smallest units in one of it (for packings defined by it). */
  groupFactor: number | null;
  factor: number | null;
  problem: string | null;
}

interface DraftAttribute {
  key: number;
  name: string;
  value: string;
}

/**
 * How the product is measured (eas-accounts' measurement modes, on this product's own units):
 * single: one unit, nothing to convert; dual: each line types count × size (20 than × 70 gaz = 1400 gaz), priced per base unit;
 * structured: fixed levels, each holding so many of the one below (1 carton = 12 box, 1 box = 10 pcs).
 * Not stored: it follows from the units (a dual packing → dual, any other unit → structured).
 */
export type MeasureMode = 'single' | 'dual' | 'structured';
const MEASURE_MODES: { id: MeasureMode; label: string; hint: string }[] = [
  { id: 'single', label: 'Single', hint: 'One unit: bought, kept and sold in it.' },
  { id: 'dual', label: 'Dual', hint: 'Each line types a count and a size, 20 than × 70 gaz = 1,400 gaz; stock and prices are per base unit.' },
  { id: 'structured', label: 'Structured', hint: 'Fixed levels, each holding so many of the one below: 1 carton = 12 box, 1 box = 10 pcs. An empty price is the base price × level.' },
];
export const modeOf = (rows: { kind: ProductUnitKind; allowLineOverride: boolean }[]): MeasureMode =>
  rows.some((r) => r.kind === 'Pack' && r.allowLineOverride) ? 'dual' : rows.length ? 'structured' : 'single';

let nextKey = 1;

const numOrNull = (v: number | string | null | undefined): number | null => (v === null || v === undefined || `${v}` === '' ? null : Number(v));

/** The form's cards in page order, for the section rail. Colours & sizes and barcodes exist once the product is saved. */
type SectionId = 'sec-basics' | 'sec-status' | 'sec-details' | 'sec-stock' | 'sec-cost' | 'sec-units' | 'sec-variants' | 'sec-barcodes' | 'sec-specs'
  | 'sec-media' | 'sec-opening';
/** The form controls each card holds; a card with a required field is "done" once they are all valid. */
const SECTION_CONTROLS: Partial<Record<SectionId, { controls: string[]; required: boolean }>> = {
  'sec-basics': { controls: ['name', 'nameUr', 'sku', 'type', 'brand', 'familyId', 'categoryId'], required: true },
  'sec-status': { controls: ['isActive', 'multiVendorBatch', 'isBatchTracked', 'scanRequired'], required: false },
  'sec-details': { controls: ['notes'], required: false },
  'sec-stock': { controls: ['baseUnitId', 'minimumLevel', 'reorderLevel', 'weightPerPieceG'], required: true },
  'sec-cost': { controls: ['costRate', 'taxPercent', 'taxCategory', 'hsCode'], required: false },
  'sec-media': { controls: ['externalQr'], required: false },
  'sec-opening': { controls: [], required: false },
};
const PRICE_LISTS = [
  { key: 'retail', label: 'Retail' },
  { key: 'wholesale', label: 'Wholesale' },
  { key: 'dealer', label: 'Dealer' },
] as const;

/**
 * /app/products/items/new and /app/products/items/:id (module 06). The product, its stock unit and weight per piece, its
 * variant attributes, and the unit grid (eas-accounts M172 item units): standard units with an optional own factor, the
 * product's packings, and a price per unit per price list. Factors are worked out here the way the server will fix them.
 */
interface OpeningRow {
  key: number;
  storeId: string;
  /** In the base unit. */
  qty: number | null;
  rate: number | null;
  batch: string;
  mfg: string | null;
  expiry: string | null;
  /** Than × gaz items: the thans' lengths as typed. */
  thans: string;
}

let openingKey = 1;
const newOpening = (storeId: string): OpeningRow =>
  ({ key: openingKey++, storeId, qty: null, rate: null, batch: '', mfg: null, expiry: null, thans: '' });

/** "70, 72.5 68" → [70, 72.5, 68]; anything not a positive number is left out. */
export function thanLengths(text: string): number[] {
  return text.split(/[\s,]+/).map(Number).filter((n) => Number.isFinite(n) && n > 0);
}

@Component({
  selector: 'app-product-form-page',
  imports: [FormFieldDirective, NgTemplateOutlet, RouterLink, AnimateIcon, ProductVariants, ProductBarcodes, NgScrollbar, HlmScrollAreaImports, AppDatePicker, EntitySelect, Barcode,
    ReactiveFormsModule, NgIcon, HlmButtonImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSkeletonImports,
    HlmSpinnerImports, HlmTableImports, HlmTextareaImports, HlmBadgeImports, HlmSwitchImports, HlmToggleGroupImports, HlmTabsImports, HlmEmptyImports, FormErrorAlert, FormSection, PageHeader,
  ],
  providers: [FormDesign, provideIcons({ lucideCircleAlert, lucideCircleCheck, lucideImagePlus, lucidePackagePlus, lucidePlus, lucidePrinter, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './product-form.html',
})
export class ProductFormPage {
  private readonly api = inject(ProductsApi);
  private readonly unitsApi = inject(UnitsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly accountsApi = inject(AccountsApi);
  private readonly seriesApi = inject(SeriesApi);
  private readonly stockApi = inject(StockApi);
  private readonly prints = inject(ProductPrintService);
  private readonly measurementsApi = inject(MeasurementsApi);
  private readonly inventoryApi = inject(InventorySettingsApi);
  private readonly design = inject(FormDesign);

  readonly id = input<string | undefined>(undefined);

  protected readonly types = PRODUCT_TYPES;
  protected readonly priceLists = PRICE_LISTS;
  protected readonly formatQty = formatQty;
  protected readonly branches = inject(BranchStore).branches;
  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);
  protected readonly canPrint = inject(PermissionService).can(Permissions.Barcodes.Print);
  protected readonly isNew = computed(() => !this.id());
  protected readonly product = signal<Product | null>(null);
  protected readonly loaded = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  protected readonly master = signal<MeasureUnit[]>([]);
  protected readonly categories = signal<ProductCategory[]>([]);
  /** The saved product's BOM versions (made products). */
  protected readonly boms = signal<BomVersion[]>([]);
  protected readonly activeBom = computed(() => this.boms().find((b) => b.isActive) ?? null);
  /** The BOM section shows for a saved semi-finished or finished product. */
  protected readonly showBom = computed(() => !!this.product() && isMade(this.product()!.type));
  protected readonly formatMoney = formatMoney;
  protected readonly families = signal<ProductFamily[]>([]);
  protected readonly vendors = signal<Party[]>([]);
  protected readonly vendorOptions = computed<EntityOption[]>(() =>
    this.vendors().filter((v) => v.isActive || v.id === this.value().preferredVendorId)
      .map((v) => ({ id: v.id, label: v.name, hint: [v.code, v.city].filter(Boolean).join(' · ') })));
  /** What an empty SKU becomes on save (not reserved). */
  protected readonly nextSku = signal<string | null>(null);
  protected readonly stores = signal<Store[]>([]);
  protected readonly openingDate = signal(today());
  /** Opening stock, one row per store or batch; posted as one opening document per store. */
  protected readonly openings = signal<OpeningRow[]>([newOpening('')]);
  /** Opening stock is opt-in: off, nothing is posted whatever its fields hold. */
  protected readonly openingOn = signal(false);
  /** The picture: saved (data URL), or picked for a new product and sent after it is created. */
  protected readonly image = signal<string | null>(null);
  private pickedImage: File | null = null;
  protected readonly imageBusy = signal(false);
  /** The system QR value: what a scan of the product's QR reads. */
  protected readonly qrValue = computed(() => {
    const p = this.product();
    return p ? systemQr(p) : null;
  });

  protected readonly form = new FormGroup({
    sku: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(40)] }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    nameUr: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    type: new FormControl<ProductType>('Finished', { nonNullable: true }),
    familyId: new FormControl('', { nonNullable: true }),
    categoryId: new FormControl('', { nonNullable: true }),
    baseUnitId: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    weightPerPieceG: new FormControl<number | null>(null, { validators: [Validators.min(0.0001)] }),
    reorderLevel: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    costRate: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    taxPercent: new FormControl<number | null>(null, { validators: [Validators.min(0), Validators.max(100)] }),
    taxCategory: new FormControl<TaxCategory>('Standard', { nonNullable: true }),
    isBatchTracked: new FormControl(false, { nonNullable: true }),
    notes: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(1000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    brand: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(80)] }),
    hsCode: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    minimumLevel: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    preferredVendorId: new FormControl('', { nonNullable: true }),
    scanRequired: new FormControl(false, { nonNullable: true }),
    multiVendorBatch: new FormControl(false, { nonNullable: true }),
    externalQr: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
  });

  protected readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });
  /** A service is never stocked: a new one gets no opening stock. */
  protected readonly canOpen = computed(() => this.isNew() && this.value().type !== 'Service');
  /** Every value, status and touched change of the form, so the section marks follow the fields. */
  private readonly formEvents = toSignal(this.form.events, { initialValue: null });
  /** Save was tried: unit rows with a problem now count as errors on the rail. */
  private readonly submitted = signal(false);

  protected readonly sections = computed<{ id: SectionId; label: string }[]>(() => [
    { id: 'sec-basics', label: 'Basics' },
    { id: 'sec-stock', label: 'Stock unit' },
    ...(this.canOpen() ? [{ id: 'sec-opening' as const, label: 'Opening stock' }] : []),
    { id: 'sec-units', label: 'Measurement & prices' },
    { id: 'sec-status', label: 'Vendor & tracking' },
    { id: 'sec-cost', label: 'Cost & tax' },
    { id: 'sec-media', label: this.inv().itemImageEnabled ? 'Picture & QR' : 'QR' },
    ...(this.product() && this.showVariants() ? [{ id: 'sec-variants' as const, label: 'Colours & sizes' }] : []),
    ...(this.product() && this.inv().alternateBarcodeEnabled ? [{ id: 'sec-barcodes' as const, label: 'Barcodes' }] : []),
    { id: 'sec-specs', label: 'Specifications' },
    { id: 'sec-details', label: 'Notes' },
  ]);
  /** The card in view (scroll spy). */
  protected readonly active = signal<SectionId>('sec-basics');
  /** A card jumped to wins over the cards above it while it stays in view. */
  private pinned: string | null = null;

  /** error: a field in it is wrong (once touched, or a unit row after a save was tried); done: its required fields are all valid. */
  protected readonly status = computed(() => {
    this.formEvents();
    this.value();
    const out: Partial<Record<SectionId, 'error' | 'done'>> = {};
    for (const [id, def] of Object.entries(SECTION_CONTROLS) as [SectionId, { controls: string[]; required: boolean }][]) {
      const controls = def.controls.map((name) => this.form.get(name)!);
      if (controls.some((c) => c.invalid && c.touched)) out[id] = 'error';
      else if (def.required && controls.every((c) => c.valid || c.disabled)) out[id] = 'done';
    }
    const unitProblem = this.rows().some((r) => this.results().get(r.key)?.problem);
    if (unitProblem && this.submitted()) out['sec-units'] = 'error';
    else if (!unitProblem && this.baseUnit()) out['sec-units'] = 'done';
    return out;
  });
  protected readonly errorCount = computed(() => Object.values(this.status()).filter((s) => s === 'error').length);

  protected readonly attributes = signal<DraftAttribute[]>([]);
  protected readonly branchIds = signal<ReadonlySet<string>>(new Set());
  protected readonly rows = signal<DraftUnit[]>([]);
  protected readonly basePrices = signal<Prices>({ retail: null, wholesale: null, dealer: null });
  /** Row key of the default purchase / sale unit; 0 = the base unit. */
  protected readonly purchaseKey = signal(0);
  protected readonly saleKey = signal(0);

  protected openingRowValue(o: OpeningRow): number | null {
    const rate = o.rate ?? numOrNull(this.value().costRate ?? null);
    return o.qty && rate ? Math.round(o.qty * rate * 100) / 100 : null;
  }
  protected readonly openingValue = computed(() => {
    const total = this.openings().reduce((s, o) => s + (this.openingRowValue(o) ?? 0), 0);
    return total ? Math.round(total * 100) / 100 : null;
  });

  protected patchOpening(key: number, change: Partial<OpeningRow>): void {
    this.openings.update((rows) => rows.map((o) => (o.key === key ? { ...o, ...change } : o)));
  }
  protected addOpening(): void {
    const last = this.openings().at(-1);
    this.openings.update((rows) => [...rows, newOpening(last?.storeId ?? this.stores()[0]?.id ?? '')]);
  }
  protected removeOpening(key: number): void {
    this.openings.update((rows) => rows.filter((o) => o.key !== key));
  }
  /** Than lengths, "70, 72.5, 68": their count, 0 when none. */
  protected thanCount(text: string): number {
    return thanLengths(text).length;
  }
  /** The thans make the quantity: their lengths added up. */
  protected setThans(key: number, text: string): void {
    const lengths = thanLengths(text);
    this.patchOpening(key, { thans: text, ...(lengths.length ? { qty: Math.round(lengths.reduce((a, b) => a + b, 0) * 1000) / 1000 } : {}) });
  }

  /** Minimum and reorder are typed in this unit ('' = base) and saved in the base unit. */
  protected readonly levelUnit = signal('');
  protected readonly levelUnits = computed(() => {
    const base = this.baseUnit();
    if (!base) return [];
    const out = [{ code: base.code, factor: 1 }];
    for (const r of this.results().values()) if (r.code && r.factor && !r.problem && !out.some((u) => u.code === r.code)) out.push({ code: r.code, factor: r.factor });
    return out;
  });
  private readonly levelFactor = computed(() => this.levelUnits().find((u) => u.code === this.levelUnit())?.factor ?? 1);
  protected readonly levelCode = computed(() => (this.levelUnit() && this.levelUnits().some((u) => u.code === this.levelUnit()) ? this.levelUnit() : this.baseUnit()?.code ?? 'base'));

  /** A new unit keeps the levels' meaning: 2 Carton of 12 becomes 24 Pcs. */
  protected setLevelUnit(code: string): void {
    const ratio = this.levelFactor() / (this.levelUnits().find((u) => u.code === code)?.factor ?? 1);
    for (const c of [this.form.controls.minimumLevel, this.form.controls.reorderLevel]) {
      const v = numOrNull(c.value);
      if (v !== null) c.setValue(Math.round(v * ratio * 1000) / 1000);
    }
    this.levelUnit.set(code === this.baseUnit()?.code ? '' : code);
    this.form.markAsDirty();
  }

  protected readonly taxCategories = TAX_CATEGORIES;
  protected readonly taxCategory = computed(() => TAX_CATEGORIES.find((c) => c.value === (this.value().taxCategory ?? 'Standard'))!);
  /** The tracking rules in force, for the card's chip. */
  protected readonly trackingChip = computed(() => {
    this.value();
    const v = this.form.getRawValue(); // raw: multi-vendor disables the batch and scan boxes, which value() leaves out
    return [v.multiVendorBatch && 'Multi-vendor', v.isBatchTracked && 'Batch', v.scanRequired && 'Scan'].filter(Boolean).join(' · ') || null;
  });

  protected readonly modes = MEASURE_MODES;
  protected readonly mode = signal<MeasureMode>('single');
  /** The Measurement designer's templates, and the one this product's units came from ('' = set by hand). */
  protected readonly templates = signal<MeasureCombination[]>([]);
  /** The company's Inventory control switches: which parts of this form show. */
  protected readonly inv = signal<InventorySettings>(DEFAULT_INVENTORY_SETTINGS);
  /** Off hides the card, unless this product already has colours or sizes. */
  /** Inventory control: a new batch of a batch-tracked item needs its expiry. */
  protected readonly expiryRequired = computed(() => this.inv().batchExpiryEnabled && this.inv().expiryRequired && !!this.value().isBatchTracked);
  protected readonly showVariants = computed(() => this.inv().variantsEnabled || (this.product()?.variants.length ?? 0) > 1);
  protected readonly templateId = signal('');
  protected readonly template = computed(() => this.templates().find((t) => t.id === this.templateId()) ?? null);
  protected readonly templateOptions = computed(() => this.templates().filter((t) => t.isActive || t.id === this.templateId()));
  protected readonly modeHint = computed(() => MEASURE_MODES.find((m) => m.id === this.mode())!.hint);

  /**
   * Department, category and sub category: the category tree's top level, the level under it, then anything deeper.
   * The product keeps the deepest one picked.
   */
  private readonly categoryPath = computed(() => {
    this.value();
    const byId = new Map(this.categories().map((c) => [c.id, c]));
    const path: string[] = [];
    for (let c = byId.get(this.form.controls.categoryId.value); c; c = c.parentId ? byId.get(c.parentId) : undefined) path.unshift(c.id);
    return path;
  });
  protected readonly departmentId = computed(() => this.categoryPath()[0] ?? '');
  protected readonly midCategoryId = computed(() => this.categoryPath()[1] ?? '');
  protected readonly subCategoryId = computed(() => (this.categoryPath().length > 2 ? this.form.controls.categoryId.value : ''));
  protected readonly departments = computed(() => this.categories().filter((c) => !c.parentId));
  protected readonly midCategories = computed(() => this.categories().filter((c) => c.parentId && c.parentId === this.departmentId()));
  protected readonly subCategories = computed(() => {
    const mid = this.midCategoryId();
    if (!mid) return [];
    const under = (id: string): boolean => {
      const c = this.categories().find((x) => x.id === id);
      return !!c?.parentId && (c.parentId === mid || under(c.parentId));
    };
    return this.categories().filter((c) => under(c.id)).map((c) => ({ id: c.id, label: this.labelUnder(c.id, mid) }));
  });

  /** The minimum level is the floor below the reorder level. */
  protected readonly minAboveReorder = computed(() => {
    const { minimumLevel: min, reorderLevel: reorder } = this.value();
    return min != null && reorder != null && `${min}` !== '' && `${reorder}` !== '' && Number(min) > Number(reorder);
  });

  protected readonly typeHint = computed(() => PRODUCT_TYPES.find((t) => t.value === this.value().type)?.hint ?? '');
  protected readonly baseUnit = computed(() => this.master().find((u) => u.id === this.value().baseUnitId) ?? null);
  private readonly wpp = computed(() => {
    const w = Number(this.value().weightPerPieceG);
    return w > 0 ? w : null;
  });

  /** Base unit choices: active units by group (the product's current base stays listed). */
  protected readonly baseOptions = computed(() => {
    const current = this.product()?.baseUnitId;
    const units = this.master().filter((u) => u.isActive || u.id === current);
    return UNIT_GROUPS.map((g) => ({ label: g.label, units: units.filter((u) => u.group === g.value) })).filter((g) => g.units.length);
  });

  /** Groups that convert to the base: its own, and weight ↔ count (through the weight per piece). */
  private readonly usableGroups = computed<UnitGroup[]>(() => {
    const base = this.baseUnit();
    if (!base) return [];
    return base.group === 'Weight' ? ['Weight', 'Count'] : base.group === 'Count' ? ['Count', 'Weight'] : [base.group];
  });

  /** Standard units a row may pick: usable groups, not the base, not taken by another row. */
  protected unitOptions(row: DraftUnit): MeasureUnit[] {
    const base = this.baseUnit();
    const taken = new Set(this.rows().filter((r) => r.kind === 'Standard' && r.key !== row.key).map((r) => r.unitId));
    return this.master().filter((u) => this.usableGroups().includes(u.group) && u.id !== base?.id && !taken.has(u.id) && (u.isActive || u.id === row.unitId));
  }

  /** Units a standard row's own factor may be given in: same group, not itself. */
  protected overrideOptions(row: DraftUnit): MeasureUnit[] {
    const unit = this.master().find((u) => u.id === row.unitId);
    return unit ? this.master().filter((u) => u.group === unit.group && u.id !== unit.id && u.isActive) : [];
  }

  protected canOverride(row: DraftUnit): boolean {
    return this.master().find((u) => u.id === row.unitId)?.allowItemOverride ?? false;
  }

  /** What a packing may be defined by: a unit of a usable group, or a packing listed above it. */
  protected packOptions(row: DraftUnit): { value: string; label: string }[] {
    const index = this.rows().findIndex((r) => r.key === row.key);
    const packs = this.rows().slice(0, index).filter((r) => r.kind === 'Pack' && r.packName.trim())
      .map((r) => ({ value: `P:${r.packName.trim()}`, label: `${r.packName.trim()} (packing)` }));
    const units = this.master().filter((u) => this.usableGroups().includes(u.group) && u.isActive).map((u) => ({ value: `U:${u.id}`, label: u.code }));
    return [...units, ...packs];
  }

  /** Each row worked out in list order (standard rows first, as the server does, so packings can use them). */
  protected readonly results = computed(() => {
    const base = this.baseUnit();
    const wpp = this.wpp();
    const out = new Map<number, RowResult>();
    if (!base) return out;
    const byId = new Map(this.master().map((u) => [u.id, u]));
    const own = new Map<string, number>([[base.id, base.baseFactor]]);
    const needsWeight = (g: UnitGroup) => !wpp && g !== base.group && this.usableGroups().includes(g);
    const finish = (code: string, group: UnitGroup, gf: number): RowResult => {
      const factor = factorToBase(group, gf, base, wpp);
      return { code, group, groupFactor: gf, factor,
        problem: factor !== null ? null : needsWeight(group) ? 'Enter the weight per piece' : `Cannot convert to ${base.code}` };
    };
    for (const r of this.rows().filter((x) => x.kind === 'Standard')) {
      const unit = byId.get(r.unitId);
      if (!unit) { out.set(r.key, { code: '', group: null, groupFactor: null, factor: null, problem: 'Choose a unit' }); continue; }
      let gf = unit.baseFactor;
      const by = r.defRef.startsWith('U:') ? byId.get(r.defRef.slice(2)) : undefined;
      if (by && Number(r.defQty) > 0) gf = Math.round(Number(r.defQty) * by.baseFactor * 1e10) / 1e10;
      own.set(unit.id, gf);
      out.set(r.key, finish(unit.code, unit.group, gf));
    }
    const packs = new Map<string, { group: UnitGroup; gf: number }>();
    for (const r of this.rows().filter((x) => x.kind === 'Pack')) {
      const name = r.packName.trim();
      const qty = Number(r.defQty);
      let ref: { group: UnitGroup; gf: number } | undefined;
      if (r.defRef.startsWith('U:')) {
        const u = byId.get(r.defRef.slice(2));
        if (u) ref = { group: u.group, gf: own.get(u.id) ?? u.baseFactor };
      } else if (r.defRef.startsWith('P:')) ref = packs.get(r.defRef.slice(2).toLowerCase());
      if (!name || !ref || !(qty > 0)) {
        out.set(r.key, { code: name, group: null, groupFactor: null, factor: null, problem: !name ? 'Name the packing' : 'Say what one holds' });
        continue;
      }
      const gf = Math.round(qty * ref.gf * 1e10) / 1e10;
      packs.set(name.toLowerCase(), { group: ref.group, gf });
      out.set(r.key, finish(name, ref.group, gf));
    }
    // One dual measurement per product (than + gaz): a second one would make the line's size ambiguous.
    const duals = this.rows().filter((x) => x.kind === 'Pack' && x.allowLineOverride && x.isActive);
    for (const extra of duals.slice(1)) {
      const r = out.get(extra.key);
      if (r && !r.problem) out.set(extra.key, { ...r, problem: 'Only one dual packing' });
    }
    return out;
  });

  /** The defaults' choices: the base unit and every named row. */
  protected readonly defaultOptions = computed(() => {
    const base = this.baseUnit();
    const results = this.results();
    return [
      ...(base ? [{ key: 0, label: `${base.code} (base unit)` }] : []),
      ...this.rows().filter((r) => r.isActive && results.get(r.key)?.code).map((r) => ({ key: r.key, label: results.get(r.key)!.code })),
    ];
  });

  constructor() {
    void this.design.load(PRODUCT_FORM.key);
    // Form Designer: required fields get the required rule; locked ones are filled when the product is made, then fixed.
    effect(() => {
      const all = this.design.all();
      const editing = !this.isNew();
      untracked(() => {
        for (const f of PRODUCT_FORM.fields) {
          const control = this.form.get(f.key);
          const s = all.get(f.key);
          if (!control) continue;
          if (f.canRequire) {
            if (s?.isRequired) control.addValidators(Validators.required);
            else control.removeValidators(Validators.required);
            control.updateValueAndValidity({ emitEvent: false });
          }
          if (f.canLock && editing && s?.isReadOnly && control.enabled) control.disable({ emitEvent: false });
        }
      });
    });
    // Scroll spy: the topmost card in the upper part of the page is the active one; re-observed when cards come or go.
    afterRenderEffect((onCleanup) => {
      const ids = this.sections().map((x) => x.id);
      const visible = new Set<string>();
      const observer = new IntersectionObserver((entries) => {
        for (const e of entries) {
          if (e.isIntersecting) visible.add(e.target.id);
          else visible.delete(e.target.id);
        }
        if (this.pinned && !visible.has(this.pinned)) this.pinned = null;
        const current = this.pinned ?? ids.find((id) => visible.has(id));
        if (current) this.active.set(current as SectionId);
      }, { rootMargin: '-96px 0px -55% 0px' });
      for (const id of ids) {
        const el = document.getElementById(id);
        if (el) observer.observe(el);
      }
      onCleanup(() => observer.disconnect());
    });

    void this.loadLookups();
    effect(() => {
      const id = this.id();
      untracked(() => (id ? void this.load(id) : this.loaded.set(true)));
    });
    // A family with a category gives its variants that category.
    this.form.controls.familyId.valueChanges.subscribe((familyId) => this.applyFamily(familyId));
    // A new product starts in the unit its type is usually kept in (KG for raw material and scrap, Pcs otherwise).
    this.form.controls.type.valueChanges.subscribe((type) => {
      if (!this.isNew() || this.form.controls.baseUnitId.dirty) return;
      this.setBaseByCode(PRODUCT_TYPES.find((t) => t.value === type)?.baseCode);
    });
    // Multi-vendor batch: each vendor's lot is its own batch and is scanned (eas-accounts vendor mode).
    this.form.controls.multiVendorBatch.valueChanges.subscribe((multi) => this.applyVendorMode(multi));
    if (!this.canManage()) this.form.disable();
  }

  private applyVendorMode(multi: boolean): void {
    const { isBatchTracked, scanRequired } = this.form.controls;
    if (multi) {
      isBatchTracked.setValue(true);
      scanRequired.setValue(true);
      isBatchTracked.disable({ emitEvent: false });
      scanRequired.disable({ emitEvent: false });
    } else if (this.canManage()) {
      isBatchTracked.enable({ emitEvent: false });
      scanRequired.enable({ emitEvent: false });
    }
  }

  /** A dual (than + gaz) product kept as suits too: a "Suit" packing of so many base units, on the same product (no extra variants). */
  protected readonly hasDual = computed(() => this.rows().some((r) => r.kind === 'Pack' && r.allowLineOverride && r.isActive));
  /** A new mode reshapes the units: single drops them (asked first), dual adds its count packing, structured makes packings fixed. */
  protected async setMode(next: MeasureMode): Promise<void> {
    const current = this.mode();
    if (next === current) return;
    this.mode.set(next);
    const base = this.baseUnit();
    if (next === 'single') {
      const n = this.rows().length;
      if (n && !(await this.confirm.ask({ title: 'Make it a single unit?', description: `The ${n} other unit${n === 1 ? '' : 's'} and their prices are removed.`, confirmLabel: 'Remove them', destructive: true }))) {
        queueMicrotask(() => this.mode.set(current)); // the tabs moved already: move them back
        return;
      }
      this.rows.set([]);
      this.purchaseKey.set(0);
      this.saleKey.set(0);
    } else if (next === 'dual') {
      const firstPack = this.rows().find((r) => r.kind === 'Pack' && r.packName.trim().toLowerCase() !== 'suit');
      if (this.hasDual()) return;
      if (firstPack) this.patch(firstPack.key, { allowLineOverride: true, isActive: true }); // back from structured: its first level counts the lines again
      else if (base) {
        this.rows.update((rows) => [{
          key: nextKey++, kind: 'Pack', unitId: '', packName: 'THAN', defQty: null, defRef: `U:${base.id}`,
          allowLineOverride: true, isActive: true, retail: null, wholesale: null, dealer: null,
        }, ...rows]);
      }
    } else {
      this.rows.update((rows) => rows.map((r) => (r.allowLineOverride ? { ...r, allowLineOverride: false } : r)));
      if (!this.rows().length) this.addUnit('Pack');
    }
  }

  /** Picked from the Measurement designer: asked first when units are already set, then the base unit and rows follow the template. */
  protected async pickTemplate(id: string): Promise<void> {
    const current = this.templateId();
    if (id === current) return;
    this.templateId.set(id);
    const t = this.templates().find((x) => x.id === id);
    if (!t) return; // back to "set by hand": the rows stay as they are
    const n = this.rows().length;
    if (n && !(await this.confirm.ask({ title: `Use ${t.name}?`, description: `The ${n} unit${n === 1 ? '' : 's'} set now are replaced by ${t.summary}.`, confirmLabel: 'Use it' }))) {
      queueMicrotask(() => this.templateId.set(current));
      return;
    }
    this.applyTemplate(t);
  }

  private applyTemplate(t: MeasureCombination): void {
    const plan = planFromTemplate(t);
    this.templateId.set(t.id);
    if (plan.baseUnitId && plan.baseUnitId !== this.form.controls.baseUnitId.value) {
      this.form.controls.baseUnitId.setValue(plan.baseUnitId);
      this.form.controls.baseUnitId.markAsDirty();
    }
    const rows: DraftUnit[] = plan.rows.map((r) => ({
      key: nextKey++, kind: r.kind, unitId: r.unitId, packName: r.packName, defQty: r.defQty, defRef: r.defRef,
      allowLineOverride: r.allowLineOverride, isActive: r.isActive, retail: null, wholesale: null, dealer: null,
    }));
    this.rows.set(rows);
    const rate = plan.rows.findIndex((r) => r.isRateUnit);
    const key = !plan.baseIsRate && rate >= 0 ? rows[rate].key : 0;
    this.purchaseKey.set(key);
    this.saleKey.set(key);
    this.mode.set(t.mode === 'Single' ? 'single' : t.mode === 'Dual' ? 'dual' : 'structured');
  }

  /** A sub category's name under its category: "Heavy › Brass". */
  private labelUnder(id: string, top: string): string {
    const byId = new Map(this.categories().map((c) => [c.id, c]));
    const names: string[] = [];
    for (let c = byId.get(id); c && c.id !== top; c = c.parentId ? byId.get(c.parentId) : undefined) names.unshift(c.name);
    return names.join(' › ');
  }

  /** Each level falls back to the one above when cleared. */
  protected setCategoryLevel(level: 0 | 1 | 2, id: string): void {
    const fallback = level === 0 ? '' : level === 1 ? this.departmentId() : this.midCategoryId();
    this.form.controls.categoryId.setValue(id || fallback);
    this.form.controls.categoryId.markAsDirty();
  }

  protected readonly hasSuit = computed(() => this.rows().some((r) => r.kind === 'Pack' && r.packName.trim().toLowerCase() === 'suit'));

  protected addSuit(): void {
    const base = this.baseUnit();
    if (!base) return;
    this.rows.update((rows) => [...rows, {
      key: nextKey++, kind: 'Pack', unitId: '', packName: 'Suit', defQty: null, defRef: `U:${base.id}`,
      allowLineOverride: false, isActive: true, retail: null, wholesale: null, dealer: null,
    }]);
  }

  // ------------------------------------------------------------------ grid editing

  protected addUnit(kind: ProductUnitKind): void {
    const base = this.baseUnit();
    this.rows.update((rows) => [...rows, {
      key: nextKey++, kind, unitId: '', packName: '', defQty: null, defRef: kind === 'Pack' && base ? `U:${base.id}` : '',
      allowLineOverride: false, isActive: true, retail: null, wholesale: null, dealer: null,
    }]);
  }

  protected patch(key: number, change: Partial<DraftUnit>): void {
    this.rows.update((rows) => rows.map((r) => (r.key === key ? { ...r, ...change } : r)));
  }

  protected removeRow(key: number): void {
    this.rows.update((rows) => rows.filter((r) => r.key !== key));
    if (this.purchaseKey() === key) this.purchaseKey.set(0);
    if (this.saleKey() === key) this.saleKey.set(0);
  }

  protected setPrice(key: number, list: keyof Prices, value: number | null): void {
    this.patch(key, { [list]: value });
  }

  protected setBasePrice(list: keyof Prices, value: number | null): void {
    this.basePrices.update((p) => ({ ...p, [list]: value }));
  }

  /** The price a row falls back to when none is set: the base price × factor. */
  protected fallback(row: DraftUnit, list: keyof Prices): string {
    const base = this.basePrices()[list];
    const factor = this.results().get(row.key)?.factor;
    return base !== null && factor ? formatQty(Math.round(base * factor * 100) / 100) : '';
  }

  protected price(row: DraftUnit | Prices, list: keyof Prices): number | null {
    return row[list];
  }

  protected num(event: Event): number | null {
    const raw = (event.target as HTMLInputElement).value;
    return raw === '' ? null : Number(raw);
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected addAttribute(): void {
    this.attributes.update((a) => [...a, { key: nextKey++, name: '', value: '' }]);
  }

  protected patchAttribute(key: number, change: Partial<DraftAttribute>): void {
    this.attributes.update((a) => a.map((x) => (x.key === key ? { ...x, ...change } : x)));
  }

  protected removeAttribute(key: number): void {
    this.attributes.update((a) => a.filter((x) => x.key !== key));
  }

  protected toggleBranch(id: string, checked: boolean): void {
    this.branchIds.update((set) => {
      const next = new Set(set);
      if (checked) next.add(id);
      else next.delete(id);
      return next;
    });
  }

  /** A new base unit: a row that used it becomes the base (its prices kept); rows that no longer convert show why. */
  protected baseChanged(): void {
    const baseId = this.form.controls.baseUnitId.value;
    const row = this.rows().find((r) => r.kind === 'Standard' && r.unitId === baseId);
    if (!row) return;
    this.basePrices.set({ retail: row.retail, wholesale: row.wholesale, dealer: row.dealer });
    this.removeRow(row.key);
  }

  // ------------------------------------------------------------------ save

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    this.submitted.set(true);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      toast.error('Some fields need a fix before saving');
      return this.jumpToFirstError();
    }
    if (this.minAboveReorder()) {
      toast.error('The minimum level cannot be above the reorder level');
      return this.jump('sec-stock');
    }
    if (this.canOpen() && this.openingOn()) {
      const filled = this.openings().filter((o) => o.qty);
      if (filled.some((o) => !o.storeId)) return void (toast.error('Choose the store of each opening stock row'), this.jump('sec-opening'));
      if (filled.some((o) => (o.qty ?? 0) < 0 || (o.rate ?? 0) < 0)) return void (toast.error('Opening quantity and rate cannot be below 0'), this.jump('sec-opening'));
      if (this.expiryRequired() && filled.some((o) => !o.expiry)) return void (toast.error('Enter the batch expiry of the opening stock'), this.jump('sec-opening'));
    }
    const bad = this.rows().find((r) => this.results().get(r.key)?.problem);
    if (bad) {
      const r = this.results().get(bad.key)!;
      this.jump('sec-units');
      return this.error.set(`${r.code || 'A unit row'}: ${r.problem!.toLowerCase()}.`);
    }
    const v = this.form.getRawValue();
    const base: SaveProductUnit = {
      kind: 'Standard', unitId: v.baseUnitId, packName: null, defQty: null, defRef: null, allowLineOverride: false, isActive: true,
      isPurchaseDefault: this.purchaseKey() === 0, isSaleDefault: this.saleKey() === 0, ...this.basePrices(),
    };
    const units: SaveProductUnit[] = [base, ...this.rows().map((r) => ({
      kind: r.kind, unitId: r.kind === 'Standard' ? r.unitId : null, packName: r.kind === 'Pack' ? r.packName.trim() : null,
      defQty: r.defRef && Number(r.defQty) > 0 ? Number(r.defQty) : null, defRef: r.defRef && Number(r.defQty) > 0 ? r.defRef : null,
      allowLineOverride: r.kind === 'Pack' && r.allowLineOverride, isActive: r.isActive,
      isPurchaseDefault: this.purchaseKey() === r.key, isSaleDefault: this.saleKey() === r.key,
      retail: r.retail, wholesale: r.wholesale, dealer: r.dealer,
    }))];
    const clean = (s: string) => s.trim() || null;
    const factor = this.levelFactor();
    const toBase = (n: number | null) => (n === null ? null : Math.round(n * factor * 1000) / 1000);
    const body: SaveProduct = {
      sku: v.sku.trim(), name: v.name.trim(), nameUr: clean(v.nameUr), type: v.type, categoryId: v.categoryId || null, familyId: v.familyId || null,
      baseUnitId: v.baseUnitId, weightPerPieceG: this.wpp(), isBatchTracked: v.isBatchTracked,
      reorderLevel: toBase(numOrNull(v.reorderLevel)), levelUnitCode: this.levelUnit() || null,
      costRate: v.costRate === null || `${v.costRate}` === '' ? null : Number(v.costRate),
      taxPercent: v.taxCategory !== 'Standard' || v.taxPercent === null || `${v.taxPercent}` === '' ? null : Number(v.taxPercent), taxCategory: v.taxCategory, notes: clean(v.notes), isActive: v.isActive,
      attributes: this.attributes().filter((a) => a.name.trim() || a.value.trim()).map((a) => ({ name: a.name.trim(), value: a.value.trim() })),
      branchIds: [...this.branchIds()], units,
      brand: clean(v.brand), hsCode: clean(v.hsCode), minimumLevel: toBase(numOrNull(v.minimumLevel)), preferredVendorId: v.preferredVendorId || null,
      scanRequired: v.scanRequired, externalQr: clean(v.externalQr), multiVendorBatch: v.multiVendorBatch,
      measureCombinationId: this.templateId() || null,
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.id();
      const saved = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(`${saved.name} saved`, { description: id ? undefined : `SKU ${saved.sku}` });
      if (id) this.fill(saved);
      else {
        await this.afterCreate(saved, v);
        await this.router.navigate(['/app/products/items', saved.id], { replaceUrl: true });
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  /** A new product's picture and opening stock go in after it exists; either failing leaves the product saved. */
  private async afterCreate(saved: Product, v: ReturnType<typeof this.form.getRawValue>): Promise<void> {
    if (this.pickedImage) {
      try {
        await firstValueFrom(this.api.saveImage(saved.id, this.pickedImage));
      } catch (error) {
        toast.error('The product is saved, but its picture was not', { description: problemMessage(error) });
      }
    }
    const base = saved.units.find((u) => u.isBase);
    const rows = this.openings().filter((o) => o.qty && o.storeId);
    if (!this.canOpen() || !this.openingOn() || !rows.length || !base) return;
    // One opening document per store, each row a line (its own batch).
    for (const storeId of [...new Set(rows.map((o) => o.storeId))]) {
      const lines = rows.filter((o) => o.storeId === storeId);
      const qty = lines.reduce((s, o) => s + (o.qty ?? 0), 0);
      const store = this.stores().find((s) => s.id === storeId)?.name ?? 'the store';
      try {
        const doc = await firstValueFrom(this.stockApi.postOpening({
          storeId, date: this.openingDate(), notes: null,
          lines: lines.map((o) => ({
            productId: saved.id, productUnitId: base.id, qty: o.qty!, rate: o.rate ?? numOrNull(v.costRate) ?? 0,
            batchNo: o.batch.trim() || null, expiry: o.expiry || null, mfgDate: o.mfg || null,
            notes: thanLengths(o.thans).length ? `${thanLengths(o.thans).length} than: ${thanLengths(o.thans).join(', ')}` : null,
          })),
        }));
        toast.success(`Opening stock ${formatQty(qty)} ${base.code} posted in ${store}`, { description: doc.docNo });
      } catch (error) {
        toast.error(`The product is saved, but its opening stock in ${store} was not`, { description: `${problemMessage(error)} Post it from Stock › Opening stock.` });
      }
    }
  }

  /** Zero-rated and exempt charge no tax: the own rate goes. */
  protected setTaxCategory(value: unknown): void {
    const found = TAX_CATEGORIES.find((c) => c.value === value);
    if (!found) return;
    this.form.controls.taxCategory.setValue(found.value);
    this.form.controls.taxCategory.markAsDirty();
    if (found.value !== 'Standard') this.form.controls.taxPercent.setValue(null);
  }

  protected async pickImage(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    if (file.size > 512 * 1024) return void toast.error('The picture is at most 512 KB');
    const id = this.id();
    if (!id) {
      this.pickedImage = file;
      this.image.set(URL.createObjectURL(file));
      return;
    }
    this.imageBusy.set(true);
    try {
      this.image.set((await firstValueFrom(this.api.saveImage(id, file))).dataUrl);
      toast.success('Picture saved');
    } catch (error) {
      toast.error('Could not save the picture', { description: problemMessage(error) });
    } finally {
      this.imageBusy.set(false);
    }
  }

  protected async removeImage(): Promise<void> {
    const id = this.id();
    if (!id) {
      this.pickedImage = null;
      return this.image.set(null);
    }
    this.imageBusy.set(true);
    try {
      await firstValueFrom(this.api.deleteImage(id));
      this.image.set(null);
      toast.success('Picture removed');
    } catch (error) {
      toast.error('Could not remove the picture', { description: problemMessage(error) });
    } finally {
      this.imageBusy.set(false);
    }
  }

  protected printInfo(): Promise<void> {
    return this.prints.printProfile(this.id()!);
  }

  protected printQr(): Promise<void> {
    return this.prints.printQr(this.id()!);
  }

  protected async remove(): Promise<void> {
    const p = this.product();
    if (!p) return;
    const deleted = await this.confirm.remove({
      what: `"${p.name}"`,
      description: 'Its units, packings and prices are deleted with it.',
      request: () => this.api.remove(p.id),
      success: `${p.name} deleted`,
    });
    if (deleted) await this.back();
  }

  /** Scrolls a card into view (instantly when the user asks for less motion) and moves focus to it for keyboard and screen reader users. */
  protected jump(id: string): void {
    const el = document.getElementById(id);
    if (!el) return;
    this.pinned = id;
    this.active.set(id as SectionId);
    const reduce = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    el.scrollIntoView({ behavior: reduce ? 'auto' : 'smooth', block: 'start' });
    el.focus({ preventScroll: true });
  }

  protected jumpToFirstError(): void {
    const first = this.sections().find((s) => this.status()[s.id] === 'error');
    if (first) this.jump(first.id);
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/products/items']);
  }

  protected openBom(): Promise<boolean> {
    return this.router.navigate(['/app/products/items', this.id(), 'bom']);
  }

  // ------------------------------------------------------------------ loading

  private async loadLookups(): Promise<void> {
    try {
      const [units, categories, families] = await Promise.all([
        firstValueFrom(this.unitsApi.list()), firstValueFrom(this.api.categories()), firstValueFrom(this.api.families()),
      ]);
      this.master.set(units);
      this.categories.set(categories);
      this.families.set(families);
      void this.loadOptional();
      if (this.isNew() && !this.form.controls.baseUnitId.value) this.setBaseByCode(PRODUCT_TYPES.find((t) => t.value === this.form.controls.type.value)?.baseCode);
      this.applyFamily(this.form.controls.familyId.value);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Lookups the user may not have rights to (vendors, stores, numbering): the form works without them. */
  private async loadOptional(): Promise<void> {
    const quiet = <T>(o: import('rxjs').Observable<T>, fallback: T) => firstValueFrom(o).catch(() => fallback);
    const [vendors, stores, next, templates, inv] = await Promise.all([
      quiet(this.accountsApi.parties('Vendor'), [] as Party[]),
      this.isNew() ? quiet(this.stockApi.stores(), [] as Store[]) : Promise.resolve([] as Store[]),
      this.isNew() ? quiet(this.seriesApi.next('ITM'), null) : Promise.resolve(null),
      quiet(this.measurementsApi.list(), [] as MeasureCombination[]),
      quiet(this.inventoryApi.get(), DEFAULT_INVENTORY_SETTINGS),
    ]);
    this.inv.set(inv);
    if (!inv.batchExpiryEnabled) this.openings.update((rows) => rows.map((o) => ({ ...o, mfg: null, expiry: null })));
    this.templates.set(templates);
    // A new product starts with the default template, unless units were already set by hand.
    const preset = templates.find((t) => t.isDefault && t.isActive);
    if (this.isNew() && preset && !this.templateId() && !this.rows().length) this.applyTemplate(preset);
    this.vendors.set(vendors);
    this.stores.set(stores.filter((s) => s.isActive));
    this.nextSku.set(next?.text ?? null);
    const first = this.stores()[0]?.id ?? '';
    this.openings.update((rows) => rows.map((o) => (o.storeId ? o : { ...o, storeId: first })));
  }

  private async load(id: string): Promise<void> {
    this.loaded.set(false);
    try {
      const product = await firstValueFrom(this.api.get(id));
      this.fill(product);
      this.image.set(product.hasImage ? ((await firstValueFrom(this.api.image(id)))?.dataUrl ?? null) : null);
      this.boms.set(isMade(product.type) ? await firstValueFrom(this.api.boms(id)) : []);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loaded.set(true);
    }
  }

  /** The variants section saved: only the product's variants changed, so the rest of the form keeps what is typed. */
  protected variantsSaved(p: Product): void {
    this.product.set(p);
  }

  private fill(p: Product): void {
    this.product.set(p);
    const levelFactor = (p.levelUnitCode && p.units.find((u) => u.code === p.levelUnitCode)?.factorToBase) || 1;
    const inLevelUnit = (n: number | null) => (n === null ? null : Math.round((n / levelFactor) * 1000) / 1000);
    this.levelUnit.set(p.units.some((u) => u.code === p.levelUnitCode && !u.isBase) ? p.levelUnitCode! : '');
    this.form.reset({
      sku: p.sku, name: p.name, nameUr: p.nameUr ?? '', type: p.type, familyId: p.familyId ?? '', categoryId: p.categoryId ?? '', baseUnitId: p.baseUnitId,
      weightPerPieceG: p.weightPerPieceG, reorderLevel: inLevelUnit(p.reorderLevel), costRate: p.costRate, taxPercent: p.taxCategory === 'Standard' ? (p.taxPercent ?? null) : null, taxCategory: p.taxCategory ?? 'Standard', isBatchTracked: p.isBatchTracked, notes: p.notes ?? '', isActive: p.isActive,
      brand: p.brand ?? '', hsCode: p.hsCode ?? '', minimumLevel: inLevelUnit(p.minimumLevel ?? null), preferredVendorId: p.preferredVendorId ?? '',
      scanRequired: p.scanRequired, externalQr: p.externalQr ?? '', multiVendorBatch: p.multiVendorBatch,
    });
    this.applyVendorMode(p.multiVendorBatch);
    this.applyFamily(p.familyId ?? '');
    this.attributes.set(p.attributes.map((a) => ({ key: nextKey++, name: a.name, value: a.value })));
    this.branchIds.set(new Set(p.branchIds));
    const base = p.units.find((u) => u.isBase);
    this.basePrices.set({ retail: base?.retail ?? null, wholesale: base?.wholesale ?? null, dealer: base?.dealer ?? null });
    const rows: DraftUnit[] = p.units.filter((u) => !u.isBase).map((u) => ({
      key: nextKey++, kind: u.kind, unitId: u.unitId ?? '', packName: u.kind === 'Pack' ? u.code : '', defQty: u.defQty, defRef: u.defRef ?? '',
      allowLineOverride: u.kind === 'Pack' && u.allowLineOverride, isActive: u.isActive, retail: u.retail, wholesale: u.wholesale, dealer: u.dealer,
    }));
    this.rows.set(rows);
    this.mode.set(modeOf(rows));
    this.templateId.set(p.measureCombinationId ?? '');
    const keyOf = (pick: (u: Product['units'][number]) => boolean) => {
      const index = p.units.filter((u) => !u.isBase).findIndex(pick);
      return index < 0 ? 0 : rows[index].key;
    };
    this.purchaseKey.set(keyOf((u) => u.isPurchaseDefault));
    this.saleKey.set(keyOf((u) => u.isSaleDefault));
    if (!this.canManage()) this.form.disable();
  }

  private applyFamily(familyId: string): void {
    const family = this.families().find((f) => f.id === familyId);
    const category = this.form.controls.categoryId;
    if (family?.categoryId) {
      category.setValue(family.categoryId);
      category.disable({ emitEvent: false });
    } else if (this.canManage()) category.enable({ emitEvent: false });
  }

  private setBaseByCode(code: string | undefined): void {
    const unit = this.master().find((u) => u.code === code);
    if (unit) {
      this.form.controls.baseUnitId.setValue(unit.id);
      this.baseChanged();
    }
  }
}
