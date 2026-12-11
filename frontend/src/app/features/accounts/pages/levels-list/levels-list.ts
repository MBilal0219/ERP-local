import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountRole, ChartNode } from '../../data-access/accounts.models';
import { chartPaths, ROLE_LABELS, typeLabel } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

export const LEVEL_ROLES: AccountRole[] = ['Category', 'Control', 'MainGroup', 'Group'];
type Status = 'active' | 'inactive' | 'all';

/**
 * /app/accounts/setup/levels?role=… — the hierarchy masters of eas-accounts (categories, controls, main groups,
 * groups): one list per level with its parent and status, search and an active / inactive / all filter.
 */
@Component({
  selector: 'app-levels-list-page',
  imports: [NgScrollbar, HlmScrollAreaImports, 
    RouterLink, HlmButtonImports, HlmCardImports, HlmInputImports, HlmNativeSelectImports, HlmSkeletonImports, HlmTableImports, FormErrorAlert,
    PageHeader, StatusBadge, HlmTabsImports, HlmBadgeImports,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Hierarchy levels" description="The levels of your chart. Accounts are kept in Sub accounts and Parties.">
      <a hlmBtn variant="outline" routerLink="/app/accounts/setup/designer">Structure Designer</a>
      @if (canManage()) {
        <a hlmBtn routerLink="/app/accounts/setup/levels/new" [queryParams]="{ role: role() }">New {{ roleLabels[role()].toLowerCase() }}</a>
      }
    </app-page-header>

    <div hlmTabs [tab]="role()" (tabActivated)="pick($any($event))">
      <div hlmTabsList aria-label="Level">
        @for (r of roles; track r) {
          <button [hlmTabsTrigger]="r">{{ roleLabels[r] }} <span hlmBadge variant="secondary">{{ count(r) }}</span></button>
        }
      </div>
    </div>

    <div class="flex flex-wrap items-center gap-3">
      <input hlmInput type="search" class="w-full sm:w-72" placeholder="Search code, title, parent…" aria-label="Search"
        [value]="search()" (input)="search.set($any($event.target).value)" />
      <hlm-native-select selectId="levels-status" class="w-40" [value]="status()" (valueChange)="status.set($any($event))" aria-label="Status">
        <option hlmNativeSelectOption value="active">Active</option>
        <option hlmNativeSelectOption value="inactive">Inactive</option>
        <option hlmNativeSelectOption value="all">All</option>
      </hlm-native-select>
    </div>

    <app-form-error-alert [message]="error()" title="Could not load" />

    @if (nodes()) {
      <section hlmCard class="py-0">
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Code</th>
                <th hlmTh>Title</th>
                <th hlmTh class="hidden md:table-cell">Parent</th>
                @if (role() === 'Control') {
                  <th hlmTh class="hidden lg:table-cell">Kind</th>
                }
                <th hlmTh>Status</th>
                @if (canManage()) {
                  <th hlmTh class="w-36"><span class="sr-only">Actions</span></th>
                }
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (n of rows(); track n.id) {
                <tr hlmTr>
                  <td hlmTd class="text-muted-foreground whitespace-nowrap tabular-nums">{{ n.code }}</td>
                  <td hlmTd>
                    {{ n.name }}
                    @if (n.nameUr) {
                      <span class="text-muted-foreground ms-2 text-xs" lang="ur" dir="rtl">{{ n.nameUr }}</span>
                    }
                  </td>
                  <td hlmTd class="text-muted-foreground hidden md:table-cell">{{ paths().get(n.id) || '—' }}</td>
                  @if (role() === 'Control') {
                    <td hlmTd class="hidden lg:table-cell">{{ typeLabel(n.type) }}</td>
                  }
                  <td hlmTd><app-status-badge [variant]="n.isActive ? 'success' : 'neutral'" [text]="n.isActive ? 'Active' : 'Inactive'" /></td>
                  @if (canManage()) {
                    <td hlmTd class="text-end whitespace-nowrap">
                      @if (n.parentId && n.level > 2) {
                        <a hlmBtn variant="ghost" size="sm" [routerLink]="['/app/accounts/setup/levels', n.id]">Edit</a>
                      }
                      @if (!n.isSystem && !hasChildren(n.id)) {
                        <button hlmBtn variant="ghost" size="sm" type="button" class="text-destructive" (click)="remove(n)">Delete</button>
                      }
                    </td>
                  }
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="6" class="text-muted-foreground py-8 text-center">Nothing here.</td></tr>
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
export class LevelsListPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** ?role= from the URL. */
  readonly role_ = input<string | undefined>(undefined, { alias: 'role' });

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly roles = LEVEL_ROLES;
  protected readonly roleLabels = ROLE_LABELS;
  protected readonly typeLabel = typeLabel;
  protected readonly role = computed<AccountRole>(() => (LEVEL_ROLES.includes(this.role_() as AccountRole) ? (this.role_() as AccountRole) : 'Control'));
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly search = signal('');
  protected readonly status = signal<Status>('active');
  protected readonly error = signal<string | null>(null);
  protected readonly paths = computed(() => chartPaths(this.nodes() ?? []));
  private readonly parents = computed(() => new Set((this.nodes() ?? []).map((n) => n.parentId)));

  protected readonly rows = computed(() => {
    const term = this.search().trim().toLowerCase();
    const status = this.status();
    return (this.nodes() ?? [])
      .filter((n) => n.role === this.role())
      .filter((n) => status === 'all' || (status === 'active') === n.isActive)
      .filter((n) => !term || `${n.code} ${n.name} ${n.nameUr ?? ''} ${this.paths().get(n.id) ?? ''}`.toLowerCase().includes(term));
  });

  constructor() {
    void this.load();
    effect(() => {
      this.role();
      untracked(() => this.search.set(''));
    });
  }

  protected count(role: AccountRole): number {
    return (this.nodes() ?? []).filter((n) => n.role === role && n.isActive).length;
  }

  protected hasChildren(id: string): boolean {
    return this.parents().has(id);
  }

  protected pick(role: AccountRole): void {
    void this.router.navigate([], { queryParams: { role }, replaceUrl: true });
  }

  protected async remove(n: ChartNode): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `${ROLE_LABELS[n.role].toLowerCase()} "${n.name}"`,
      description: 'Only an empty level can be deleted.',
      request: () => this.api.deleteAccount(n.id),
      success: `${n.name} deleted`,
    });
    if (deleted) void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.nodes.set(await firstValueFrom(this.api.chart()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
