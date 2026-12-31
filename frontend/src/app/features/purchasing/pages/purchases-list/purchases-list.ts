import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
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
import { allPages } from '../../../../shared/components/data-grid/list-export';
import { Pager } from '../../../../shared/components/pager/pager';
import { debounced } from '../../../../shared/util/debounced';

const PAGE_SIZE = 50;
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { PURCHASE_KINDS, PURCHASE_STATUSES, PurchaseKind, PurchaseListItem, purchaseStatus, PurchaseStatus, PurchasingApi } from '../../data-access/purchasing.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * /app/purchasing/purchases, /grns and /bills — the documents of one kind: drafts to finish, posted ones (a bill with what is still
 * owed, a GRN with whether it is billed), cancelled ones.
 */
@Component({
  selector: 'app-purchases-list-page',
  imports: [ShortcutKey, SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="meta().title" [description]="text().description">
      <app-live-pulse [at]="updatedAt()" />
      @if (kind() === 'Grn') {
        <a hlmBtn variant="outline" routerLink="/app/purchasing/orders" *hasPermission="Permissions.Purchases.View">Receive on an order</a>
      }
      <a appShortcut="alt+n" hlmBtn [routerLink]="[meta().base, 'new']" *hasPermission="Permissions.Purchases.Manage">New {{ meta().noun }}</a>
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" serverPaged [search]="false" [exportRows]="allRows" [rows]="rows()" [columns]="columns()" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId" [context]="gridContext"
      [emptyTitle]="text().emptyTitle" [emptyDescription]="text().emptyDescription"
      (retry)="reload()" (rowClicked)="open($event)" (selectionChange)="chosen.set($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search vendor, number, bill…" [attr.aria-label]="'Search ' + meta().title"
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
        @if (kind() === 'Grn') {
          <span>Not billed <b class="text-foreground">{{ unbilledCount() }}</b></span>
        } @else if (kind() === 'Return') {
          <span>Sent back <b class="text-foreground">{{ returnedValue() | money }}</b></span>
        } @else {
          <span>Owed <b class="text-foreground">{{ owed() | money }}</b></span>
        }
      </span>
    </app-data-grid>
    @if (list.data(); as d) {
      <app-pager [page]="page()" [pageSize]="pageSize" [total]="d.total" (pageChange)="page.set($event)" />
    }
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

  /** From the route: which kind of document this list shows. */
  readonly kind = input<PurchaseKind>('Direct');
  protected readonly meta = computed(() => PURCHASE_KINDS[this.kind()]);
  protected readonly text = computed(() => ({
    Direct: {
      description: 'Goods and the vendor’s bill on one screen: into stock at their cost, and what is still owed on each.',
      emptyTitle: 'No purchases yet',
      emptyDescription: 'Enter what you bought: it goes into stock as a batch at its cost, and the vendor’s account shows what you owe.',
    },
    Grn: {
      description: 'Goods that came in, counted and weighed, before or without their bill. Each GRN later goes on a purchase bill.',
      emptyTitle: 'No goods received yet',
      emptyDescription: 'When a vendor’s goods arrive, enter a GRN: the stock comes in at once, and the bill follows when it comes.',
    },
    Bill: {
      description: 'Vendors’ bills for goods already received on GRNs: what each vendor is owed.',
      emptyTitle: 'No purchase bills yet',
      emptyDescription: 'When a vendor’s bill comes, open its GRN and choose Make bill, or start a new bill and pick the GRN lines.',
    },
    Return: {
      description: 'GRN / purchase returns: goods sent back to vendors from posted purchases and bills, out of the same lot and off what each vendor is owed.',
      emptyTitle: 'No purchase returns yet',
      emptyDescription: 'When goods go back to a vendor, start a return and pick the lines of the purchase or bill they came on.',
    },
  })[this.kind()]);
  protected readonly returnedValue = computed(() => (this.rows() ?? []).filter((p) => p.status === 'Posted').reduce((s, p) => s + p.total, 0));
  protected readonly unbilledCount = computed(() =>
    (this.rows() ?? []).filter((p) => p.status === 'Posted' && (p.billedLines ?? 0) < p.lineCount).length);

  protected readonly Permissions = Permissions;
  protected readonly statuses = PURCHASE_STATUSES;
  protected readonly status = signal<PurchaseStatus | null>(null);
  protected readonly search = signal('');
  /** The server searches once typing pauses, not on every key. */
  private readonly term = debounced(this.search, 300);
  protected readonly pageSize = PAGE_SIZE;
  protected readonly page = signal(1);
  protected readonly list = new ResourceState<{ items: PurchaseListItem[]; total: number }>();

  protected readonly rows = computed(() => this.list.data()?.items ?? null);
  protected readonly owed = computed(() => (this.rows() ?? []).reduce((s, p) => s + (p.outstanding ?? 0), 0));

  protected readonly rowId = ({ data }: { data: PurchaseListItem }) => data.id;
  // A purchase, payment or party changed: re-read the page on screen (50 rows), so its order and totals stay right.
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.parties, LiveTopics.vouchers], () => this.list.refresh(this.query()));
  protected readonly columns = computed<ColDef<PurchaseListItem>[]>(() =>
    ({ Grn: this.grnColumns, Return: this.returnColumns })[this.kind() as string] ?? this.billColumns);
  private readonly grnColumns: ColDef<PurchaseListItem>[] = [
    { headerName: 'Number', field: 'purchaseNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium', valueFormatter: ({ value }) => value ?? 'Draft' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Vendor', field: 'vendorName', minWidth: 180 },
    { headerName: 'Challan no', field: 'vendorBillNo', minWidth: 100, maxWidth: 150, cellClass: 'bidi-ltr', valueFormatter: ({ value }) => value ?? '—' },
    {
      headerName: 'Status', colId: 'status', minWidth: 130, maxWidth: 170, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        if (data.status !== 'Posted') {
          const s = purchaseStatus(data.status);
          return [{ text: s.label, variant: s.variant }];
        }
        const billed = data.billedLines ?? 0;
        if (billed >= data.lineCount) return [{ text: 'Billed', variant: 'success' }];
        return [{ text: billed ? `${billed} of ${data.lineCount} billed` : 'Not billed', variant: 'warning' }];
      },
    },
    { headerName: 'Store', field: 'storeName', minWidth: 130 },
    { headerName: 'Lines', field: 'lineCount', type: 'rightAligned', minWidth: 80, maxWidth: 100, cellClass: 'text-end tabular-nums' },
    {
      headerName: 'Value', field: 'total', type: 'rightAligned', minWidth: 130, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: ({ value }) => formatMoney(value, '', false),
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];
  private readonly billColumns: ColDef<PurchaseListItem>[] = [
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
  /** A bill's column by its field or id, so the return list follows any change to it. */
  private billColumn(id: string): ColDef<PurchaseListItem> {
    return this.billColumns.find((c) => (c.colId ?? c.field) === id)!;
  }
  private readonly returnColumns: ColDef<PurchaseListItem>[] = [
    this.billColumn('purchaseNo'), this.billColumn('date'), this.billColumn('vendorName'),
    { ...this.billColumn('vendorBillNo'), headerName: 'Debit note' },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [{ text: purchaseStatus(data.status).label, variant: purchaseStatus(data.status).variant }] : []),
    },
    this.billColumn('storeName'),
    { headerName: 'Lines', field: 'lineCount', type: 'rightAligned', minWidth: 80, maxWidth: 100, cellClass: 'text-end tabular-nums' },
    this.billColumn('total'),
    this.billColumn('actions'),
  ];

  /** Resting on a row reads its document into the cache: the click opens it at once. */
  protected readonly prefetch = (row: { id: string }) => this.api.purchase(row.id);

  constructor() {
    effect(() => {   // a changed filter starts on the first page
      this.status();
      this.kind();
      this.term();
      untracked(() => this.page.set(1));
    });
    effect(() => {
      const request = this.query();
      untracked(() => void this.list.refresh(request));
    });
  }

  protected reload(): Promise<void> {
    return this.list.load(this.query());
  }

  protected open(p: PurchaseListItem): void {
    void this.router.navigate([PURCHASE_KINDS[p.kind].base, p.id]);
  }

  /**
   * View, edit and delete sit on every row. A draft is edited or deleted; a posted one is unposted first to edit (vouchers reversed,
   * stock out, same number), and "deleted" by cancelling it on its page. A cancelled one is only viewed.
   */
  private actionsFor(x: PurchaseListItem): RowAction[] {
    const base = PURCHASE_KINDS[x.kind].base;
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(x) }];
    if (x.kind === 'Grn' && x.status === 'Posted' && (x.billedLines ?? 0) < x.lineCount && this.canManage()) {
      actions.push({ label: 'Make bill', run: () => void this.router.navigate([PURCHASE_KINDS.Bill.base, 'new'], { queryParams: { grn: x.id } }) });
    }
    if ((x.kind === 'Direct' || x.kind === 'Bill') && x.status === 'Posted' && this.canManage()) {
      actions.push({ label: 'Return goods', run: () => void this.router.navigate([PURCHASE_KINDS.Return.base, 'new'], { queryParams: { from: x.id } }) });
    }
    if (x.status === 'Draft' && this.canManage()) {
      actions.push({ label: 'Edit', run: () => void this.router.navigate([base, x.id, 'edit']) });
      actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(x) });
    }
    if (x.status === 'Posted' && this.canPost() && this.canManage()) {
      actions.push({ label: 'Unpost and edit', run: () => void this.unpostToEdit(x) });
    }
    if (x.status === 'Posted' && this.canPost()) {
      actions.push({ label: 'Cancel…', destructive: true, run: () => void this.router.navigate([base, x.id], { fragment: 'cancel' }) });
    }
    return actions;
  }

  private async unpostToEdit(x: PurchaseListItem): Promise<void> {
    const m = PURCHASE_KINDS[x.kind];
    const ok = await this.confirm.ask({
      title: `Unpost ${x.purchaseNo} to edit it?`,
      description: x.kind === 'Bill'
        ? 'Its vouchers are reversed and it becomes a draft again, with the same number. Post it again when it is right.'
        : x.kind === 'Return'
          ? 'Its voucher is reversed and the goods come back into stock; it becomes a draft again, with the same number. Post it again when it is right.'
          : 'Its vouchers are reversed and its stock taken out; it becomes a draft again, with the same number. Post it again when it is right.',
      confirmLabel: 'Unpost',
    });
    if (!ok) return;
    try {
      await firstValueFrom(this.api.unpost(x.id));
      toast.success(`${x.purchaseNo} is a draft again`);
      void this.router.navigate([m.base, x.id, 'edit']);
    } catch (error) {
      toastError(error);
    }
  }

  private async remove(x: PurchaseListItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `the draft for ${x.vendorName}`,
      request: () => this.list.optimistic((d) => ({ items: d.items.filter((r) => r.id !== x.id), total: d.total - 1 }), this.api.remove(x.id)),
      success: 'Draft deleted',
    });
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

  /** Export: every document of these filters, not only this page. */
  protected readonly allRows = () => allPages((page, pageSize) => this.query(page, pageSize));

  private query(page = this.page(), pageSize = PAGE_SIZE) {
    return this.api.purchases({ status: this.status(), kind: this.kind(), search: this.term().trim(), page, pageSize });
  }
}
