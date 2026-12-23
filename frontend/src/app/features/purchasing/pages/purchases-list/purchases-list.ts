import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { Permissions } from '../../../../core/permissions/permissions';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { SelectImports } from '../../../../shared/components/select/select';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { PURCHASE_STATUSES, PurchaseListItem, purchaseStatus, PurchaseStatus, PurchasingApi } from '../../data-access/purchasing.api';

/** /app/purchasing/purchases — every purchase: drafts to finish, posted bills with what is still owed, cancelled ones. */
@Component({
  selector: 'app-purchases-list-page',
  imports: [SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Purchases" description="Goods bought from vendors, received into stock, and what is still owed on each bill.">
      <app-live-pulse [at]="updatedAt()" />
      <a hlmBtn routerLink="/app/purchasing/purchases/new" *hasPermission="Permissions.Purchases.Manage">New purchase</a>
    </app-page-header>
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId" [context]="gridContext"
      emptyTitle="No purchases yet" emptyDescription="Enter what you bought: it goes into stock as a batch at its cost, and the vendor's account shows what you owe."
      (retry)="reload()" (rowClicked)="open($event)" (selectionChange)="chosen.set($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search vendor, number, bill…" aria-label="Search purchases"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="purchases-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
          <app-option value="">All statuses</app-option>
          @for (x of statuses; track x.value) {
            <app-option [value]="x.value">{{ x.label }}</app-option>
          }
        </app-select>
      </div>
      @if (canManage() && chosenDrafts().length) {
        <button gridBulk hlmBtn variant="destructive" size="sm" type="button" (click)="removeDrafts()">Delete {{ chosenDrafts().length }} draft{{ chosenDrafts().length === 1 ? '' : 's' }}</button>
      }
      <span gridSummary class="flex gap-4">
        <span>Owed on these <b class="text-foreground">{{ owed() | money }}</b></span>
      </span>
    </app-data-grid>
  `,
})
export class PurchasesListPage {
  private readonly api = inject(PurchasingApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  protected readonly canManage = this.permissions.can(Permissions.Purchases.Manage);
  private readonly canPost = this.permissions.can(Permissions.Purchases.Post);
  protected readonly chosen = signal<PurchaseListItem[]>([]);
  protected readonly chosenDrafts = computed(() => this.chosen().filter((x) => x.status === 'Draft'));
  protected readonly gridContext = { actionsFor: (x: PurchaseListItem) => this.actionsFor(x) };

  protected readonly Permissions = Permissions;
  protected readonly statuses = PURCHASE_STATUSES;
  protected readonly status = signal<PurchaseStatus | null>(null);
  protected readonly search = signal('');
  protected readonly list = new ResourceState<PurchaseListItem[]>();

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return this.list.data()?.filter((p) =>
      !term || `${p.purchaseNo ?? ''} ${p.vendorName} ${p.vendorBillNo ?? ''} ${p.storeName} ${p.voucherNo ?? ''}`.toLowerCase().includes(term)) ?? null;
  });
  protected readonly owed = computed(() => (this.rows() ?? []).reduce((s, p) => s + (p.outstanding ?? 0), 0));

  protected readonly rowId = ({ data }: { data: PurchaseListItem }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.parties, LiveTopics.vouchers], () => this.list.refresh(this.query()));
  protected readonly columns: ColDef<PurchaseListItem>[] = [
    { headerName: 'Number', field: 'purchaseNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium', valueFormatter: ({ value }) => value ?? 'Draft' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Vendor', field: 'vendorName', minWidth: 180 },
    { headerName: 'Bill no', field: 'vendorBillNo', minWidth: 100, maxWidth: 150, cellClass: 'bidi-ltr', valueFormatter: ({ value }) => value ?? '—' },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        const s = purchaseStatus(data.status);
        const overdue = data.status === 'Posted' && (data.outstanding ?? 0) > 0 && data.dueDate !== null && data.dueDate < today();
        return [overdue ? { text: 'Overdue', variant: 'danger' } : { text: s.label, variant: s.variant }];
      },
    },
    { headerName: 'Store', field: 'storeName', minWidth: 130 },
    {
      headerName: 'Total', field: 'total', type: 'rightAligned', minWidth: 130, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    {
      headerName: 'Owed', field: 'outstanding', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false)),
    },
    { headerName: 'Due', field: 'dueDate', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    effect(() => {
      this.status();
      untracked(() => void this.reload());
    });
  }

  protected reload(): Promise<void> {
    return this.list.load(this.query());
  }

  protected open(p: PurchaseListItem): void {
    void this.router.navigate(['/app/purchasing/purchases', p.id]);
  }

  /** A draft is edited or deleted; a posted purchase is cancelled on its page (stock and vouchers go back), never changed in place. */
  private actionsFor(x: PurchaseListItem): RowAction[] {
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(x) }];
    if (x.status === 'Draft' && this.canManage()) {
      actions.push({ label: 'Edit', run: () => void this.router.navigate(['/app/purchasing/purchases', x.id, 'edit']) });
      actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(x) });
    }
    if (x.status === 'Posted' && this.canPost()) {
      actions.push({ label: 'Cancel…', destructive: true, run: () => void this.router.navigate(['/app/purchasing/purchases', x.id], { fragment: 'cancel' }) });
    }
    return actions;
  }

  private async remove(x: PurchaseListItem): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `the draft for ${x.vendorName}`,
      request: () => this.api.remove(x.id),
      success: 'Draft deleted',
    });
    if (deleted) void this.reload();
  }

  /** One confirm, then each draft in turn; a draft that fails (posted meanwhile) is reported and the rest still go. */
  protected async removeDrafts(): Promise<void> {
    const drafts = this.chosenDrafts();
    const ok = await this.confirm.ask({
      title: `Delete ${drafts.length} draft${drafts.length === 1 ? '' : 's'}?`,
      description: 'Only drafts are deleted; posted rows you chose stay. This cannot be undone.',
      confirmLabel: 'Delete', destructive: true,
    });
    if (!ok) return;
    let done = 0;
    for (const d of drafts) {
      try {
        await firstValueFrom(this.api.remove(d.id));
        done++;
      } catch (error) {
        toastError(error);
      }
    }
    if (done) toast.success(`${done} draft${done === 1 ? '' : 's'} deleted`);
    void this.reload();
  }

  private query() {
    return this.api.purchases({ status: this.status() });
  }
}
