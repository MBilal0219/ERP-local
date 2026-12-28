import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEllipsis, lucideFolderTree } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { BranchStore } from '../../../../core/company/branch.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountNature, ChartNode } from '../../data-access/accounts.models';
import { formatSide, HeadRow, headRows, NATURE_LABELS, typeLabel } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const NATURES: AccountNature[] = ['Asset', 'Liability', 'Equity', 'Income', 'Expense'];

/**
 * /app/accounts/chart/heads — every head (a group that can hold accounts) with its kind, account count and balance.
 * Same idea as eas-accounts' Account Heads list: pick a head to see or add its sub accounts.
 */
@Component({
  selector: 'app-heads-page',
  imports: [ShortcutKey, NgScrollbar, HlmScrollAreaImports, 
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmDropdownMenuImports, HlmInputImports, HlmSkeletonImports,
    HlmTableImports, HasPermissionDirective, EmptyState, LivePulse, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideEllipsis, lucideFolderTree })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Account heads" description="Sub accounts are created under a head. Its kind decides what goes there: customers, vendors, banks, expenses…">
      <app-live-pulse [at]="updatedAt()" />
      <a appShortcut="alt+n" hlmBtn routerLink="/app/accounts/chart/heads/new" *hasPermission="Permissions.Accounts.Manage">New head</a>
    </app-page-header>

    <div class="flex flex-wrap items-center gap-2">
      <button hlmBtn size="sm" type="button" [variant]="nature() ? 'outline' : 'default'" (click)="nature.set(null)">All</button>
      @for (n of natures; track n) {
        <button hlmBtn size="sm" type="button" [variant]="nature() === n ? 'default' : 'outline'" (click)="nature.set(n)">{{ natureLabels[n] }}</button>
      }
      <input hlmInput type="search" class="w-full sm:ms-auto sm:w-64" placeholder="Search head, code, kind…" aria-label="Search heads"
        [value]="search()" (input)="search.set($any($event.target).value)" />
      <label class="flex items-center gap-2 text-sm">
        <hlm-checkbox inputId="heads-inactive" [checked]="showInactive()" (checkedChange)="showInactive.set($event)" />
        Show inactive
      </label>
    </div>

    @if (chart.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the heads" [description]="message">
        <button hlmBtn variant="outline" type="button" (click)="reload()">Try again</button>
      </app-empty-state>
    } @else if (chart.data()) {
      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh class="hidden md:table-cell">Code</th>
                <th hlmTh>Head</th>
                <th hlmTh class="hidden lg:table-cell">Kind</th>
                <th hlmTh class="text-end">Accounts</th>
                <th hlmTh class="text-end">Balance</th>
                <th hlmTh class="w-12"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (row of rows(); track row.node.id) {
                <tr hlmTr class="hover:bg-muted/50 cursor-pointer" [class.opacity-60]="!row.node.isActive" (click)="open(row.node)">
                  <td hlmTd class="text-muted-foreground hidden tabular-nums md:table-cell">{{ row.node.code }}</td>
                  <td hlmTd>
                    <div class="flex min-w-0 flex-col">
                      <span class="flex flex-wrap items-center gap-2 font-medium">
                        <a class="hover:underline" [routerLink]="['/app/accounts/chart/sub-accounts']" [queryParams]="{ head: row.node.id }" (click)="$event.stopPropagation()">
                          {{ row.node.name }}
                        </a>
                        @if (row.node.nameUr) {
                          <span class="text-muted-foreground text-xs font-normal" lang="ur" dir="rtl">{{ row.node.nameUr }}</span>
                        }
                        @if (!row.node.isActive) {
                          <app-status-badge variant="neutral" text="Inactive" />
                        }
                      </span>
                      <span class="text-muted-foreground truncate text-xs">{{ row.path }}</span>
                    </div>
                  </td>
                  <td hlmTd class="hidden lg:table-cell">
                    <app-status-badge [variant]="row.node.type === 'General' ? 'neutral' : 'info'" [text]="row.node.type === 'General' ? 'General' : typeLabel(row.node.type)" />
                  </td>
                  <td hlmTd class="text-end tabular-nums">{{ row.accounts }}</td>
                  <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ formatSide(row.node.balance) }}</td>
                  <td hlmTd (click)="$event.stopPropagation()">
                    @if (actionsFor(row); as actions) {
                      <button hlmBtn variant="ghost" size="icon-sm" type="button" [hlmDropdownMenuTrigger]="menu" align="end" [attr.aria-label]="'Actions for ' + row.node.name">
                        <ng-icon name="lucideEllipsis" />
                      </button>
                      <ng-template #menu>
                        <hlm-dropdown-menu class="w-52">
                          @for (a of actions; track a.label) {
                            <button hlmDropdownMenuItem (triggered)="a.run()">{{ a.label }}</button>
                          }
                        </hlm-dropdown-menu>
                      </ng-template>
                    }
                  </td>
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="6" class="text-muted-foreground py-8 text-center">No head matches.</td></tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </section>
    } @else {
      <div hlmSkeleton class="h-96 w-full" aria-busy="true"></div>
    }
  `,
})
export class HeadsPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);
  private readonly canManage = this.permissions.can(Permissions.Accounts.Manage);
  private readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  private readonly branch = inject(BranchStore).selected;

  protected readonly Permissions = Permissions;
  protected readonly natures = NATURES;
  protected readonly natureLabels = NATURE_LABELS;
  protected readonly formatSide = formatSide;
  protected readonly typeLabel = typeLabel;
  protected readonly chart = new ResourceState<ChartNode[]>();
  protected readonly nature = signal<AccountNature | null>(null);
  protected readonly search = signal('');
  protected readonly showInactive = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts, LiveTopics.parties, LiveTopics.vouchers], () => this.chart.refresh(this.api.chart()));

  protected readonly rows = computed<HeadRow[]>(() => {
    const term = this.search().trim().toLowerCase();
    return headRows(this.chart.data() ?? []).filter(
      (r) =>
        (this.showInactive() || r.node.isActive) &&
        (!this.nature() || r.node.nature === this.nature()) &&
        (!term || `${r.node.code} ${r.node.name} ${r.node.nameUr ?? ''} ${typeLabel(r.node.type)} ${r.path}`.toLowerCase().includes(term)),
    );
  });

  constructor() {
    effect(() => {
      this.branch();   // balances follow the top-bar branch
      void this.reload();
    });
  }

  protected reload(): Promise<void> {
    return this.chart.refresh(this.api.chart());
  }

  protected open(node: ChartNode): void {
    void this.router.navigate(['/app/accounts/chart/sub-accounts'], { queryParams: { head: node.id } });
  }

  protected actionsFor(row: HeadRow): RowAction[] {
    const go = (path: unknown[], queryParams?: Record<string, string>) => void this.router.navigate(path, { queryParams });
    const actions: RowAction[] = [{ label: 'Sub accounts', run: () => this.open(row.node) }];
    if (this.canManage()) {
      if (row.node.isActive) actions.push({ label: 'New sub account', run: () => go(['/app/accounts/chart/sub-accounts/new'], { head: row.node.id }) });
      actions.push({ label: 'Edit head', run: () => go(['/app/accounts/chart/heads', row.node.id]) });
      if (row.node.isActive) actions.push({ label: 'New head under it', run: () => go(['/app/accounts/chart/heads/new'], { parent: row.node.id }) });
    }
    if (this.canLedger()) actions.push({ label: 'Ledger', run: () => go(['/app/accounts/transactions/ledger', row.node.id]) });
    return actions;
  }
}
