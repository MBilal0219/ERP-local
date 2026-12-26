import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Observable, catchError, of } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { StockApi } from '../../../stock/data-access/stock.api';
import { MeasurementsApi } from '../../data-access/measurements.api';
import { ProductsApi } from '../../data-access/products.api';

interface Step {
  title: string;
  why: string;
  link: string;
  /** null: nothing to count, the step is only a look. */
  done: boolean | null;
  optional: boolean;
}

/**
 * The products page's first-run guide: what to set up before the first product, in order, and why.
 * Each step is checked against the data it needs (any category, any store…), so it ticks itself.
 */
@Component({
  selector: 'app-products-setup-guide',
  imports: [RouterLink, HlmButtonImports, HlmCardImports, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard aria-labelledby="setup-guide-title" data-testid="products-setup-guide">
      <div hlmCardHeader class="border-b">
        <h2 id="setup-guide-title" class="text-base leading-snug font-semibold">Set up products in this order</h2>
        <p hlmCardDescription>{{ doneCount() }} of {{ required().length }} needed steps done. Optional steps only matter if your business uses them.</p>
        <div hlmCardAction>
          <button hlmBtn variant="ghost" size="sm" type="button" (click)="hidden.emit()">Hide guide</button>
        </div>
      </div>
      <ol hlmCardContent class="grid gap-3 md:grid-cols-2 xl:grid-cols-3">
        @for (s of steps(); track s.title; let i = $index) {
          <li class="flex gap-3 rounded-lg border p-3">
            <span class="bg-muted text-muted-foreground flex size-6 shrink-0 items-center justify-center rounded-full text-xs font-semibold tabular-nums" aria-hidden="true">{{ i + 1 }}</span>
            <div class="flex min-w-0 flex-1 flex-col gap-1">
              <div class="flex flex-wrap items-center gap-2">
                <a [routerLink]="s.link" class="text-sm font-medium underline-offset-2 hover:underline">{{ s.title }}</a>
                @if (s.done) {
                  <app-status-badge variant="success" text="Done" />
                } @else if (s.optional) {
                  <app-status-badge variant="neutral" text="Optional" />
                } @else if (s.done === false) {
                  <app-status-badge variant="warning" text="To do" />
                }
              </div>
              <p class="text-muted-foreground text-sm">{{ s.why }}</p>
            </div>
          </li>
        }
      </ol>
    </section>
  `,
})
export class ProductsSetupGuide {
  private readonly products = inject(ProductsApi);
  private readonly permissions = inject(PermissionService);
  private readonly canStock = this.permissions.can(Permissions.Stock.View);
  /** Products on the list; null while it loads. */
  readonly productCount = input<number | null>(null);
  readonly hidden = output<void>();

  // A failed count shows the step as not done; it never blocks the products page.
  private count<T>(source: Observable<T[]>) {
    return toSignal(source.pipe(catchError(() => of([] as T[]))), { initialValue: null });
  }
  private readonly categories = this.count(this.products.categories());
  private readonly templates = this.count(inject(MeasurementsApi).list());
  private readonly attributes = this.count(this.products.variantAttributes());
  private readonly stores = this.canStock() ? this.count(inject(StockApi).stores()) : signal(null);

  protected readonly steps = computed<Step[]>(() => {
    const has = (list: unknown[] | null) => (list === null ? null : list.length > 0);
    const steps: Step[] = [
      { title: 'Units of measure', link: '/app/products/units', done: true, optional: false,
        why: 'KG, Pcs, Dozen, Gaz and more come ready. Add a unit only if yours is missing.' },
      { title: 'Categories', link: '/app/products/catalog', done: has(this.categories()), optional: false,
        why: 'Department, then category, then sub category. Lists, filters and reports group products by them.' },
    ];
    if (this.canStock())
      steps.push({ title: 'Stores', link: '/app/stock/stores', done: has(this.stores()), optional: false,
        why: 'The places stock is kept. A product needs a store before it can get opening stock.' });
    steps.push(
      { title: 'Measurement designer', link: '/app/products/measurements', done: has(this.templates()) || null, optional: true,
        why: 'For goods kept as carton › box › piece, or than × gaz. A product then gets all its units in one pick.' },
      { title: 'Colours & sizes', link: '/app/products/variants', done: has(this.attributes()) || null, optional: true,
        why: 'Only if one product comes in several colours or sizes, each with its own stock and price.' },
      { title: 'Inventory control', link: '/app/products/settings', done: null, optional: true,
        why: 'Switch batches and expiry, pictures and extra barcodes on or off for the whole company.' },
      { title: 'First product', link: '/app/products/items/new', done: this.productCount() === null ? null : this.productCount()! > 0, optional: false,
        why: 'A name and a base unit are enough. Units, prices, tax and opening stock are on the same page.' },
    );
    return steps;
  });

  protected readonly required = computed(() => this.steps().filter((s) => !s.optional));
  protected readonly doneCount = computed(() => this.required().filter((s) => s.done).length);
}
