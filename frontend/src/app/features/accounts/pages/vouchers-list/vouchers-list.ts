import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown } from '@ng-icons/lucide';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { Permissions } from '../../../../core/permissions/permissions';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { allPages } from '../../../../shared/components/data-grid/list-export';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { DateRange, DateSpan, thisMonth } from '../../components/date-range/date-range';
import { AccountsApi } from '../../data-access/accounts.api';
import { VoucherRow } from '../../data-access/accounts.models';
import { CHEQUE_VOUCHERS, formatAmount, VOUCHER_KINDS, VOUCHER_TYPES, voucherLabel } from '../../util/accounts.util';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const PAGE_SIZE = 50;

/** /app/accounts/transactions/vouchers — every voucher of the visible branches (the day book). */
@Component({
  selector: 'app-vouchers-list-page',
  imports: [ShortcutKey, 
    NgIcon, HlmButtonImports, HlmDropdownMenuImports, HlmInputImports, SelectImports, HasPermissionDirective, DataGrid, DateRange,
    LivePulse, PageHeader, Pager,
  ],
  providers: [provideIcons({ lucideChevronDown })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Vouchers" description="Receipts, payments, transfers and journal entries. Posted vouchers are reversed, never edited.">
      <app-live-pulse [at]="updatedAt()" />
      <ng-container *hasPermission="Permissions.Vouchers.Create">
        <button appShortcut="alt+n" hlmBtn type="button" [hlmDropdownMenuTrigger]="menu" align="end">New voucher <ng-icon name="lucideChevronDown" /></button>
        <ng-template #menu>
          <hlm-dropdown-menu class="w-72">
            @for (k of kinds; track k.type) {
              <button hlmDropdownMenuItem (triggered)="create(k.slug)">
                <span class="flex flex-col items-start"><span>{{ k.label }}</span><span class="text-muted-foreground text-xs">{{ k.hint }}</span></span>
              </button>
            }
            <div hlmDropdownMenuSeparator></div>
            @for (k of chequeKinds; track k.type) {
              <button hlmDropdownMenuItem (triggered)="cheque(k.direction)">
                <span class="flex flex-col items-start"><span>{{ k.label }}</span><span class="text-muted-foreground text-xs">{{ k.hint }}</span></span>
              </button>
            }
          </hlm-dropdown-menu>
        </ng-template>
      </ng-container>
    </app-page-header>
    <app-data-grid [prefetch]="prefetch" serverPaged [search]="false" [exportRows]="allRows" [rows]="vouchers.data()?.items ?? null" [columns]="columns" [loading]="vouchers.loading()" [error]="vouchers.error()"
      [rowId]="rowId" [context]="gridContext" emptyTitle="No vouchers in this period" (retry)="load()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Voucher no, narration…" aria-label="Search vouchers"
          [value]="search()" (change)="search.set($any($event.target).value)" />
        <app-select selectId="voucher-type" class="w-full sm:w-44" aria-label="Type" [value]="type()" (valueChange)="type.set($any($event) ?? '')">
          <app-option value="">All types</app-option>
          @for (k of types; track k.type) {
            <app-option [value]="k.type">{{ k.label }}</app-option>
          }
        </app-select>
        <app-date-range [(span)]="span" />
      </div>
    </app-data-grid>
    @if (vouchers.data(); as d) {
      <app-pager [page]="page()" [pageSize]="pageSize" [total]="d.total" (pageChange)="page.set($event)" />
    }
  `,
})
export class VouchersListPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly branch = inject(BranchStore).selected;
  private readonly canReverse = inject(PermissionService).can(Permissions.Vouchers.Reverse);
  protected readonly gridContext = { actionsFor: (v: VoucherRow) => this.actionsFor(v) };

  protected readonly Permissions = Permissions;
  protected readonly kinds = VOUCHER_KINDS;
  protected readonly chequeKinds = CHEQUE_VOUCHERS;
  protected readonly types = VOUCHER_TYPES;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly span = signal<DateSpan>(thisMonth());
  protected readonly type = signal('');
  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly vouchers = new ResourceState<{ items: VoucherRow[]; total: number }>();
  protected readonly rowId = ({ data }: { data: VoucherRow }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers], () => this.vouchers.refresh(this.request()));
  protected readonly columns: ColDef<VoucherRow>[] = [
    { headerName: 'Date', colId: 'date', maxWidth: 130, valueGetter: ({ data }) => formatAppDate(data?.date) },
    { headerName: 'Voucher', field: 'voucherNo', minWidth: 150, cellClass: 'bidi-ltr' },
    { headerName: 'Type', colId: 'type', minWidth: 150, valueGetter: ({ data }) => voucherLabel(data?.voucherType ?? '') },
    { headerName: 'Narration', field: 'narration', minWidth: 200 },
    { headerName: 'Branch', field: 'branchName' },
    { headerName: 'Amount', field: 'amount', type: 'numericColumn', cellClass: 'tabular-nums', valueFormatter: ({ value }) => formatAmount(value) },
    {
      headerName: 'Status', colId: 'status', maxWidth: 150, cellRenderer: BadgeCell,
      valueGetter: ({ data }) => data?.status === 'Reversed' ? { text: 'Reversed', variant: 'warning' } : data?.isReversal ? { text: 'Reversal', variant: 'info' } : { text: 'Posted', variant: 'success' },
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  /** Resting on a row reads its document into the cache: the click opens it at once. */
  protected readonly prefetch = (row: { id: string }) => this.api.voucher(row.id);

  constructor() {
    effect(() => {   // a changed filter starts on the first page
      this.span();
      this.type();
      this.search();
      this.branch();
      untracked(() => this.page.set(1));
    });
    effect(() => {
      this.branch();
      void this.vouchers.refresh(this.request());
    });
  }

  protected load(): Promise<void> {
    return this.vouchers.load(this.request());
  }

  protected create(slug: string): void {
    void this.router.navigate(['/app/accounts/transactions/vouchers/new', slug]);
  }

  protected cheque(direction: 'received' | 'issued'): void {
    void this.router.navigate(['/app/accounts/cash-bank/cheques/new', direction]);
  }

  protected open(v: VoucherRow): void {
    void this.router.navigate(['/app/accounts/transactions/vouchers', v.id]);
  }

  /** A posted voucher is reversed, never edited or deleted: the books keep both. The page says if this one can be. */
  private actionsFor(v: VoucherRow): RowAction[] {
    const actions: RowAction[] = [{ label: 'View', run: () => this.open(v) }];
    if (v.status === 'Posted' && !v.isReversal && this.canReverse()) {
      actions.push({ label: 'Reverse…', destructive: true, run: () => void this.router.navigate(['/app/accounts/transactions/vouchers', v.id], { fragment: 'reverse' }) });
    }
    return actions;
  }

  /** Export: every voucher of these filters, not only this page. */
  protected readonly allRows = () => allPages((page, pageSize) => this.request(page, pageSize));

  private request(page = this.page(), pageSize = PAGE_SIZE) {
    return this.api.vouchers({ ...this.span(), type: this.type(), search: this.search().trim(), page, pageSize });
  }
}
