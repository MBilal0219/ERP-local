import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { SelectImports } from '../../../../shared/components/select/select';
import { Product, ProductListItem, ProductsApi, VariantAttribute } from '../../data-access/products.api';
import { MAX_VARIANT_ATTRIBUTES } from './product-variants';

/** The value of an attribute a product's name mentions ("Tap red" → Red), to start the picks with. */
export function guessValue(name: string, attribute: VariantAttribute): string {
  const text = ` ${name.toLowerCase()} `;
  const hit = [...attribute.values].filter((v) => v.isActive).sort((a, b) => b.value.length - a.value.length)
    .find((v) => text.includes(` ${v.value.toLowerCase()} `));
  return hit?.id ?? '';
}

/**
 * "Combine into one product with variants": the products of the old one-per-colour way (same type and base unit, usually
 * one family) become this product's colours or sizes. Their stock, batches and documents move along and they are deleted.
 */
@Component({
  selector: 'app-combine-products',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    HlmButtonImports, HlmCheckboxImports, HlmDialogImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, HlmTableImports,
    HlmToggleGroupImports, SelectImports, FormErrorAlert,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <hlm-dialog [state]="open() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && closed.emit()">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-4xl">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="text-lg font-semibold pe-6">Combine products into {{ product().name }}</h3>
          <p hlmDialogDescription>
            Each product you tick becomes a colour or size of this one. Its SKU, stock, batches and documents move here; then it is deleted.
          </p>
        </hlm-dialog-header>

        <ng-scrollbar hlm orientation="auto" class="min-w-0 max-h-[65vh]"><div class="flex flex-col gap-4">
          <app-form-error-alert [message]="error()" title="Could not combine" />

          <div hlmField>
            <span hlmFieldLabel id="combine-attributes-label">They differ by</span>
            <hlm-toggle-group type="multiple" variant="outline" size="sm" class="flex-wrap" aria-labelledby="combine-attributes-label"
              [value]="attributeIds()" (valueChange)="setAttributes($event)" data-testid="combine-attributes">
              @for (a of activeMasters(); track a.id) {
                <button hlmToggleGroupItem type="button" [value]="a.id"
                  [disabled]="!attributeIds().includes(a.id) && attributeIds().length >= maxAttributes">{{ a.name }}</button>
              }
            </hlm-toggle-group>
          </div>

          @if (chosen().length) {
            <div class="flex flex-wrap items-center justify-between gap-2">
              <span class="text-muted-foreground text-sm">Same type and base unit ({{ product().baseUnitCode }}), family first.</span>
              <input hlmInput type="search" class="h-8 w-full sm:w-64" placeholder="Search products…" aria-label="Search products"
                [value]="search()" (input)="search.set($any($event.target).value)" />
            </div>
            <table hlmTable data-testid="combine-rows">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh class="w-12"><span class="sr-only">Include</span></th>
                  <th hlmTh>Product</th>
                  @for (a of chosen(); track a.id) {
                    <th hlmTh class="w-44">{{ a.name }}</th>
                  }
                </tr>
              </thead>
              <tbody hlmTBody>
                <tr hlmTr>
                  <td hlmTd class="text-center"><hlm-checkbox [checked]="true" [disabled]="true" aria-label="This product" /></td>
                  <td hlmTd><span class="font-medium">{{ product().name }}</span>
                    <span class="text-muted-foreground ms-1 text-xs">this product · {{ product().sku }}</span></td>
                  @for (a of chosen(); track a.id) {
                    <td hlmTd>
                      <app-select size="sm" [aria-label]="a.name + ' of ' + product().name" [value]="valueOf(product().id, a.id)"
                        (valueChange)="setValue(product().id, a.id, $event)">
                        <app-option value="">Choose…</app-option>
                        @for (v of a.values; track v.id) {
                          @if (v.isActive) {
                            <app-option [value]="v.id">{{ v.value }}</app-option>
                          }
                        }
                      </app-select>
                    </td>
                  }
                </tr>
                @for (c of shown(); track c.id) {
                  <tr hlmTr>
                    <td hlmTd class="text-center">
                      <hlm-checkbox [checked]="picked().has(c.id)" [attr.aria-label]="'Combine ' + c.name" (checkedChange)="toggle(c, !!$event)" />
                    </td>
                    <td hlmTd>
                      <span class="font-medium">{{ c.name }}</span>
                      <span class="text-muted-foreground ms-1 text-xs">{{ c.sku }}{{ c.familyName ? ' · ' + c.familyName : '' }}</span>
                    </td>
                    @for (a of chosen(); track a.id) {
                      <td hlmTd>
                        @if (picked().has(c.id)) {
                          <app-select size="sm" [aria-label]="a.name + ' of ' + c.name" [value]="valueOf(c.id, a.id)" (valueChange)="setValue(c.id, a.id, $event)">
                            <app-option value="">Choose…</app-option>
                            @for (v of a.values; track v.id) {
                              @if (v.isActive) {
                                <app-option [value]="v.id">{{ v.value }}</app-option>
                              }
                            }
                          </app-select>
                        }
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr hlmTr><td hlmTd [attr.colspan]="2 + chosen().length" class="text-muted-foreground text-sm">No other {{ product().baseUnitCode }} products of this type.</td></tr>
                }
              </tbody>
            </table>
          }
        </div></ng-scrollbar>

        <hlm-dialog-footer>
          <span class="text-muted-foreground me-auto self-center text-sm tabular-nums">{{ picked().size }} {{ picked().size === 1 ? 'product' : 'products' }} to combine</span>
          <button hlmBtn variant="outline" type="button" (click)="closed.emit()">Cancel</button>
          <button hlmBtn type="button" [disabled]="pending() || picked().size === 0 || !chosen().length" (click)="submit()" data-testid="combine-submit">
            @if (pending()) {
              <hlm-spinner />
            }
            Combine
          </button>
        </hlm-dialog-footer>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class CombineProducts {
  private readonly api = inject(ProductsApi);

  readonly open = input(false);
  readonly product = input.required<Product>();
  readonly masters = input<VariantAttribute[]>([]);
  readonly combined = output<Product>();
  readonly closed = output<void>();

  protected readonly maxAttributes = MAX_VARIANT_ATTRIBUTES;
  protected readonly candidates = signal<ProductListItem[]>([]);
  protected readonly attributeIds = signal<string[]>([]);
  /** Value id by `${productId}|${attributeId}`. */
  protected readonly values = signal<Record<string, string>>({});
  protected readonly picked = signal<ReadonlySet<string>>(new Set());
  protected readonly search = signal('');
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly activeMasters = computed(() => this.masters().filter((a) => a.isActive));
  protected readonly chosen = computed(() => this.attributeIds().map((id) => this.masters().find((a) => a.id === id)).filter((a): a is VariantAttribute => !!a));
  protected readonly shown = computed(() => {
    const term = this.search().trim().toLowerCase();
    const picked = this.picked();
    return this.candidates().filter((c) => picked.has(c.id) || !term || `${c.sku} ${c.name} ${c.familyName ?? ''}`.toLowerCase().includes(term));
  });

  constructor() {
    effect(() => {
      if (!this.open()) return;
      untracked(() => {
        this.attributeIds.set([]);
        this.values.set({});
        this.picked.set(new Set());
        this.search.set('');
        this.error.set(null);
        void this.loadCandidates();
      });
    });
  }

  private async loadCandidates(): Promise<void> {
    const p = this.product();
    try {
      const all = await firstValueFrom(this.api.list(false));
      this.candidates.set(all
        .filter((c) => c.id !== p.id && c.isActive && c.type === p.type && c.baseUnitId === p.baseUnitId && c.variantCount === 0)
        .sort((a, b) => Number(b.familyId === p.familyId && !!p.familyId) - Number(a.familyId === p.familyId && !!p.familyId) || a.name.localeCompare(b.name)));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  protected setAttributes(value: string | string[] | null | undefined): void {
    this.attributeIds.set((Array.isArray(value) ? value : value ? [value] : []).slice(0, MAX_VARIANT_ATTRIBUTES));
    this.guess(this.product().id, this.product().name);
    for (const id of this.picked()) this.guess(id, this.candidates().find((c) => c.id === id)?.name ?? '');
  }

  protected toggle(c: ProductListItem, on: boolean): void {
    this.picked.update((set) => {
      const next = new Set(set);
      if (on) next.add(c.id);
      else next.delete(c.id);
      return next;
    });
    if (on) this.guess(c.id, c.name);
  }

  protected valueOf(productId: string, attributeId: string): string {
    return this.values()[`${productId}|${attributeId}`] ?? '';
  }

  protected setValue(productId: string, attributeId: string, value: unknown): void {
    this.values.update((all) => ({ ...all, [`${productId}|${attributeId}`]: typeof value === 'string' ? value : '' }));
  }

  /** Fills an empty pick from the product's name. */
  private guess(productId: string, name: string): void {
    for (const a of this.chosen()) if (!this.valueOf(productId, a.id)) this.setValue(productId, a.id, guessValue(name, a));
  }

  protected async submit(): Promise<void> {
    const attributes = this.chosen();
    const valuesOf = (id: string) => attributes.map((a) => this.valueOf(id, a.id));
    const rows = [this.product().id, ...this.picked()];
    const missing = rows.find((id) => valuesOf(id).some((v) => !v));
    if (missing) {
      const name = missing === this.product().id ? this.product().name : this.candidates().find((c) => c.id === missing)?.name;
      this.error.set(`${name}: choose its ${attributes.map((a) => a.name.toLowerCase()).join(' and ')}.`);
      return;
    }
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.combine(this.product().id, {
        attributeIds: attributes.map((a) => a.id),
        targetValueIds: valuesOf(this.product().id),
        items: [...this.picked()].map((id) => ({ productId: id, valueIds: valuesOf(id) })),
      }));
      const n = this.picked().size;
      toast.success(`${n} ${n === 1 ? 'product' : 'products'} combined into ${saved.name}. Rename it if its name still says one colour or size.`);
      this.combined.emit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
