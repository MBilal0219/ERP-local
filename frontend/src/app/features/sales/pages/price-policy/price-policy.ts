import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideTrash2 } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { Party } from '../../../accounts/data-access/accounts.models';
import { today } from '../../../accounts/util/accounts.util';
import { ProductListItem, ProductsApi } from '../../../products/data-access/products.api';
import { PricePolicyDetail, PricePolicyVersion, SalesApi } from '../../data-access/sales.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
interface RateRow {
  key: number;
  productId: string;
  rate: number | null;
}

let nextKey = 1;
const row = (productId = '', rate: number | null = null): RateRow => ({ key: nextKey++, productId, rate });

/**
 * /app/sales/price-policy — a customer's agreed item rates (eas-accounts' price policy): dated versions, the one in
 * force on an invoice's date fills its rates. Rates are per base unit; the sale form multiplies by the unit's factor.
 * Sales rules decide whether an invoice may change them. Viewing needs Sales.View; saving needs Settings.Manage.
 */
@Component({
  selector: 'app-price-policy-page',
  imports: [ShortcutKey, 
    NgIcon, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, AppDatePicker, AppDatePipe, EmptyState, EntitySelect,
    FormErrorAlert, FormSection, PageHeader,
  ],
  providers: [provideIcons({ lucidePlus, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Price policy" description="Agreed item rates per customer, by date. The version in force on an invoice's date fills its rates.">
      @if (canManage() && customerId()) {
        <button appShortcut="alt+n" hlmBtn type="button" variant="outline" [disabled]="busy()" (click)="newVersion()" data-testid="policy-new">
          <ng-icon hlm name="lucidePlus" size="sm" />
          New version
        </button>
        @if (editingId()) {
          <button hlmBtn type="button" variant="outline" [disabled]="busy()" (click)="remove()" data-testid="policy-delete">Delete</button>
        }
        <button appShortcut="mod+s" hlmBtn type="button" [disabled]="busy()" (click)="save()" data-testid="policy-save">
          @if (saving()) {
            <hlm-spinner />
          }
          Save
        </button>
      }
    </app-page-header>
    <app-form-error-alert [message]="error()" title="Could not save the price policy" />

    <app-form-section title="Customer" [cols]="2">
      <div hlmField>
        <label hlmFieldLabel for="policy-customer">Customer</label>
        <app-entity-select inputId="policy-customer" noun="customer" placeholder="Choose a customer…" searchPlaceholder="Search customers…"
          [options]="customerOptions()" [value]="customerId() || null" (valueChange)="chooseCustomer($event)" />
      </div>
    </app-form-section>

    @if (customerId()) {
      <div class="grid gap-4 lg:grid-cols-[16rem_1fr]">
        <app-form-section title="Versions" [cols]="1">
          @for (v of versions(); track v.id) {
            <button hlmBtn type="button" class="h-auto justify-between py-2" [variant]="v.id === editingId() ? 'secondary' : 'ghost'" (click)="open(v.id)">
              <span class="font-medium">V{{ v.versionNo }}</span>
              <span class="text-muted-foreground text-xs tabular-nums">from {{ v.effectiveDate | appDate }} · {{ v.itemCount }} items</span>
            </button>
          } @empty {
            <p class="text-muted-foreground text-sm">No version yet.</p>
          }
        </app-form-section>

        <app-form-section [title]="editingNo() ? 'Version ' + editingNo() : 'New version'" description="Rate per base unit of each item." [cols]="2">
          <div hlmField>
            <label hlmFieldLabel for="policy-from">In force from</label>
            <app-date-picker inputId="policy-from" [value]="effectiveDate()" [disabled]="!canManage()" (valueChange)="effectiveDate.set($event)" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="policy-remarks">Remarks <span class="text-muted-foreground font-normal">(optional)</span></label>
            <input hlmInput id="policy-remarks" maxlength="200" [readOnly]="!canManage()" [value]="remarks()" (input)="remarks.set(text($event))" />
          </div>
          <div class="flex flex-col gap-3 md:col-span-2">
            @for (r of rows(); track r.key) {
              <div class="grid grid-cols-[1fr_8rem_auto] items-end gap-2">
                <div hlmField>
                  <label hlmFieldLabel [for]="'policy-item-' + r.key">Item</label>
                  <app-entity-select [inputId]="'policy-item-' + r.key" noun="product" placeholder="Choose a product…" searchPlaceholder="Search products…"
                    [options]="productOptions()" [value]="r.productId || null" (valueChange)="patch(r.key, { productId: $event ?? '' })" />
                </div>
                <div hlmField>
                  <label hlmFieldLabel [for]="'policy-rate-' + r.key">Rate / {{ unitOf(r.productId) }}</label>
                  <input hlmInput [id]="'policy-rate-' + r.key" type="number" min="0" step="any" class="text-end tabular-nums" [readOnly]="!canManage()"
                    [value]="r.rate ?? ''" (input)="patch(r.key, { rate: num($event) })" />
                </div>
                @if (canManage()) {
                  <button hlmBtn type="button" variant="ghost" size="icon" [attr.aria-label]="'Remove line'" (click)="removeRow(r.key)">
                    <ng-icon hlm name="lucideTrash2" size="sm" />
                  </button>
                }
              </div>
            }
            @if (canManage()) {
              <button hlmBtn type="button" variant="outline" size="sm" class="self-start" (click)="rows.update((all) => [...all, row()])">
                <ng-icon hlm name="lucidePlus" size="sm" />
                Add item
              </button>
            }
          </div>
        </app-form-section>
      </div>
    } @else {
      <app-empty-state title="Choose a customer" description="Their price policy versions show here." />
    }
  `,
})
export class PricePolicyPage {
  private readonly api = inject(SalesApi);
  private readonly accounts = inject(AccountsApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly canManage = inject(PermissionService).can(Permissions.Settings.Manage);
  protected readonly row = row;
  protected readonly customers = signal<Party[]>([]);
  protected readonly products = signal<ProductListItem[]>([]);
  protected readonly customerId = signal('');
  protected readonly versions = signal<PricePolicyVersion[]>([]);
  protected readonly editingId = signal<string | null>(null);
  protected readonly editingNo = signal<number | null>(null);
  protected readonly effectiveDate = signal(today());
  protected readonly remarks = signal('');
  protected readonly rows = signal<RateRow[]>([row()]);
  protected readonly saving = signal(false);
  protected readonly loading = signal(false);
  protected readonly busy = computed(() => this.saving() || this.loading());
  protected readonly error = signal<string | null>(null);

  protected readonly customerOptions = computed<EntityOption[]>(() =>
    this.customers().filter((c) => c.isActive || c.id === this.customerId()).map((c) => ({ id: c.id, label: c.name, hint: [c.code, c.city].filter(Boolean).join(' · ') })));
  protected readonly productOptions = computed<EntityOption[]>(() =>
    this.products().filter((p) => p.isActive).map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · ${p.baseUnitCode}` })));

  constructor() {
    liveRefresh([LiveTopics.parties], () => this.loadCustomers());
    liveRefresh([LiveTopics.products], () => this.loadProducts());
    liveRefresh([LiveTopics.sales], () => this.loadVersions());
    void this.loadCustomers();
    void this.loadProducts();
  }

  protected unitOf(productId: string): string {
    return this.products().find((p) => p.id === productId)?.baseUnitCode ?? 'unit';
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  protected patch(key: number, change: Partial<RateRow>): void {
    this.rows.update((all) => all.map((r) => (r.key === key ? { ...r, ...change } : r)));
  }

  protected removeRow(key: number): void {
    this.rows.update((all) => (all.length > 1 ? all.filter((r) => r.key !== key) : [row()]));
  }

  protected async chooseCustomer(id: string | null): Promise<void> {
    this.customerId.set(id ?? '');
    this.versions.set([]);
    this.fill(null);
    if (!id) return;
    await this.loadVersions();
    const latest = this.versions()[0];
    if (latest) await this.open(latest.id);
  }

  protected async open(id: string): Promise<void> {
    this.loading.set(true);
    try {
      this.fill(await firstValueFrom(this.api.policy(id)));
    } catch (error) {
      toast.error('Could not open the version', { description: problemMessage(error) });
    } finally {
      this.loading.set(false);
    }
  }

  /** A new version starts as a copy of the one open (eas-accounts' "save as new version"), from today. */
  protected newVersion(): void {
    this.editingId.set(null);
    this.editingNo.set(null);
    this.effectiveDate.set(today());
    this.remarks.set('');
    this.rows.update((all) => all.map((r) => row(r.productId, r.rate)));
  }

  protected async save(): Promise<void> {
    const party = this.customerId();
    if (!party || this.busy()) return;
    const filled = this.rows().filter((r) => r.productId || r.rate !== null);
    const missing = filled.find((r) => !r.productId || r.rate === null);
    if (!this.effectiveDate() || missing || filled.length === 0) {
      this.error.set(!this.effectiveDate() ? 'Choose the date the rates are in force from.' : 'Each line needs an item and a rate.');
      return;
    }
    const body = { partyId: party, effectiveDate: this.effectiveDate(), remarks: this.remarks().trim() || null, rates: filled.map((r) => ({ productId: r.productId, rate: r.rate! })) };
    this.saving.set(true);
    this.error.set(null);
    try {
      const id = this.editingId();
      const saved = await firstValueFrom(id ? this.api.updatePolicy(id, body) : this.api.createPolicy(body));
      this.fill(saved);
      await this.loadVersions();
      toast.success(`Price policy V${saved.versionNo} saved`);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save the price policy', { description: problemMessage(error) });
    } finally {
      this.saving.set(false);
    }
  }

  protected async remove(): Promise<void> {
    const id = this.editingId();
    if (!id) return;
    const deleted = await this.confirm.remove({
      what: `price policy V${this.editingNo()}`,
      description: 'Invoices already saved keep their rates. The older version is in force again from its date.',
      request: () => this.api.deletePolicy(id),
      success: 'Price policy version deleted',
    });
    if (deleted) await this.chooseCustomer(this.customerId());
  }

  private fill(v: PricePolicyDetail | null): void {
    this.editingId.set(v?.id ?? null);
    this.editingNo.set(v?.versionNo ?? null);
    this.effectiveDate.set(v?.effectiveDate ?? today());
    this.remarks.set(v?.remarks ?? '');
    this.rows.set(v?.rates.length ? v.rates.map((r) => row(r.productId, r.rate)) : [row()]);
    this.error.set(null);
  }

  private async loadVersions(): Promise<void> {
    const party = this.customerId();
    if (!party) return;
    try {
      const list = await firstValueFrom(this.api.policyVersions(party));
      if (party === this.customerId()) this.versions.set([...list].sort((a, b) => b.effectiveDate.localeCompare(a.effectiveDate)));
    } catch (error) {
      toast.error('Could not load the price policy', { description: problemMessage(error) });
    }
  }

  private async loadCustomers(): Promise<void> {
    try {
      this.customers.set(await firstValueFrom(this.accounts.parties('Customer')));
    } catch (error) {
      toast.error('Could not load customers', { description: problemMessage(error) });
    }
  }

  private async loadProducts(): Promise<void> {
    try {
      this.products.set(await firstValueFrom(this.productsApi.list(false)));
    } catch (error) {
      toast.error('Could not load products', { description: problemMessage(error) });
    }
  }
}
