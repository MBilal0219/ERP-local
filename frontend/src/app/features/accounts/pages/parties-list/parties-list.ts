import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { SelectImports } from '../../../../shared/components/select/select';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { Party, PartyType } from '../../data-access/accounts.models';
import { formatSide, PARTY_TYPES, partyLabel } from '../../util/accounts.util';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** /app/accounts/chart/parties — customers, vendors, employees … with their live balance. */
@Component({
  selector: 'app-parties-list-page',
  imports: [ShortcutKey, SelectImports, RouterLink, HlmButtonImports, HlmInputImports, HasPermissionDirective, DataGrid, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Parties" description="Customers, vendors, employees and everyone else you owe or who owes you. Dr = they owe you.">
      <app-live-pulse [at]="updatedAt()" />
      <a appShortcut="alt+n" hlmBtn routerLink="/app/accounts/chart/parties/new" [queryParams]="role() ? { type: role() } : {}" *hasPermission="Permissions.Parties.Manage">New party</a>
    </app-page-header>
    <app-data-grid [search]="false" [rows]="rows()" [columns]="columns" [loading]="parties.loading()" [error]="parties.error()" [context]="gridContext"
      [rowId]="rowId" emptyTitle="No parties" emptyDescription="Add a customer or vendor; its ledger account is created with it."
      (retry)="reload()" (rowClicked)="open($event)">
      <div gridFilters class="contents">
        <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search name, phone, city…" aria-label="Search parties"
          [value]="search()" (input)="search.set($any($event.target).value)" />
        <app-select selectId="parties-role" class="w-full sm:w-44" aria-label="Type" [value]="role() ?? ''" (valueChange)="role.set($any($event) || null)">
          <app-option value="">All parties</app-option>
          @for (x of types; track x.type) {
            <app-option [value]="x.type">{{ x.label }}</app-option>
          }
        </app-select>
      </div>
    </app-data-grid>
  `,
})
export class PartiesListPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  private readonly canManage = this.permissions.can(Permissions.Parties.Manage);
  private readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  private readonly branch = inject(BranchStore).selected;

  protected readonly Permissions = Permissions;
  protected readonly types = PARTY_TYPES;
  protected readonly role = signal<PartyType | null>(null);
  protected readonly search = signal('');
  protected readonly parties = new ResourceState<Party[]>();
  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    const role = this.role();
    return (this.parties.data() ?? null)?.filter((p) =>
      (!role || p.roles.includes(role)) && (!term || `${p.code} ${p.name} ${p.nameUr ?? ''} ${p.phone ?? ''} ${p.city ?? ''} ${p.headName}`.toLowerCase().includes(term))) ?? null;
  });
  protected readonly rowId = ({ data }: { data: Party }) => data.id;
  protected readonly updatedAt = liveRefresh([LiveTopics.parties, LiveTopics.vouchers], () => this.parties.refresh(this.api.parties()));
  protected readonly gridContext = { actionsFor: (p: Party) => this.actionsFor(p) };
  protected readonly columns: ColDef<Party>[] = [
    { headerName: 'Code', field: 'code', maxWidth: 120 },
    { headerName: 'Name', field: 'name', minWidth: 180 },
    {
      headerName: 'Type', colId: 'roles', minWidth: 170, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => [
        ...(data?.roles ?? []).map((r) => ({ text: partyLabel(r), variant: 'info' })),
        ...(data && !data.isActive ? [{ text: 'Inactive', variant: 'neutral' }] : []),
      ],
    },
    { headerName: 'Head', field: 'headName', minWidth: 150 },
    { headerName: 'Phone', field: 'phone', cellClass: 'bidi-ltr' },
    { headerName: 'City', field: 'city' },
    { headerName: 'Balance', field: 'balance', type: 'numericColumn', minWidth: 150, cellClass: 'tabular-nums', valueFormatter: ({ value }) => formatSide(value) },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    effect(() => {
      this.branch();
      void this.parties.refresh(this.api.parties());
    });
  }

  protected reload(): Promise<void> {
    return this.parties.load(this.api.parties());
  }

  protected open(party: Party): void {
    void this.router.navigate(['/app/accounts/chart/parties', party.id]);
  }

  private actionsFor(party: Party): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'View', run: () => this.open(party) }];
    if (this.canLedger()) actions.push({ label: 'Ledger', run: () => void this.router.navigate(['/app/accounts/transactions/ledger', party.ledgerAccountId]) });
    if (this.canManage()) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(party) });
    return actions;
  }

  private async remove(party: Party): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `"${party.name}"`,
      description: 'Its ledger account is deleted too. A party with ledger entries cannot be deleted — deactivate it instead.',
      request: () => this.parties.optimistic((rows) => rows.filter((r) => r.id !== party.id), this.api.deleteParty(party.id)),
      success: `${party.name} deleted`,
    });
  }
}
