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
  imports: [HlmButtonImports, HlmDialogImports, HlmInputImports, HlmTableImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <hlm-dialog [state]="open() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && closed.emit()">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-3xl">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="pe-6">Quantity by colour and size</h3>
          <p hlmDialogDescription>{{ product()?.name }}, in {{ unitCode() || 'the line\\'s unit' }}. Each quantity becomes its own line.</p>
        </hlm-dialog-header>

        <div class="max-h-[60vh] overflow-auto">
          @if (matrix(); as m) {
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
                          <input hlmInput type="number" min="0" step="any" class="h-8 text-end tabular-nums" [attr.aria-label]="v.name"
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
                      <input hlmInput type="number" min="0" step="any" class="h-8 text-end tabular-nums" [attr.aria-label]="v.name"
                        [value]="qty()[v.id] ?? ''" (input)="set(v.id, $event)" />
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          }
        </div>

        <hlm-dialog-footer>
          <span class="text-muted-foreground me-auto self-center text-sm tabular-nums">{{ chosen().length }} colours / sizes · {{ total() }} {{ unitCode() }}</span>
          <button hlmBtn variant="outline" type="button" (click)="closed.emit()">Cancel</button>
          <button hlmBtn type="button" [disabled]="chosen().length === 0" (click)="added.emit(chosen())" data-testid="variant-grid-add">Add lines</button>
        </hlm-dialog-footer>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class VariantGrid {
  readonly open = input(false);
  readonly product = input<Product | null>(null);
  readonly unitCode = input('');
  readonly added = output<VariantQty[]>();
  readonly closed = output<void>();

  protected readonly qty = signal<Record<string, number>>({});
  protected readonly variants = computed(() => activeVariants(this.product()));
  protected readonly matrix = computed(() => variantMatrix(this.variants()));
  protected readonly chosen = computed<VariantQty[]>(() =>
    this.variants().map((v) => ({ variantId: v.id, qty: this.qty()[v.id] ?? 0 })).filter((x) => x.qty > 0));
  protected readonly total = computed(() => Math.round(this.chosen().reduce((s, x) => s + x.qty, 0) * 1000) / 1000);

  constructor() {
    effect(() => {
      if (this.open()) untracked(() => this.qty.set({}));
    });
  }

  protected set(variantId: string, event: Event): void {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    this.qty.update((all) => ({ ...all, [variantId]: Number.isFinite(value) && value > 0 ? value : 0 }));
  }
}
