import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { Cheque, ChequeAction } from '../../data-access/accounts.models';
import { ChequeActionForm } from '../../components/cheque-action-form/cheque-action-form';
import { chequeStatus, daysBetween, isChequePending, today } from '../../util/accounts.util';

/** /app/accounts/cash-bank/cheques/:id — one cheque, its vouchers and timeline, and the next steps the server allows. */
@Component({
  selector: 'app-cheque-detail-page',
  imports: [ChequeActionForm, RouterLink, HlmButtonImports, HlmCardImports, HlmSkeletonImports, AppDatePipe, EmptyState, LivePulse, MoneyPipe, PageHeader, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (cheque.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the cheque" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/accounts/cash-bank/cheques">Back to cheques</a>
      </app-empty-state>
    } @else if (cheque.data(); as c) {
      <app-page-header [title]="'Cheque ' + c.chequeNo" [description]="(c.direction === 'Received' ? 'Received from ' : 'Issued to ') + c.accountName">
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/accounts/cash-bank/cheques">Back</a>
        @if (!acting()) {
          @for (a of buttons(); track a.action) {
            <button hlmBtn [variant]="a.variant" type="button" (click)="acting.set(a.action)">{{ a.label }}</button>
          }
        }
      </app-page-header>

      @if (acting(); as a) {
        <app-cheque-action-form [cheque]="c" [action]="a" (done)="saved($event)" (closed)="acting.set(null)" />
      }

      <div class="grid gap-4 lg:grid-cols-3">
        <section hlmCard class="lg:col-span-2">
          <div hlmCardHeader>
            <h2 hlmCardTitle class="flex flex-wrap items-center gap-2">
              {{ c.amount | money }}
              <app-status-badge [variant]="status(c).variant" [text]="status(c).label" />
              @if (due(); as d) {
                <app-status-badge [variant]="d.variant" [text]="d.text" />
              }
            </h2>
            @if (c.narration) {
              <p hlmCardDescription>{{ c.narration }}</p>
            }
          </div>
          <div hlmCardContent>
            <dl class="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-2">
              <div><dt class="text-muted-foreground">{{ c.direction === 'Received' ? 'Received from' : 'Paid to' }}</dt>
                <dd><a class="font-medium hover:underline" [routerLink]="['/app/accounts/transactions/ledger', c.accountId]">{{ c.accountName }}</a>
                  <span class="text-muted-foreground ms-1 text-xs tabular-nums">{{ c.accountCode }}</span></dd></div>
              <div><dt class="text-muted-foreground">{{ c.direction === 'Received' ? 'Drawn on' : 'Our bank account' }}</dt><dd class="font-medium">{{ c.bankName }}</dd></div>
              <div><dt class="text-muted-foreground">Cheque date</dt><dd class="font-medium">{{ c.chequeDate | appDate }}</dd></div>
              <div><dt class="text-muted-foreground">{{ c.direction === 'Received' ? 'Date received' : 'Date issued' }}</dt><dd>{{ c.entryDate | appDate }}</dd></div>
              @if (c.direction === 'Received' && c.bankAccountName) {
                <div><dt class="text-muted-foreground">Deposited to</dt><dd>{{ c.bankAccountName }}</dd></div>
              }
              @if (c.endorsedToName) {
                <div><dt class="text-muted-foreground">Endorsed to</dt><dd>{{ c.endorsedToName }}</dd></div>
              }
              <div><dt class="text-muted-foreground">Voucher</dt>
                <dd><a class="bidi-ltr underline" [routerLink]="['/app/accounts/transactions/vouchers', c.journalEntryId]">{{ c.voucherNo }}</a></dd></div>
              <div><dt class="text-muted-foreground">Branch</dt><dd>{{ c.branchName }}</dd></div>
              @if (c.reference) {
                <div><dt class="text-muted-foreground">Reference</dt><dd>{{ c.reference }}</dd></div>
              }
              <div><dt class="text-muted-foreground">Recorded by</dt><dd>{{ c.createdBy ?? 'System' }} · {{ c.createdAt | appDate: true }}</dd></div>
            </dl>
          </div>
        </section>

        <section hlmCard>
          <div hlmCardHeader><h2 hlmCardTitle>Timeline</h2></div>
          <div hlmCardContent>
            <ol class="relative flex flex-col gap-4 border-s ps-4">
              @for (e of c.events; track e.id) {
                <li class="relative">
                  <span class="bg-primary absolute -start-[21px] top-1.5 size-2.5 rounded-full" aria-hidden="true"></span>
                  <div class="flex flex-wrap items-center gap-2 text-sm">
                    <app-status-badge [variant]="statusOf(e.status).variant" [text]="statusOf(e.status).label" />
                    <span class="text-muted-foreground">{{ e.date | appDate }}</span>
                  </div>
                  @if (e.note) {
                    <p class="mt-1 text-sm">{{ e.note }}</p>
                  }
                  <p class="text-muted-foreground mt-1 text-xs">
                    @if (e.journalEntryId) {
                      <a class="bidi-ltr underline" [routerLink]="['/app/accounts/transactions/vouchers', e.journalEntryId]">{{ e.voucherNo }}</a> ·
                    }
                    {{ e.createdBy ?? 'System' }}
                  </p>
                </li>
              }
            </ol>
          </div>
        </section>
      </div>
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
    }
  `,
})
export class ChequeDetailPage {
  private readonly api = inject(AccountsApi);

  readonly id = input.required<string>();

  protected readonly cheque = new ResourceState<Cheque>();
  private readonly permissions = inject(PermissionService);
  private readonly canCreate = this.permissions.can(Permissions.Vouchers.Create);
  private readonly canReverse = this.permissions.can(Permissions.Vouchers.Reverse);
  protected readonly acting = signal<ChequeAction | null>(null);

  /** The main step first (clear), the rest as outline buttons; cancel needs the reversing right. */
  protected readonly buttons = computed(() => {
    const c = this.cheque.data();
    if (!c) return [];
    const labels: Record<ChequeAction, string> = { Deposit: 'Deposit', Clear: 'Cleared', Bounce: 'Bounced', Endorse: 'Endorse', Cancel: 'Cancel cheque' };
    const order: ChequeAction[] = ['Cancel', 'Endorse', 'Bounce', 'Deposit', 'Clear'];
    return order
      .filter((a) => c.actions.includes(a) && (a === 'Cancel' ? this.canReverse() : this.canCreate()))
      .map((a) => ({ action: a, label: labels[a], variant: a === 'Clear' ? ('default' as const) : ('outline' as const) }));
  });
  protected readonly statusOf = chequeStatus;
  protected readonly status = (c: Cheque) => chequeStatus(c.status);
  protected readonly updatedAt = liveRefresh([LiveTopics.cheques], () => this.cheque.refresh(this.api.cheque(this.id())), { when: touches(() => this.id()) });

  /** For a waiting cheque: how far its date is. */
  protected readonly due = computed(() => {
    const c = this.cheque.data();
    if (!c || !isChequePending(c.status)) return null;
    const days = daysBetween(today(), c.chequeDate);
    if (days === 0) return { text: 'Due today', variant: 'warning' as const };
    if (days > 0) return { text: days === 1 ? 'Due tomorrow' : `Due in ${days} days`, variant: days <= 7 ? ('warning' as const) : ('neutral' as const) };
    return c.direction === 'Received' ? { text: `${-days} ${days === -1 ? 'day' : 'days'} past its date`, variant: 'danger' as const } : null;
  });

  constructor() {
    effect(() => {
      this.acting.set(null);
      void this.cheque.load(this.api.cheque(this.id()));
    });
  }

  protected saved(c: Cheque): void {
    this.cheque.data.set(c);
    this.acting.set(null);
  }
}
