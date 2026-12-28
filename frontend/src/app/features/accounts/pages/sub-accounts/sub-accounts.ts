import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEllipsis } from '@ng-icons/lucide';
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
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { ChartNode } from '../../data-access/accounts.models';
import { formatSide, headRows, typeLabel } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * /app/accounts/chart/sub-accounts?head=… — the accounts under one head (or all of them), with their balances. Like
 * eas-accounts' Sub Accounts: choose the head, see its accounts, open a statement, add the next one.
 */
@Component({
  selector: 'app-sub-accounts-page',
  imports: [ShortcutKey, NgScrollbar, HlmScrollAreaImports, 
    RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmDropdownMenuImports, HlmInputImports, HlmSkeletonImports,
    HlmTableImports, EmptyState, EntitySelect, LivePulse, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideEllipsis })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Sub accounts" description="The accounts money is posted to, filed under their heads. Dr = they owe you / you hold it.">
      <app-live-pulse [at]="updatedAt()" />
      @if (canManage()) {
        <a appShortcut="alt+n" hlmBtn routerLink="/app/accounts/chart/sub-accounts/new" [queryParams]="headId() ? { head: headId() } : {}">New sub account</a>
      }
    </app-page-header>

    <div class="flex flex-wrap items-end gap-3">
      <div class="flex w-full flex-col gap-1.5 sm:w-96">
        <label class="text-sm font-medium" for="sub-head">Head</label>
        <app-entity-select inputId="sub-head" noun="head" placeholder="All heads" searchPlaceholder="Search heads…"
          [options]="headOptions()" [value]="headId()" (valueChange)="pickHead($event)" />
      </div>
      @if (headId()) {
        <button hlmBtn variant="ghost" size="sm" type="button" (click)="pickHead(null)">Show all</button>
      }
      <input hlmInput type="search" class="w-full sm:ms-auto sm:w-64" placeholder="Search code or title…" aria-label="Search sub accounts"
        [value]="search()" (input)="search.set($any($event.target).value)" />
      <label class="flex items-center gap-2 text-sm">
        <hlm-checkbox inputId="sub-inactive" [checked]="showInactive()" (checkedChange)="showInactive.set($event)" />
        Show inactive
      </label>
    </div>

    @if (head(); as h) {
      <section hlmCard class="flex-row flex-wrap items-center gap-x-8 gap-y-2 px-6 py-4">
        <div class="flex flex-col">
          <span class="text-muted-foreground text-xs">Head</span>
          <span class="font-medium">{{ h.node.name }} <span class="text-muted-foreground text-xs tabular-nums">{{ h.node.code }}</span></span>
        </div>
        <div class="flex flex-col">
          <span class="text-muted-foreground text-xs">Kind</span>
          <span>{{ h.node.type === 'General' ? 'General' : typeLabel(h.node.type) }}</span>
        </div>
        <div class="flex flex-col">
          <span class="text-muted-foreground text-xs">Accounts</span>
          <span class="tabular-nums">{{ h.accounts }}</span>
        </div>
        <div class="flex flex-col">
          <span class="text-muted-foreground text-xs">Balance</span>
          <span class="font-medium tabular-nums">{{ formatSide(h.node.balance) }}</span>
        </div>
        @if (canManage()) {
          <a hlmBtn variant="outline" size="sm" class="ms-auto" [routerLink]="['/app/accounts/chart/heads', h.node.id]">Edit head</a>
        }
      </section>
    }

    @if (chart.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the accounts" [description]="message">
        <button hlmBtn variant="outline" type="button" (click)="reload()">Try again</button>
      </app-empty-state>
    } @else if (chart.data()) {
      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh class="hidden md:table-cell">Code</th>
                <th hlmTh>Title</th>
                @if (!headId()) {
                  <th hlmTh class="hidden lg:table-cell">Head</th>
                }
                <th hlmTh class="text-end">Balance</th>
                <th hlmTh class="w-12"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (a of rows(); track a.node.id) {
                <tr hlmTr [class.opacity-60]="!a.node.isActive">
                  <td hlmTd class="text-muted-foreground hidden tabular-nums md:table-cell">{{ a.node.code }}</td>
                  <td hlmTd>
                    <span class="flex flex-wrap items-center gap-2">
                      {{ a.node.name }}
                      @if (a.node.nameUr) {
                        <span class="text-muted-foreground text-xs" lang="ur" dir="rtl">{{ a.node.nameUr }}</span>
                      }
                      @if (a.node.partyId) {
                        <app-status-badge variant="info" text="Party" />
                      }
                      @if (a.node.isFrozen) {
                        <app-status-badge variant="warning" text="Frozen" />
                      }
                      @if (!a.node.isActive) {
                        <app-status-badge variant="neutral" text="Inactive" />
                      }
                    </span>
                  </td>
                  @if (!headId()) {
                    <td hlmTd class="text-muted-foreground hidden lg:table-cell">{{ a.head }}</td>
                  }
                  <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ formatSide(a.node.balance) }}</td>
                  <td hlmTd>
                    @if (actionsFor(a.node); as actions) {
                      @if (actions.length) {
                        <button hlmBtn variant="ghost" size="icon-sm" type="button" [hlmDropdownMenuTrigger]="menu" align="end" [attr.aria-label]="'Actions for ' + a.node.name">
                          <ng-icon name="lucideEllipsis" />
                        </button>
                        <ng-template #menu>
                          <hlm-dropdown-menu class="w-48">
                            @for (x of actions; track x.label) {
                              <button hlmDropdownMenuItem [variant]="x.destructive ? 'destructive' : 'default'" (triggered)="x.run()">{{ x.label }}</button>
                            }
                          </hlm-dropdown-menu>
                        </ng-template>
                      }
                    }
                  </td>
                </tr>
              } @empty {
                <tr hlmTr>
                  <td hlmTd [attr.colspan]="headId() ? 4 : 5" class="text-muted-foreground py-8 text-center">
                    {{ headId() ? 'No account under this head yet.' : 'No account matches.' }}
                  </td>
                </tr>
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
export class SubAccountsPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);
  private readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  private readonly branch = inject(BranchStore).selected;

  /** ?head= from the URL. */
  readonly head_ = input<string | undefined>(undefined, { alias: 'head' });

  protected readonly canManage = this.permissions.can(Permissions.Accounts.Manage);
  protected readonly formatSide = formatSide;
  protected readonly typeLabel = typeLabel;
  protected readonly chart = new ResourceState<ChartNode[]>();
  protected readonly headId = signal<string | null>(null);
  protected readonly search = signal('');
  protected readonly showInactive = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts, LiveTopics.parties, LiveTopics.vouchers], () => this.chart.refresh(this.api.chart()));

  private readonly heads = computed(() => headRows(this.chart.data() ?? []));
  protected readonly head = computed(() => this.heads().find((h) => h.node.id === this.headId()) ?? null);
  protected readonly headOptions = computed<EntityOption[]>(() =>
    this.heads()
      .filter((h) => h.node.isActive || h.node.id === this.headId())
      .map((h) => ({ id: h.node.id, label: h.node.name, hint: `${h.node.code} · ${h.node.type === 'General' ? h.path : typeLabel(h.node.type)}` })),
  );

  protected readonly rows = computed(() => {
    const nodes = this.chart.data() ?? [];
    const names = new Map(nodes.map((n) => [n.id, n.name]));
    const term = this.search().trim().toLowerCase();
    return nodes
      .filter((n) => n.isPostable && (this.showInactive() || n.isActive))
      .filter((n) => !this.headId() || n.parentId === this.headId())
      .filter((n) => !term || `${n.code} ${n.name} ${n.nameUr ?? ''}`.toLowerCase().includes(term))
      .map((node) => ({ node, head: names.get(node.parentId ?? '') ?? '' }));
  });

  constructor() {
    effect(() => {
      const head = this.head_() ?? null;
      untracked(() => this.headId.set(head));
    });
    effect(() => {
      this.branch();   // balances follow the top-bar branch
      void this.reload();
    });
  }

  protected reload(): Promise<void> {
    return this.chart.refresh(this.api.chart());
  }

  /** Keeps the head in the URL, so back and a shared link land on the same list. */
  protected pickHead(id: string | null): void {
    this.headId.set(id);
    void this.router.navigate([], { queryParams: { head: id }, replaceUrl: true });
  }

  protected actionsFor(node: ChartNode): RowAction[] {
    const go = (path: unknown[]) => void this.router.navigate(path);
    const actions: RowAction[] = [];
    if (this.canLedger()) actions.push({ label: 'Statement', run: () => go(['/app/accounts/transactions/ledger', node.id]) });
    if (node.partyId) actions.push({ label: 'Open party', run: () => go(['/app/accounts/chart/parties', node.partyId]) });
    else if (this.canManage()) {
      actions.push({ label: 'Edit', run: () => go(['/app/accounts/chart', node.id]) });
      if (!node.isSystem) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(node) });
    }
    return actions;
  }

  private async remove(node: ChartNode): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `account "${node.name}"`,
      description: 'Accounts with ledger entries cannot be deleted — deactivate them instead.',
      request: () => this.api.deleteAccount(node.id),
      success: `${node.name} deleted`,
    });
    if (deleted) void this.reload();
  }
}
