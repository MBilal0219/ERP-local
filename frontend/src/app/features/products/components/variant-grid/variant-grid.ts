import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, input, output, signal, untracked } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { Product, ProductVariant } from '../../data-access/products.api';
import { activeVariants } from '../../data-access/variants';

/** A quantity for one colour / size, in the unit the line uses. */
export interface VariantQty {
  variantId: string;
  qty: number;
  /** Only when the grid asks for rates: the rate of this colour / size, in the line's unit. */
  rate?: number | null;
}

/** Where a colour's rate starts from, shown beside it so the user knows what to check. */
export interface VariantRate {
  rate: number | null;
  source: string;
}

/** The grid's shape: two attributes make a matrix (rows × columns); one or three make a list. */
export interface VariantMatrix {
  rows: { id: string; label: string }[];
  cols: { id: string; label: string }[];
  /** `${rowValueId}|${colValueId}` → variant. */
  cells: Map<string, ProductVariant>;
}

/** Colour × size as a matrix when the product's variants vary by exactly two attributes; null otherwise. */
export function variantMatrix(variants: ProductVariant[]): VariantMatrix | null {
  const attributes = [...new Set(variants.flatMap((v) => v.values.map((x) => x.attributeId)))];
  if (attributes.length !== 2 || variants.some((v) => v.values.length !== 2)) return null;
  const [a, b] = attributes;
  const rows = new Map<string, string>();
  const cols = new Map<string, string>();
  const cells = new Map<string, ProductVariant>();
  for (const v of variants) {
    const r = v.values.find((x) => x.attributeId === a)!;
    const c = v.values.find((x) => x.attributeId === b)!;
    rows.set(r.valueId, r.value);
    cols.set(c.valueId, c.value);
    cells.set(`${r.valueId}|${c.valueId}`, v);
  }
  const list = (m: Map<string, string>) => [...m].map(([id, label]) => ({ id, label }));
  return { rows: list(rows), cols: list(cols), cells };
}

/**
 * Quantities for many colours and sizes of one product at once (opening stock, purchases): one input per variant,
 * as a colour × size matrix when it fits. Emits only the non-zero quantities; the form makes one line each.
 */
@Component({
  selector: 'app-variant-grid',
  imports: [HlmScrollAreaImports, NgScrollbar, HlmButtonImports, HlmDialogImports, HlmInputImports, HlmTableImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <hlm-dialog [state]="open() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && closed.emit()">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-4xl">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="text-lg font-semibold pe-6">Quantity by colour and size</h3>
          <p hlmDialogDescription>{{ product()?.name }}, in {{ unitCode() || 'the line\\'s unit' }}. {{ current().length ? 'Filled with the lines already entered; Update replaces them, and a blank quantity takes its line off.' : 'Each quantity becomes its own line.' }}</p>
        </hlm-dialog-header>

        <ng-scrollbar hlm orientation="auto" class="min-w-0 max-h-[60vh]"><div>
          @if (rates()) {
            <div class="mb-2 flex items-center justify-end gap-2">
              <label for="grid-same-rate" class="text-sm">Same rate for all</label>
              <input hlmInput id="grid-same-rate" type="number" min="0" step="any" class="w-32 text-end tabular-nums"
                (keydown.enter)="$event.preventDefault(); sameRate($event)" (change)="sameRate($event)" data-testid="variant-grid-same-rate" />
              <span class="w-44 ps-2 text-xs text-muted-foreground">or change each below</span>
            </div>
            <table hlmTable data-testid="variant-grid">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh>Colour / size</th>
                  <th hlmTh class="w-28 text-end">Qty</th>
                  <th hlmTh class="w-36 text-end">Rate / {{ unitCode() || 'unit' }}</th>
                  <th hlmTh class="w-44">Rate from</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (v of variants(); track v.id) {
                  @let r = rateOf(v.id);
                  <tr hlmTr>
                    <td hlmTd class="font-medium">{{ v.name }} <span class="text-muted-foreground text-xs">{{ v.sku }}</span></td>
                    <td hlmTd>
                      <input hlmInput type="number" min="0" step="any" class="text-end tabular-nums" [attr.aria-label]="v.name + ' quantity'"
                        [value]="qty()[v.id] ?? ''" (input)="set(v.id, $event)" />
                    </td>
                    <td hlmTd>
                      <input hlmInput type="number" min="0" step="any" class="text-end tabular-nums" [attr.aria-label]="v.name + ' rate'"
                        [value]="r.rate ?? ''" (input)="setRate(v.id, $event)" />
                    </td>
                    <td hlmTd class="text-muted-foreground text-xs">{{ r.source }}</td>
                  </tr>
                }
              </tbody>
            </table>
          } @else if (matrix(); as m) {
            <table hlmTable data-testid="variant-grid">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh></th>
                  @for (c of m.cols; track c.id) {
                    <th hlmTh class="w-24 text-end">{{ c.label }}</th>
                  }
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (r of m.rows; track r.id) {
                  <tr hlmTr>
                    <th hlmTh scope="row" class="font-medium">{{ r.label }}</th>
                    @for (c of m.cols; track c.id) {
                      @let v = m.cells.get(r.id + '|' + c.id);
                      <td hlmTd>
                        @if (v) {
                          <input hlmInput type="number" min="0" step="any" class="text-end tabular-nums" [attr.aria-label]="v.name"
                            [value]="qty()[v.id] ?? ''" (input)="set(v.id, $event)" />
                        }
                      </td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          } @else {
            <table hlmTable data-testid="variant-grid">
              <tbody hlmTBody>
                @for (v of variants(); track v.id) {
                  <tr hlmTr>
                    <td hlmTd class="font-medium">{{ v.name }} <span class="text-muted-foreground text-xs">{{ v.sku }}</span></td>
                    <td hlmTd class="w-32">
                      <input hlmInput type="number" min="0" step="any" class="text-end tabular-nums" [attr.aria-label]="v.name"
                        [value]="qty()[v.id] ?? ''" (input)="set(v.id, $event)" />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </div></ng-scrollbar>

        <hlm-dialog-footer>
          <span class="text-muted-foreground me-auto self-center text-sm tabular-nums">{{ chosen().length }} colours / sizes · {{ total() }} {{ unitCode() }}</span>
          <button hlmBtn variant="outline" type="button" (click)="closed.emit()">Cancel</button>
          <button hlmBtn type="button" [disabled]="chosen().length === 0 && current().length === 0" (click)="added.emit(chosen())" data-testid="variant-grid-add">
            {{ current().length ? 'Update lines' : 'Add lines' }}
          </button>
        </hlm-dialog-footer>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class VariantGrid {
  readonly open = input(false);
  readonly product = input<Product | null>(null);
  readonly unitCode = input('');
  /** Ask a rate per colour / size too (purchases): where each starts from. Null = quantities only (opening stock). */
  readonly rates = input<((variantId: string) => VariantRate) | null>(null);
  /** Lines of this product already on the document: the grid opens filled with them and Update replaces them. */
  readonly current = input<VariantQty[]>([]);
  readonly added = output<VariantQty[]>();
  readonly closed = output<void>();

  protected readonly qty = signal<Record<string, number>>({});
  /** Rates over the starting ones: from the lines already on the document, or typed here. */
  protected readonly typed = signal<Record<string, VariantRate>>({});
  protected readonly variants = computed(() => activeVariants(this.product()));
  protected readonly matrix = computed(() => variantMatrix(this.variants()));
  protected readonly chosen = computed<VariantQty[]>(() =>
    this.variants().map((v) => ({ variantId: v.id, qty: this.qty()[v.id] ?? 0, ...(this.rates() ? { rate: this.rateOf(v.id).rate } : {}) })).filter((x) => x.qty > 0));
  protected readonly total = computed(() => Math.round(this.chosen().reduce((s, x) => s + x.qty, 0) * 1000) / 1000);

  constructor() {
    effect(() => {
      if (!this.open()) return;
      untracked(() => {
        const lines = this.current();
        this.qty.set(Object.fromEntries(lines.map((l) => [l.variantId, l.qty])));
        this.typed.set(Object.fromEntries(lines.filter((l) => l.rate !== undefined).map((l) => [l.variantId, { rate: l.rate ?? null, source: 'On the line now' }])));
      });
    });
  }

  protected rateOf(variantId: string): VariantRate {
    const typed = this.typed();
    if (variantId in typed) return typed[variantId];
    return this.rates()?.(variantId) ?? { rate: null, source: '' };
  }

  protected setRate(variantId: string, event: Event): void {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    this.typed.update((all) => ({ ...all, [variantId]: { rate: Number.isFinite(value) && value >= 0 ? value : null, source: 'Typed here' } }));
  }

  protected sameRate(event: Event): void {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    if (!Number.isFinite(value) || value < 0) return;
    this.typed.set(Object.fromEntries(this.variants().map((v) => [v.id, { rate: value, source: 'Same rate for all' }])));
  }

  protected set(variantId: string, event: Event): void {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    this.qty.update((all) => ({ ...all, [variantId]: Number.isFinite(value) && value > 0 ? value : 0 }));
  }
}
