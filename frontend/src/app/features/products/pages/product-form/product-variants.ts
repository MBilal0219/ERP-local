import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { CombineProducts } from './combine-products';
import { Product, ProductsApi, SaveVariant, VariantAttribute, VariantValue } from '../../data-access/products.api';

export const MAX_VARIANT_ATTRIBUTES = 3;
export const MAX_VARIANTS = 500;

/** One colour × size row being edited. Active off on a new row = it is not created. */
export interface DraftVariant {
  /** The value ids, in attribute order, joined by '|'. */
  key: string;
  id: string | null;
  valueIds: string[];
  name: string;
  codes: string;
  sku: string;
  isActive: boolean;
  weightPerPieceG: number | null;
  costRate: number | null;
  retailPrice: number | null;
  wholesalePrice: number | null;
  dealerPrice: number | null;
  used: boolean;
}

type Override = 'weightPerPieceG' | 'costRate' | 'retailPrice' | 'wholesalePrice' | 'dealerPrice';

/** Every combination of the chosen values, one value per attribute, in attribute order. */
export function combinations(groups: VariantValue[][]): VariantValue[][] {
  if (groups.length === 0 || groups.some((g) => g.length === 0)) return [];
  return groups.reduce<VariantValue[][]>((acc, group) => acc.flatMap((combo) => group.map((v) => [...combo, v])), [[]]);
}

/**
 * Colours and sizes of a saved product (module 06, variants under one product): pick up to three attributes and their
 * values, then each combination is a variant with its own SKU and, when they differ, its own weight, cost and prices.
 * Saved on its own (PUT api/products/{id}/variants); the parent refills from the product it returns.
 */
@Component({
  selector: 'app-product-variants',
  imports: [
    RouterLink, NgScrollbar, HlmScrollAreaImports, HlmBadgeImports, HlmButtonImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports,
    HlmSpinnerImports, HlmTableImports, HlmToggleGroupImports, CombineProducts, FormErrorAlert, FormSection,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './product-variants.html',
})
export class ProductVariants {
  private readonly api = inject(ProductsApi);

  readonly product = input.required<Product>();
  readonly canManage = input(false);
  readonly saved = output<Product>();

  protected readonly maxAttributes = MAX_VARIANT_ATTRIBUTES;
  protected readonly masters = signal<VariantAttribute[]>([]);
  protected readonly attributeIds = signal<string[]>([]);
  /** Chosen value ids per attribute id. */
  protected readonly valueIds = signal<Record<string, string[]>>({});
  /** Typed fields per combination key, kept while values are toggled. */
  private readonly edits = signal<Record<string, Partial<DraftVariant>>>({});
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly dirty = signal(false);
  protected readonly combining = signal(false);
  /** A product without colours or sizes can take in the one-product-per-colour products of its family. */
  protected readonly canCombine = computed(() => this.canManage() && this.existing().length === 0 && this.masters().length > 0);

  /** Masters a product may use: active ones, plus any it already uses. */
  protected readonly attributeOptions = computed(() => {
    const chosen = new Set(this.attributeIds());
    return this.masters().filter((a) => a.isActive || chosen.has(a.id));
  });

  protected readonly chosenAttributes = computed(() => {
    const byId = new Map(this.masters().map((a) => [a.id, a]));
    return this.attributeIds().map((id) => byId.get(id)).filter((a): a is VariantAttribute => !!a);
  });

  private readonly existing = computed(() => this.product().variants.filter((v) => !v.isDefault));
  /** A used variant keeps its values: its attributes and values cannot be unticked. */
  protected readonly lockedValues = computed(() => new Set(this.existing().filter((v) => v.used).flatMap((v) => v.values.map((x) => x.valueId))));
  protected readonly attributesLocked = computed(() => this.existing().some((v) => v.used));

  protected readonly rows = computed<DraftVariant[]>(() => {
    const attributes = this.chosenAttributes();
    const chosen = this.valueIds();
    const groups = attributes.map((a) => a.values.filter((v) => (chosen[a.id] ?? []).includes(v.id)));
    const byKey = new Map(this.existing().map((v) => [this.keyOf(v.values.map((x) => x.valueId)), v]));
    const edits = this.edits();
    const sku = this.product().sku;
    return combinations(groups).map((combo) => {
      const ids = combo.map((v) => v.id);
      const key = this.keyOf(ids);
      const saved = byKey.get(key);
      const codes = combo.map((v) => v.code).join('-');
      const base: DraftVariant = {
        key, id: saved?.id ?? null, valueIds: ids, name: combo.map((v) => v.value).join(' · '), codes: `${sku}-${codes}`.toUpperCase(),
        sku: saved?.sku ?? '', isActive: saved ? saved.isActive : true, weightPerPieceG: saved?.weightPerPieceG ?? null, costRate: saved?.costRate ?? null,
        retailPrice: saved?.retailPrice ?? null, wholesalePrice: saved?.wholesalePrice ?? null, dealerPrice: saved?.dealerPrice ?? null, used: saved?.used ?? false,
      };
      return { ...base, ...edits[key] };
    });
  });

  protected readonly createCount = computed(() => this.rows().filter((r) => r.id || r.isActive).length);
  /** Saved variants a save would remove (their combination is no longer ticked). */
  protected readonly removedCount = computed(() => {
    const keys = new Set(this.rows().map((r) => r.key));
    return this.existing().filter((v) => !keys.has(this.keyOf(v.values.map((x) => x.valueId)))).length;
  });

  protected readonly basePrices = computed(() => {
    const base = this.product().units.find((u) => u.isBase);
    return { weightPerPieceG: this.product().weightPerPieceG, costRate: this.product().costRate, retailPrice: base?.retail ?? null,
      wholesalePrice: base?.wholesale ?? null, dealerPrice: base?.dealer ?? null } as Record<Override, number | null>;
  });

  protected readonly columns: { key: Override; label: string }[] = [
    { key: 'weightPerPieceG', label: 'Weight g' },
    { key: 'costRate', label: 'Cost' },
    { key: 'retailPrice', label: 'Retail' },
    { key: 'wholesalePrice', label: 'Wholesale' },
    { key: 'dealerPrice', label: 'Dealer' },
  ];

  constructor() {
    void this.loadMasters();
    effect(() => {
      const product = this.product();
      untracked(() => this.reset(product));
    });
  }

  private keyOf(valueIds: string[]): string {
    return [...valueIds].sort().join('|');
  }

  private async loadMasters(): Promise<void> {
    try {
      this.masters.set(await firstValueFrom(this.api.variantAttributes()));
      this.reset(this.product());
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Back to what the product has saved. */
  protected reset(product: Product): void {
    const variants = product.variants.filter((v) => !v.isDefault);
    const order = new Map(this.masters().map((a, i) => [a.id, i]));
    const ids = [...new Set(variants.flatMap((v) => v.values.map((x) => x.attributeId)))].sort((a, b) => (order.get(a) ?? 0) - (order.get(b) ?? 0));
    const values: Record<string, string[]> = {};
    for (const v of variants) for (const x of v.values) values[x.attributeId] = [...new Set([...(values[x.attributeId] ?? []), x.valueId])];
    this.attributeIds.set(ids);
    this.valueIds.set(values);
    this.edits.set({});
    this.dirty.set(false);
    this.error.set(null);
  }

  protected setAttributes(value: string | string[] | null | undefined): void {
    const ids = (Array.isArray(value) ? value : value ? [value] : []).slice(0, MAX_VARIANT_ATTRIBUTES);
    const order = new Map(this.masters().map((a, i) => [a.id, i]));
    this.attributeIds.set([...ids].sort((a, b) => (order.get(a) ?? 0) - (order.get(b) ?? 0)));
    this.dirty.set(true);
  }

  protected setValues(attributeId: string, value: string | string[] | null | undefined): void {
    const locked = this.lockedValues();
    const picked = new Set(Array.isArray(value) ? value : value ? [value] : []);
    for (const id of this.valueIds()[attributeId] ?? []) if (locked.has(id)) picked.add(id);
    this.valueIds.update((all) => ({ ...all, [attributeId]: [...picked] }));
    this.dirty.set(true);
  }

  protected activeValues(attribute: VariantAttribute): VariantValue[] {
    const chosen = new Set(this.valueIds()[attribute.id] ?? []);
    return attribute.values.filter((v) => v.isActive || chosen.has(v.id));
  }

  protected patch(key: string, change: Partial<DraftVariant>): void {
    this.edits.update((all) => ({ ...all, [key]: { ...all[key], ...change } }));
    this.dirty.set(true);
  }

  protected combined(product: Product): void {
    this.combining.set(false);
    this.saved.emit(product);
  }

  protected setOverride(key: string, field: Override, value: number | null): void {
    this.patch(key, { [field]: value } as Partial<DraftVariant>);
  }

  protected setAll(active: boolean): void {
    for (const r of this.rows()) this.patch(r.key, { isActive: active });
  }

  protected num(event: Event): number | null {
    const raw = (event.target as HTMLInputElement).value;
    return raw === '' ? null : Number(raw);
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected async save(): Promise<void> {
    const rows = this.rows().filter((r) => r.id || r.isActive);
    if (rows.length > MAX_VARIANTS) {
      this.error.set(`At most ${MAX_VARIANTS} colours and sizes on one product.`);
      return;
    }
    const variants: SaveVariant[] = rows.map((r) => ({
      id: r.id, valueIds: r.valueIds, sku: r.sku.trim() || null, isActive: r.isActive, weightPerPieceG: r.weightPerPieceG, costRate: r.costRate,
      retailPrice: r.retailPrice, wholesalePrice: r.wholesalePrice, dealerPrice: r.dealerPrice,
    }));
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.saveVariants(this.product().id, { attributeIds: variants.length ? this.attributeIds() : [], variants }));
      toast.success(variants.length ? `${variants.length} colours and sizes saved.` : 'Colours and sizes removed.');
      this.saved.emit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
