import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { Party } from '../../../accounts/data-access/accounts.models';
import { today } from '../../../accounts/util/accounts.util';
import { formatQty } from '../../../products/data-access/units.api';
import { StockApi, Store } from '../../../stock/data-access/stock.api';
import { MakeableProduct, ProductionApi, ProductionPlan } from '../../data-access/production.api';

/**
 * /app/production/orders/new and /:id/edit — step 1 of a production order: what to make and how many, where the material
 * comes from and the goods go, and who does the work. The material the BOM needs is checked against the raw store as you type.
 */
@Component({
  selector: 'app-production-order-form-page',
  imports: [
    RouterLink, NgScrollbar, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports, SelectImports,
    AppDatePicker, EmptyState, EntitySelect, FormErrorAlert, FormSection, MoneyPipe, PageHeader, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (loadError(); as e) {
      <app-page-header title="Change plan" />
      <app-empty-state icon="lucideCircleAlert" title="This order cannot be changed" [description]="e" />
    } @else if (loading()) {
      <app-page-header title="Start production" />
      <hlm-skeleton class="h-64 w-full" />
    } @else if (makeable()?.length === 0) {
      <app-page-header title="Start production" />
      <app-empty-state icon="lucideInbox" title="No product can be made yet"
        description="A product is made from its bill of materials (BOM): the material, labour and scrap for one batch. Open a finished product and add its BOM first.">
        <a hlmBtn routerLink="/app/products/items">Go to products</a>
      </app-empty-state>
    } @else {
      <app-page-header [title]="id() ? 'Change plan' : 'Start production'"
        description="Step 1 of 3: plan it. Then issue the material to the floor, then receive the finished goods.">
        <button hlmBtn variant="outline" type="button" (click)="back()">Cancel</button>
        <button hlmBtn type="submit" form="production-form" [disabled]="saving()" data-testid="production-save">
          @if (saving()) {
            <hlm-spinner />
          }
          {{ id() ? 'Save plan' : 'Plan order' }}
        </button>
      </app-page-header>

      <form id="production-form" class="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]" (submit)="$event.preventDefault(); save()" novalidate>
        <div class="flex min-w-0 flex-col gap-4">
          <app-form-error-alert [message]="error()" title="Could not save the order" />

          <app-form-section title="What to make" [cols]="3">
            <div hlmField class="md:col-span-2" [attr.data-invalid]="(submitted() && !productId()) || null">
              <label hlmFieldLabel for="prd-product">Product</label>
              <app-entity-select inputId="prd-product" noun="product" placeholder="Choose what to make…" searchPlaceholder="Search products with a BOM…"
                [options]="productOptions()" [value]="productId() || null" [invalid]="submitted() && !productId()" (valueChange)="productId.set($event ?? '')" />
              <p hlmFieldDescription>Only products with a BOM are listed.</p>
            </div>
            <div hlmField [attr.data-invalid]="(submitted() && !(qty() > 0)) || null">
              <label hlmFieldLabel for="prd-qty">How many{{ product() ? ' (' + product()!.baseUnitCode + ')' : '' }}</label>
              <input hlmInput id="prd-qty" type="number" min="0" step="any" class="text-end tabular-nums" [value]="qty() || ''"
                (input)="qty.set($any($event.target).valueAsNumber || 0)" data-testid="production-qty" />
            </div>
            <div hlmField [attr.data-invalid]="(submitted() && !date()) || null">
              <label hlmFieldLabel for="prd-date">Date</label>
              <app-date-picker inputId="prd-date" [value]="date()" [invalid]="submitted() && !date()" (valueChange)="date.set($event)" />
            </div>
            <div hlmField [attr.data-invalid]="(submitted() && !rawStoreId()) || null">
              <label hlmFieldLabel for="prd-raw">Material from</label>
              <app-select selectId="prd-raw" [value]="rawStoreId()" (valueChange)="rawStoreId.set($event ?? '')">
                @for (s of activeStores(); track s.id) {
                  <app-option [value]="s.id">{{ storeLabel(s) }}</app-option>
                }
              </app-select>
            </div>
            <div hlmField [attr.data-invalid]="(submitted() && !finishedStoreId()) || null">
              <label hlmFieldLabel for="prd-fg">Finished goods into</label>
              <app-select selectId="prd-fg" [value]="finishedStoreId()" (valueChange)="finishedStoreId.set($event ?? '')">
                @for (s of activeStores(); track s.id) {
                  <app-option [value]="s.id">{{ storeLabel(s) }}</app-option>
                }
              </app-select>
            </div>
            <div hlmField>
              <label hlmFieldLabel for="prd-contractor">Contractor <span class="text-muted-foreground font-normal">(optional)</span></label>
              <app-entity-select inputId="prd-contractor" noun="contractor" placeholder="Who does the work…" searchPlaceholder="Search contractors…"
                [options]="contractorOptions()" [value]="contractorId() || null" (valueChange)="contractorId.set($event ?? '')" />
              @if (contractorOptions().length === 0) {
                <p hlmFieldDescription>No contractor yet. <a routerLink="/app/accounts/chart/parties" class="underline">Add one in Parties</a>.</p>
              } @else {
                <p hlmFieldDescription>Their labour is added to their account when the goods come in.</p>
              }
            </div>
            <div hlmField class="md:col-span-2">
              <label hlmFieldLabel for="prd-notes">Notes <span class="text-muted-foreground font-normal">(optional)</span></label>
              <input hlmInput id="prd-notes" maxlength="500" autocomplete="off" [value]="notes()" (input)="notes.set($any($event.target).value)" />
            </div>
          </app-form-section>

          <app-form-section title="Material needed" [cols]="1"
            [description]="plan() ? 'From BOM v' + plan()!.bomVersion + ', checked against ' + (rawStore()?.name ?? 'the store') + ' now.' : 'Choose a product and how many to see what it takes.'">
            @if (planError(); as e) {
              <p class="text-destructive text-sm">{{ e }}</p>
            } @else if (plan(); as p) {
              <ng-scrollbar hlm orientation="horizontal">
                <table hlmTable data-testid="production-plan">
                  <thead hlmTHead>
                    <tr hlmTr>
                      <th hlmTh>Material</th>
                      <th hlmTh class="text-end">Needed</th>
                      <th hlmTh class="text-end">In stock</th>
                      <th hlmTh>Ready?</th>
                      <th hlmTh class="text-end">Standard cost</th>
                    </tr>
                  </thead>
                  <tbody hlmTBody>
                    @for (m of p.materials; track m.productId) {
                      <tr hlmTr>
                        <td hlmTd><span class="font-medium">{{ m.name }}</span><span class="text-muted-foreground block text-xs bidi-ltr">{{ m.sku }}</span></td>
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(m.required) }} {{ m.unitCode }}</td>
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(m.available) }} {{ m.unitCode }}</td>
                        <td hlmTd>
                          @if (m.available >= m.required) {
                            <app-status-badge variant="success" text="In stock" />
                          } @else {
                            <app-status-badge variant="warning" [text]="'Short ' + fmt(m.required - m.available) + ' ' + m.unitCode" />
                          }
                        </td>
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.standardCost | money: '' : false }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </ng-scrollbar>
              @for (m of p.missing; track m) {
                <p class="text-warning-text text-sm">{{ m }}</p>
              }
            } @else if (planLoading()) {
              <hlm-skeleton class="h-24 w-full" />
            }
          </app-form-section>
        </div>

        <aside class="flex flex-col gap-4 xl:sticky xl:top-below-header" aria-label="Cost estimate">
          <app-form-section title="Cost estimate" [cols]="1">
            @if (plan(); as p) {
              <dl class="grid grid-cols-2 gap-x-4 gap-y-1.5 text-sm tabular-nums" data-testid="production-estimate">
                <dt class="text-muted-foreground">Labour / piece</dt><dd class="text-end">{{ p.labourPerPiece | money }}</dd>
                @if (scrapBack(); as s) {
                  <dt class="text-muted-foreground">Scrap back</dt><dd class="text-end">−{{ s | money }}</dd>
                }
                <dt class="text-muted-foreground">Standard / piece</dt><dd class="text-end">{{ p.standardUnitCost | money }}</dd>
                <dt class="border-t pt-2 font-semibold">Estimated total</dt>
                <dd class="border-t pt-2 text-end text-lg font-semibold">{{ p.standardUnitCost * p.plannedQty | money }}</dd>
              </dl>
              @if (shortCount(); as n) {
                <app-status-badge variant="warning" [text]="n + ' material' + (n === 1 ? '' : 's') + ' short: you can plan now and buy before issuing'" />
              } @else {
                <app-status-badge variant="success" text="All material is in stock" />
              }
              <p class="text-muted-foreground text-xs">Overhead is left out: production does not book it yet. The real cost comes from what is issued when the goods come in.</p>
            } @else {
              <p class="text-muted-foreground text-sm">The estimate shows once a product and a quantity are chosen.</p>
            }
          </app-form-section>
        </aside>
      </form>
    }
  `,
})
export class ProductionOrderFormPage {
  private readonly api = inject(ProductionApi);
  private readonly stockApi = inject(StockApi);
  private readonly accountsApi = inject(AccountsApi);
  private readonly router = inject(Router);

  /** Set on /:id/edit. */
  readonly id = input<string | null>(null);

  protected readonly makeable = signal<MakeableProduct[] | null>(null);
  protected readonly stores = signal<Store[]>([]);
  protected readonly contractors = signal<Party[]>([]);

  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly productId = signal('');
  protected readonly qty = signal(0);
  protected readonly date = signal(today());
  protected readonly rawStoreId = signal('');
  protected readonly finishedStoreId = signal('');
  protected readonly contractorId = signal('');
  protected readonly notes = signal('');

  protected readonly plan = signal<ProductionPlan | null>(null);
  protected readonly planLoading = signal(false);
  protected readonly planError = signal<string | null>(null);
  protected readonly submitted = signal(false);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly product = computed(() => this.makeable()?.find((p) => p.id === this.productId()) ?? null);
  protected readonly rawStore = computed(() => this.stores().find((s) => s.id === this.rawStoreId()) ?? null);
  protected readonly activeStores = computed(() => this.stores().filter((s) => s.isActive || s.id === this.rawStoreId() || s.id === this.finishedStoreId()));
  private readonly multiBranch = computed(() => new Set(this.stores().map((s) => s.branchId)).size > 1);
  protected readonly productOptions = computed<EntityOption[]>(() =>
    (this.makeable() ?? []).map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · BOM v${p.bomVersion} · ${formatQty(p.costPerUnit)} a ${p.baseUnitCode}` })));
  protected readonly contractorOptions = computed<EntityOption[]>(() =>
    this.contractors().filter((c) => c.isActive || c.id === this.contractorId()).map((c) => ({ id: c.id, label: c.name, hint: [c.code, c.city].filter(Boolean).join(' · ') })));
  protected readonly shortCount = computed(() => this.plan()?.materials.filter((m) => m.available < m.required).length ?? 0);
  protected readonly scrapBack = computed(() => Math.round((this.plan()?.scrap.reduce((s, x) => s + x.qty * x.rate, 0) ?? 0) * 100) / 100);

  protected readonly storeLabel = (s: Store) => (this.multiBranch() ? `${s.name} · ${s.branchName}` : s.name);
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);

  constructor() {
    liveRefresh([LiveTopics.parties], () => this.loadContractors());
    liveRefresh([LiveTopics.stores], () => this.loadStores());
    void this.loadAll();

    // The plan follows product, quantity and store, a moment after typing stops.
    effect((onCleanup) => {
      const [productId, qty, store] = [this.productId(), this.qty(), this.rawStoreId()];
      if (!productId || !(qty > 0)) {
        untracked(() => this.plan.set(null));
        return;
      }
      const timer = setTimeout(() => void this.loadPlan(productId, qty, store || null), 300);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected back(): void {
    const id = this.id();
    void this.router.navigate(id ? ['/app/production/orders', id] : ['/app/production/orders']);
  }

  protected async save(): Promise<void> {
    this.submitted.set(true);
    if (!this.productId() || !(this.qty() > 0) || !this.date() || !this.rawStoreId() || !this.finishedStoreId()) {
      this.error.set('Fill in the product, how many, the date and both stores.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    const body = {
      productId: this.productId(), plannedQty: this.qty(), date: this.date(), rawStoreId: this.rawStoreId(), finishedStoreId: this.finishedStoreId(),
      contractorPartyId: this.contractorId() || null, notes: this.notes().trim() || null,
    };
    try {
      const id = this.id();
      const order = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(id ? `${order.orderNo} plan saved` : `${order.orderNo} planned. Next: issue the material`);
      await this.router.navigate(['/app/production/orders', order.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  private async loadAll(): Promise<void> {
    try {
      const [makeable] = await Promise.all([firstValueFrom(this.api.makeable()), this.loadStores(), this.loadContractors()]);
      this.makeable.set(makeable);
      const id = this.id();
      if (id) {
        const o = await firstValueFrom(this.api.order(id));
        if (o.status !== 'Planned') throw new Error('Material has been issued, so the plan cannot be changed. Cancel the order instead.');
        this.productId.set(o.productId);
        this.qty.set(o.plannedQty);
        this.date.set(o.date);
        this.rawStoreId.set(o.rawStoreId);
        this.finishedStoreId.set(o.finishedStoreId);
        this.contractorId.set(o.contractorPartyId ?? '');
        this.notes.set(o.notes ?? '');
      }
    } catch (error) {
      this.loadError.set(error instanceof Error ? error.message : problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  private async loadPlan(productId: string, qty: number, store: string | null): Promise<void> {
    this.planLoading.set(true);
    try {
      this.plan.set(await firstValueFrom(this.api.plan(productId, qty, store)));
      this.planError.set(null);
    } catch (error) {
      this.plan.set(null);
      this.planError.set(problemMessage(error));
    } finally {
      this.planLoading.set(false);
    }
  }

  private async loadStores(): Promise<void> {
    try {
      const stores = await firstValueFrom(this.stockApi.stores());
      this.stores.set(stores);
      if (!this.id()) {
        const pick = (kind: string) => (stores.find((s) => s.isActive && s.kind === kind) ?? stores.find((s) => s.isActive))?.id ?? '';
        if (!this.rawStoreId()) this.rawStoreId.set(pick('Raw'));
        if (!this.finishedStoreId()) this.finishedStoreId.set(pick('Finished'));
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async loadContractors(): Promise<void> {
    try {
      this.contractors.set(await firstValueFrom(this.accountsApi.parties('Contractor')));
    } catch {
      this.contractors.set([]);   // without party rights the order has no contractor
    }
  }
}
