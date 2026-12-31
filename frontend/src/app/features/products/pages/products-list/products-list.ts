import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PRODUCT_TYPES, ProductCategory, ProductListItem, ProductsApi, ProductType, productTypeLabel } from '../../data-access/products.api';
import { formatQty } from '../../data-access/units.api';
import { ProductPrintService } from '../../data-access/product-print.service';
import { ProductsSetupGuide } from '../../components/setup-guide/setup-guide';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const GUIDE_KEY = 'eas.products.setup-guide';

/** /app/products/items — every product and variant with its units and base retail price. */
@Component({
  selector: 'app-products-list-page',
  imports: [ShortcutKey, RouterLink, HlmButtonImports, HlmInputImports, SelectImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader, ProductsSetupGuide],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Products" description="Raw material, finished goods, scrap and more, each with its units and prices.">
      <app-live-pulse [at]="updatedAt()" />
      @if (canManage() && !showGuide()) {
        <button hlmBtn variant="ghost" type="button" (click)="setGuide(true)" data-testid="products-guide-open">Setup guide</button>
      }
      <a hlmBtn variant="outline" routerLink="/app/products/items/import" *hasPermission="Permissions.Products.Manage">Import from Excel</a>
      <a appShortcut="alt+n" hlmBtn routerLink="/app/products/items/new" *hasPermission="Permissions.Products.Manage">New product</a>
    </app-page-header>
    @if (canManage() && showGuide()) {
      <app-products-setup-guide class="mb-4" [productCount]="products.data()?.length ?? null" (hidden)="setGuide(false)" />
    }
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="products.loading()" [error]="products.error()" [context]="gridContext"
      [rowId]="rowId" emptyTitle="No products" emptyDescription="Add a product; give it a base unit, its packings and prices."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search SKU, name, barcode…" aria-label="Search products" data-testid="products-search"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="products-type" class="w-full sm:w-44" aria-label="Type" [value]="type() ?? ''" (valueChange)="type.set($any($event) || null)">
          <app-option value="">All types</app-option>
          @for (x of types; track x.value) {
            <app-option [value]="x.value">{{ x.label }}</app-option>
          }
        </app-select>
        <app-select selectId="products-category" class="w-full sm:w-56" aria-label="Category" [value]="category()" (valueChange)="category.set($event ?? '')">
          <app-option value="">All categories</app-option>
          @for (c of categories.data() ?? []; track c.id) {
            <app-option [value]="c.id">{{ c.path }}</app-option>
          }
        </app-select>
        @if (vendors().length) {
          <app-select selectId="products-vendor" class="w-full sm:w-48" aria-label="Preferred vendor" [value]="vendor()" (valueChange)="vendor.set($event ?? '')">
            <app-option value="">All vendors</app-option>
            @for (v of vendors(); track v.id) {
              <app-option [value]="v.id">{{ v.name }}</app-option>
            }
          </app-select>
        }
        <app-select selectId="products-tracking" class="w-full sm:w-40" aria-label="Tracking" [value]="tracking()" (valueChange)="tracking.set($any($event) ?? '')">
          <app-option value="">Any tracking</app-option>
          <app-option value="batch">Batch tracked</app-option>
          <app-option value="scan">Scan required</app-option>
        </app-select>
        <app-select selectId="products-status" class="w-full sm:w-36" aria-label="Status" [value]="status()" (valueChange)="status.set($any($event) ?? '')">
          <app-option value="">Any status</app-option>
          <app-option value="active">Active</app-option>
          <app-option value="off">Off</app-option>
        </app-select>
      </div>
    </app-data-grid>
  `,
})
export class ProductsListPage {
  private readonly api = inject(ProductsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly prints = inject(ProductPrintService);
  private readonly permissions = inject(PermissionService);
  protected readonly canManage = this.permissions.can(Permissions.Products.Manage);
  /** The setup guide stays open until hidden; the choice is a UI preference in this browser. */
  protected readonly showGuide = signal(localStorage.getItem(GUIDE_KEY) !== 'hidden');
  private readonly canPrintLabels = this.permissions.can(Permissions.Barcodes.Print);
  private readonly canSeeStock = this.permissions.can(Permissions.Stock.View);

  protected readonly Permissions = Permissions;
  protected readonly types = PRODUCT_TYPES;
  protected readonly type = signal<ProductType | null>(null);
  protected readonly category = signal('');
  protected readonly search = signal('');
  protected readonly vendor = signal('');
  protected readonly tracking = signal<'' | 'batch' | 'scan'>('');
  protected readonly status = signal<'' | 'active' | 'off'>('');
  /** Preferred vendors the products name, for the filter. */
  protected readonly vendors = computed(() => {
    const seen = new Map<string, string>();
    for (const p of this.products.data() ?? []) if (p.preferredVendorId) seen.set(p.preferredVendorId, p.preferredVendorName ?? '');
    return [...seen].map(([id, name]) => ({ id, name })).sort((a, b) => a.name.localeCompare(b.name));
  });
  protected readonly products = new ResourceState<ProductListItem[]>();
  protected readonly categories = new ResourceState<ProductCategory[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    const type = this.type();
    const category = (this.categories.data() ?? []).find((c) => c.id === this.category());
    const [vendor, tracking, status] = [this.vendor(), this.tracking(), this.status()];
    return (this.products.data() ?? null)?.filter((p) =>
      (!type || p.type === type) &&
      (!vendor || p.preferredVendorId === vendor) &&
      (tracking !== 'batch' || p.isBatchTracked) && (tracking !== 'scan' || p.scanRequired) &&
      (!status || p.isActive === (status === 'active')) &&
      // A category includes its sub-categories.
      (!category || (p.categoryPath !== null && (p.categoryPath === category.path || p.categoryPath.startsWith(category.path + ' › ')))) &&
      // A scanned barcode matches its product exactly.
      (!term || `${p.sku} ${p.name} ${p.nameUr ?? ''} ${p.familyName ?? ''} ${p.brand ?? ''}`.toLowerCase().includes(term)
        || (p.barcodes ?? []).some((c) => c.toLowerCase() === term))) ?? null;
  });

  protected readonly rowId = ({ data }: { data: ProductListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.products, LiveTopics.units], () => this.refresh());
  protected readonly gridContext = { actionsFor: (p: ProductListItem) => this.actionsFor(p) };
  protected readonly columns: ColDef<ProductListItem>[] = [
    { headerName: 'SKU', field: 'sku', minWidth: 110, maxWidth: 150, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Name', field: 'name', minWidth: 200, tooltipField: 'name' },
    {
      headerName: 'Type', colId: 'type', minWidth: 130, maxWidth: 170, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [
        { text: productTypeLabel(data.type), variant: 'info' },
        ...(data.isActive ? [] : [{ text: 'Off', variant: 'neutral' }]),
      ] : []),
    },
    { headerName: 'Category', field: 'categoryPath', minWidth: 150, tooltipField: 'categoryPath' },
    { headerName: 'Family', field: 'familyName', minWidth: 140 },
    { headerName: 'Brand', field: 'brand', minWidth: 110 },
    { headerName: 'Vendor', field: 'preferredVendorName', minWidth: 140, tooltipField: 'preferredVendorName', headerTooltip: 'Preferred vendor' },
    {
      headerName: 'Variants', field: 'variantCount', type: 'rightAligned', minWidth: 100, maxWidth: 120, cellClass: 'text-end tabular-nums',
      valueFormatter: ({ value }) => (value ? String(value) : ''), headerTooltip: 'Active colours and sizes',
    },
    { headerName: 'Units', field: 'unitsText', minWidth: 160, tooltipField: 'unitsText', cellClass: 'bidi-ltr' },
    {
      headerName: 'Retail', colId: 'retail', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueGetter: ({ data }) => data?.retailPrice ?? null,
      valueFormatter: ({ value, data }) => (value === null || value === undefined ? '' : `${formatQty(value)} / ${data?.baseUnitCode}`),
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    void this.reload();
    void this.categories.load(this.api.categories());
  }

  protected reload(): Promise<void> {
    return this.products.load(this.api.list());
  }

  protected setGuide(show: boolean): void {
    this.showGuide.set(show);
    localStorage.setItem(GUIDE_KEY, show ? 'shown' : 'hidden');
  }

  protected open(product: ProductListItem): void {
    void this.router.navigate(['/app/products/items', product.id]);
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.products.refresh(this.api.list()), this.categories.refresh(this.api.categories())]);
  }

  private actionsFor(product: ProductListItem): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'View', run: () => this.open(product) }];
    if (this.canPrintLabels())
      actions.push({ label: 'Print barcode', run: () => void this.router.navigate(['/app/products/print-labels'], { queryParams: { source: 'product', id: product.id } }) });
    actions.push({ label: 'Print QR', run: () => void this.prints.printQr(product.id) });
    actions.push({ label: 'Product info print', run: () => void this.prints.printProfile(product.id) });
    if (this.canSeeStock()) actions.push({ label: 'Product ledger', run: () => void this.router.navigate(['/app/stock/on-hand', product.id]) });
    if (this.canManage()) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(product) });
    return actions;
  }

  private async remove(product: ProductListItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `"${product.name}"`,
      description: 'Its units, packings and prices are deleted with it.',
      request: () => this.products.optimistic((rows) => rows.filter((r) => r.id !== product.id), this.api.remove(product.id)),
      success: `${product.name} deleted`,
    });
  }
}
