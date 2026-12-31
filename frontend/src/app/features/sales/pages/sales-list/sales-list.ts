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
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { allPages } from '../../../../shared/components/data-grid/list-export';
import { Pager } from '../../../../shared/components/pager/pager';
import { debounced } from '../../../../shared/util/debounced';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { SALE_KINDS, SALE_STATUSES, SaleKind, SaleListItem, saleStatus, SaleStatus, SalesApi } from '../../data-access/sales.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const PAGE_SIZE = 50;
const amount = ({ value }: { value: number | null | undefined }) => (value === null || value === undefined ? '—' : formatMoney(value, '', false));

/**
 * /app/sales/invoices — every sale invoice: drafts to finish, posted ones with profit and what is still to come in, cancelled ones.
 * /app/sales/returns — the same for sales returns (goods back, the customer credited).
 */
@Component({
  selector: 'app-sales-list-page',
  imports: [ShortcutKey, SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, MoneyPipe, PageHeader, Pager],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header [title]="k().title" [description]="isReturn() ? 'Goods customers sent back: into the batches they were sold from, at their cost, and the customer credited.'
      : 'Goods sold out of stock, the profit on each invoice, and what customers still owe on it.'">
      <app-live-pulse [at]="updatedAt()" />
      <a appShortcut="alt+n" hlmBtn [routerLink]="[k().base, 'new']" *hasPermission="Permissions.Sales.Manage" data-testid="sales-new">{{ k().newTitle }}</a>
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" serverPaged [search]="false" [exportRows]="allRows" [rows]="rows()" [columns]="columns()" [loading]="list.loading()" [error]="list.error()" [rowId]="rowId" [context]="gridContext"
      [emptyTitle]="k().empty" [emptyDescription]="isReturn() ? 'Open a posted invoice and choose Return goods, or start a new return here.'
        : 'Make an invoice: the goods leave stock at their cost and the customer’s account shows what they owe.'"
      (retry)="reload()" (rowClicked)="open($event)" (selectionChange)="chosen.set($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search customer, number…" aria-label="Search sales"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="sales-status" class="w-full sm:w-44" aria-label="Status" [value]="status() ?? ''" (valueChange)="status.set($any($event) || null)">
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
        @if (isReturn()) {
          <span>Credited <b class="text-foreground">{{ credited() | money }}</b></span>
        } @else {
          <span>Profit <b class="text-foreground">{{ profit() | money }}</b></span>
          <span>To receive <b class="text-foreground">{{ owed() | money }}</b></span>
        }
      </span>
    </app-data-grid>
    @if (list.data(); as d) {
      <app-pager [page]="page()" [pageSize]="pageSize" [total]="d.total" (pageChange)="page.set($event)" />
    }
  `,
})
export class SalesListPage {
  private readonly api = inject(SalesApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  /** From the route: invoices or returns. */
  readonly saleKind = input<SaleKind>('Invoice');
  protected readonly k = computed(() => SALE_KINDS[this.saleKind()]);
  protected readonly isReturn = computed(() => this.saleKind() === 'Return');
  protected readonly canManage = this.permissions.can(Permissions.Sales.Manage);
  private readonly canPost = this.permissions.can(Permissions.Sales.Post);
  protected readonly chosen = signal<SaleListItem[]>([]);
  protected readonly chosenDrafts = computed(() => this.chosen().filter((x) => x.status === 'Draft'));
  protected readonly gridContext = { actionsFor: (x: SaleListItem) => this.actionsFor(x) };

  protected readonly Permissions = Permissions;
  protected readonly statuses = SALE_STATUSES;
  protected readonly status = signal<SaleStatus | null>(null);
  protected readonly search = signal('');
  /** The server searches once typing pauses, not on every key. */
  private readonly term = debounced(this.search, 300);
  protected readonly pageSize = PAGE_SIZE;
  protected readonly page = signal(1);
  protected readonly list = new ResourceState<{ items: SaleListItem[]; total: number }>();

  protected readonly rows = computed(() => this.list.data()?.items ?? null);
  protected readonly owed = computed(() => (this.rows() ?? []).reduce((s, x) => s + (x.outstanding ?? 0), 0));
  protected readonly profit = computed(() => (this.rows() ?? []).reduce((s, x) => s + (x.profit ?? 0), 0));
  protected readonly credited = computed(() => (this.rows() ?? []).filter((x) => x.status === 'Posted').reduce((s, x) => s - x.total, 0));

  protected readonly rowId = ({ data }: { data: SaleListItem }) => data.id;
  // A sale, payment or party changed: re-read the page on screen (50 rows), so its order and totals stay right.
  protected readonly updatedAt = liveRefresh([LiveTopics.sales, LiveTopics.parties, LiveTopics.vouchers], () => this.list.refresh(this.query()));
  /** A return list has no profit or receivable columns: it shows what each one credited. */
  protected readonly columns = computed<ColDef<SaleListItem>[]>(() => {
    if (!this.isReturn()) return this.allColumns;
    return this.allColumns.filter((c) => !['profit', 'outstanding', 'dueDate'].includes(c.field as string)).map((c) => c.field === 'total'
      ? { ...c, headerName: 'Credited', valueFormatter: (p) => amount({ value: p.value === null || p.value === undefined ? p.value : -p.value }) } : c);
  });
  private readonly allColumns: ColDef<SaleListItem>[] = [
    { headerName: 'Number', field: 'invoiceNo', minWidth: 140, maxWidth: 180, cellClass: 'bidi-ltr font-medium', valueFormatter: ({ value }) => value ?? 'Draft' },
    { headerName: 'Date', field: 'date', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '') },
    { headerName: 'Customer', field: 'customerName', minWidth: 180 },
    {
      headerName: 'Status', colId: 'status', minWidth: 110, maxWidth: 140, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => {
        if (!data) return [];
        const s = saleStatus(data.status);
        const overdue = data.status === 'Posted' && (data.outstanding ?? 0) > 0 && data.dueDate !== null && data.dueDate < today();
        return [overdue ? { text: 'Overdue', variant: 'danger' } : { text: s.label, variant: s.variant }];
      },
    },
    { headerName: 'Store', field: 'storeName', minWidth: 130 },
    { headerName: 'Total', field: 'total', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums', valueFormatter: amount },
    {
      headerName: 'Profit', field: 'profit', type: 'rightAligned', minWidth: 110, valueFormatter: amount,
      cellClass: ({ value }) => `text-end bidi-ltr tabular-nums${(value ?? 0) < 0 ? ' text-destructive' : ''}`,
    },
    {
      headerName: 'To receive', field: 'outstanding', type: 'rightAligned', minWidth: 120, cellClass: 'text-end bidi-ltr tabular-nums',
      valueFormatter: (p) => (p.data && !p.data.customerPartyId ? '—' : amount(p)),   // a walk-in pays on the spot
    },
    { headerName: 'Due', field: 'dueDate', minWidth: 110, maxWidth: 140, valueFormatter: ({ value }) => (value ? formatAppDate(value) : '—') },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  /** Resting on a row reads its document into the cache: the click opens it at once. */
  protected readonly prefetch = (row: { id: string }) => this.api.invoice(row.id);

  constructor() {
    effect(() => {   // a changed filter starts on the first page
      this.status();
      this.saleKind();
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

  protected open(s: SaleListItem): void {
    void this.router.navigate([SALE_KINDS[s.kind].base, s.id]);
  }

  /** A draft is edited or deleted; a posted sale is cancelled on its page (stock and vouchers go back), never changed in place. */
  private actionsFor(x: SaleListItem): RowAction[] {
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(x) }];
    if (x.status === 'Draft' && this.canManage()) {
      actions.push({ label: 'Edit', run: () => void this.router.navigate([SALE_KINDS[x.kind].base, x.id, 'edit']) });
      actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(x) });
    }
    if (x.status === 'Posted' && x.kind === 'Invoice' && this.canManage()) {
      actions.push({ label: 'Return goods', run: () => void this.router.navigate([SALE_KINDS.Return.base, 'new'], { queryParams: { from: x.id } }) });
    }
    if (x.status === 'Posted' && this.canPost()) {
      actions.push({ label: 'Cancel…', destructive: true, run: () => void this.router.navigate([SALE_KINDS[x.kind].base, x.id], { fragment: 'cancel' }) });
    }
    return actions;
  }

  private async remove(x: SaleListItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `the draft for ${x.customerName}`,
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

  /** Export: every sale of these filters, not only this page. */
  protected readonly allRows = () => allPages((page, pageSize) => this.query(page, pageSize));

  private query(page = this.page(), pageSize = PAGE_SIZE) {
    return this.api.invoices({ status: this.status(), kind: this.saleKind(), search: this.term().trim(), page, pageSize });
  }
}
