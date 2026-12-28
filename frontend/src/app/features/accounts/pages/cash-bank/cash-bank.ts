import { ChangeDetectionStrategy, Component, computed, inject, OnInit } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBanknote, lucideLandmark, lucidePencil } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { HasPermissionDirective } from '../../../../core/permissions/has-permission.directive';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { BranchCash, CashBankAccount, CashBankOverview } from '../../data-access/accounts.models';
import { formatSide } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { toastError } from '../../../../core/http/error-toast.interceptor';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * /app/accounts/cash-bank — module 04. Cash boxes and bank accounts are ordinary sub accounts of type Cash / Bank
 * (as in eas-accounts); this page lists them with balances and bank details, adds new ones through the sub account
 * form, and keeps the cash account each branch's cash vouchers start with.
 */
@Component({
  selector: 'app-cash-bank-page',
  imports: [ShortcutKey, AnimateIcon, NgScrollbar, HlmScrollAreaImports, 
    NgTemplateOutlet, RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmSkeletonImports, HlmTableImports,
    HasPermissionDirective, EmptyState, EntitySelect, LivePulse, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideBanknote, lucideLandmark, lucidePencil })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Cash & bank" description="Cash boxes and bank accounts, what they hold, and the cash each branch starts with.">
      <app-live-pulse [at]="updatedAt()" />
      <ng-container *hasPermission="Permissions.Accounts.Manage">
        @if (cashHead(); as h) {
          <a appShortcut="alt+n" hlmBtn variant="outline" routerLink="/app/accounts/chart/sub-accounts/new" [queryParams]="{ head: h.id }">New cash account</a>
        }
        @if (bankHead(); as h) {
          <a hlmBtn routerLink="/app/accounts/chart/sub-accounts/new" [queryParams]="{ head: h.id }">New bank account</a>
        }
      </ng-container>
    </app-page-header>

    @if (state.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load cash and bank accounts" [description]="message">
        <button hlmBtn variant="outline" type="button" (click)="load()">Try again</button>
      </app-empty-state>
    } @else if (state.data(); as d) {
      <div class="grid gap-4 sm:grid-cols-2">
        @for (t of totals(); track t.label) {
          <section hlmCard class="gap-2 py-4">
            <div hlmCardContent class="flex items-center gap-3">
              <span class="bg-muted text-muted-foreground flex size-9 items-center justify-center rounded-md"><ng-icon [name]="t.icon" /></span>
              <div class="flex flex-col">
                <span class="text-muted-foreground text-sm">{{ t.label }} · {{ t.count }} {{ t.count === 1 ? 'account' : 'accounts' }}</span>
                <span class="text-xl font-semibold tabular-nums">{{ side(t.total) }}</span>
              </div>
            </div>
          </section>
        }
      </div>

      <section hlmCard class="py-0">
        <div hlmCardHeader class="pt-5"><h2 hlmCardTitle>Cash</h2></div>
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Account</th>
                <th hlmTh class="hidden md:table-cell">Head</th>
                <th hlmTh class="hidden lg:table-cell">Default cash of</th>
                <th hlmTh class="text-end">Balance</th>
                <th hlmTh class="w-12"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (a of cash(); track a.id) {
                <tr hlmTr class="hover:bg-muted/50 cursor-pointer" [class.opacity-60]="!a.isActive" (click)="ledger(a)">
                  <td hlmTd>
                    <div class="flex flex-col">
                      <span class="flex flex-wrap items-center gap-2 font-medium">{{ a.name }}<ng-container *ngTemplateOutlet="flags; context: { $implicit: a }" /></span>
                      <span class="text-muted-foreground text-xs tabular-nums">{{ a.code }}</span>
                    </div>
                  </td>
                  <td hlmTd class="text-muted-foreground hidden md:table-cell">{{ a.headName }}</td>
                  <td hlmTd class="hidden lg:table-cell">
                    <span class="flex flex-wrap gap-1">
                      @for (b of branchNames(a); track b) {
                        <app-status-badge variant="info" [text]="b" />
                      } @empty {
                        <span class="text-muted-foreground">—</span>
                      }
                    </span>
                  </td>
                  <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ side(a.balance) }}</td>
                  <td hlmTd (click)="$event.stopPropagation()"><ng-container *ngTemplateOutlet="edit; context: { $implicit: a }" /></td>
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="5" class="text-muted-foreground py-6 text-center">No cash account yet.</td></tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </section>

      <section hlmCard class="py-0">
        <div hlmCardHeader class="pt-5"><h2 hlmCardTitle>Banks</h2></div>
        <ng-scrollbar hlm orientation="horizontal">
          <table hlmTable>
            <thead hlmTHead>
              <tr hlmTr>
                <th hlmTh>Account</th>
                <th hlmTh class="hidden md:table-cell">Bank branch</th>
                <th hlmTh class="hidden md:table-cell">Account no.</th>
                <th hlmTh class="hidden xl:table-cell">IBAN</th>
                <th hlmTh class="text-end">Balance</th>
                <th hlmTh class="w-12"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (a of banks(); track a.id) {
                <tr hlmTr class="hover:bg-muted/50 cursor-pointer" [class.opacity-60]="!a.isActive" (click)="ledger(a)">
                  <td hlmTd>
                    <div class="flex flex-col">
                      <span class="flex flex-wrap items-center gap-2 font-medium">{{ a.name }}<ng-container *ngTemplateOutlet="flags; context: { $implicit: a }" /></span>
                      <span class="text-muted-foreground text-xs tabular-nums">{{ a.code }}</span>
                    </div>
                  </td>
                  <td hlmTd class="hidden md:table-cell">{{ a.bankBranch ?? '—' }}</td>
                  <td hlmTd class="hidden tabular-nums md:table-cell">{{ a.bankAccountNo ?? '—' }}</td>
                  <td hlmTd class="hidden font-mono text-xs xl:table-cell">{{ a.iban ?? '—' }}</td>
                  <td hlmTd class="text-end whitespace-nowrap tabular-nums">{{ side(a.balance) }}</td>
                  <td hlmTd (click)="$event.stopPropagation()"><ng-container *ngTemplateOutlet="edit; context: { $implicit: a }" /></td>
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="6" class="text-muted-foreground py-6 text-center">No bank account yet.</td></tr>
              }
            </tbody>
          </table>
        </ng-scrollbar>
      </section>

      @if (d.branches.length) {
        <section hlmCard>
          <div hlmCardHeader>
            <h2 hlmCardTitle>Branch cash</h2>
            <p hlmCardDescription>Cash vouchers of a branch start with this account; it can still be changed on the voucher.</p>
          </div>
          <div hlmCardContent class="grid gap-x-4 gap-y-3 md:grid-cols-2">
            @for (b of d.branches; track b.branchId) {
              <div hlmField>
                <label hlmFieldLabel [for]="'cash-' + b.branchId">{{ b.name }}</label>
                @if (canManage()) {
                  <app-entity-select [inputId]="'cash-' + b.branchId" noun="cash account" [options]="cashOptions()"
                    [value]="b.defaultCashAccountId" (valueChange)="setDefault(b, $event)" />
                } @else {
                  <p class="text-sm">{{ nameOf(b.defaultCashAccountId) }}</p>
                }
              </div>
            }
          </div>
        </section>
      }
    } @else {
      <div hlmSkeleton class="h-24 w-full" aria-busy="true"></div>
      <div hlmSkeleton class="h-64 w-full"></div>
    }

    <ng-template #flags let-a>
      @if (!a.isActive) {
        <app-status-badge variant="neutral" text="Inactive" />
      } @else if (a.isFrozen) {
        <app-status-badge variant="warning" text="Frozen" />
      }
    </ng-template>
    <ng-template #edit let-a>
      <a *hasPermission="Permissions.Accounts.Manage" hlmBtn variant="ghost" size="icon-sm" [routerLink]="['/app/accounts/chart', a.id]"
        [attr.aria-label]="'Edit ' + a.name">
        <ng-icon animate name="lucidePencil" />
      </a>
    </ng-template>
  `,
})
export class CashBankPage implements OnInit {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthStore);

  protected readonly Permissions = Permissions;
  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly state = new ResourceState<CashBankOverview>();
  protected readonly side = formatSide;
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts], () => this.load());

  protected readonly cash = computed(() => this.state.data()?.accounts.filter((a) => a.type === 'Cash') ?? []);
  protected readonly banks = computed(() => this.state.data()?.accounts.filter((a) => a.type === 'Bank') ?? []);
  protected readonly cashHead = computed(() => this.state.data()?.heads.find((h) => h.type === 'Cash') ?? null);
  protected readonly bankHead = computed(() => this.state.data()?.heads.find((h) => h.type === 'Bank') ?? null);
  protected readonly totals = computed(() => {
    const sum = (list: CashBankAccount[]) => list.reduce((t, a) => t + a.balance, 0);
    return [
      { label: 'Cash in hand', icon: 'lucideBanknote', total: sum(this.cash()), count: this.cash().length },
      { label: 'In banks', icon: 'lucideLandmark', total: sum(this.banks()), count: this.banks().length },
    ];
  });
  protected readonly cashOptions = computed<EntityOption[]>(() =>
    this.cash().filter((a) => a.isActive).map((a) => ({ id: a.id, label: a.name, hint: a.code })),
  );

  ngOnInit(): void {
    void this.load();
  }

  protected load(): Promise<void> {
    return this.state.load(this.api.cashBank());
  }

  protected ledger(a: CashBankAccount): void {
    void this.router.navigate(['/app/accounts/transactions/ledger', a.id]);
  }

  protected branchNames(a: CashBankAccount): string[] {
    const branches = this.state.data()?.branches ?? [];
    return a.defaultFor.map((id) => branches.find((b) => b.branchId === id)?.name ?? '').filter(Boolean);
  }

  protected nameOf(id: string | null): string {
    return this.cash().find((a) => a.id === id)?.name ?? '—';
  }

  protected async setDefault(branch: BranchCash, accountId: string | null): Promise<void> {
    if (accountId === branch.defaultCashAccountId) return;
    try {
      this.state.data.set(await firstValueFrom(this.api.setDefaultCash(branch.branchId, accountId)));
      toast.success(`${branch.name} now starts with ${this.nameOf(accountId)}`);
      void this.auth.loadMe().catch(() => undefined);   // cash vouchers read the default from the session
    } catch (error) {
      toastError(error);
      void this.load();
    }
  }
}
