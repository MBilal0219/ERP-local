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
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../../core/http/problem';
import { DangerConfirm, DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';

/** /app/accounts/cash-bank/cheques/:id — one cheque, its vouchers and timeline, and the next steps the server allows. */
@Component({
  selector: 'app-cheque-detail-page',
  imports: [DangerZoneImports, DocImports, NgIcon, FormErrorAlert, ChequeActionForm, RouterLink, HlmButtonImports, HlmCardImports, HlmSkeletonImports, AppDatePipe, EmptyState, LivePulse, MoneyPipe, PageHeader, StatusBadge],
  providers: [provideIcons({ lucideArrowLeft })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (cheque.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the cheque" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/accounts/cash-bank/cheques">Back to cheques</a>
      </app-empty-state>
    } @else if (cheque.data(); as c) {
      <app-page-header [title]="'Cheque ' + c.chequeNo" [description]="(c.direction === 'Received' ? 'Received from ' : 'Issued to ') + c.accountName">
        <span status class="flex flex-wrap items-center gap-1.5">
          <app-status-badge [variant]="status(c).variant" [text]="status(c).label" />
          @if (due(); as d) {
            <app-status-badge [variant]="d.variant" [text]="d.text" />
          }
        </span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/accounts/cash-bank/cheques"><ng-icon name="lucideArrowLeft" />Back</a>
        @if (!acting()) {
          @for (a of buttons(); track a.action) {
            <button hlmBtn [variant]="a.variant" type="button" (click)="acting.set(a.action)">{{ a.label }}</button>
          }
        }
      </app-page-header>

      @if (acting(); as a) {
        <app-cheque-action-form [cheque]="c" [action]="a" (done)="saved($event)" (closed)="acting.set(null)" />
      }
      <app-form-error-alert [message]="error()" title="Could not cancel" />

      <div class="grid items-start gap-4 lg:grid-cols-3">
        <section hlmCard class="lg:col-span-2">
          <div hlmCardHeader><h2 hlmCardTitle>Cheque information</h2></div>
          <div hlmCardContent class="flex flex-col gap-4">
            <dl appFacts class="xl:grid-cols-3!">
              <div appFact label="Amount" icon="lucideBanknote"><span class="tabular-nums">{{ c.amount | money }}</span></div>
              <div appFact [label]="c.direction === 'Received' ? 'Received from' : 'Paid to'" icon="lucideUser">
                <a class="text-primary underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/ledger', c.accountId]">{{ c.accountName }}</a>
                <span class="text-muted-foreground ms-1 text-xs tabular-nums">{{ c.accountCode }}</span>
              </div>
              <div appFact [label]="c.direction === 'Received' ? 'Drawn on' : 'Our bank account'" icon="lucideLandmark">{{ c.bankName }}</div>
              <div appFact label="Cheque date" icon="lucideCalendarClock">{{ c.chequeDate | appDate }}</div>
              <div appFact [label]="c.direction === 'Received' ? 'Date received' : 'Date issued'" icon="lucideCalendar">{{ c.entryDate | appDate }}</div>
              <div appFact label="Branch" icon="lucideBuilding2">{{ c.branchName }}</div>
              @if (c.direction === 'Received' && c.bankAccountName) {
                <div appFact label="Deposited to" icon="lucideLandmark">{{ c.bankAccountName }}</div>
              }
              @if (c.endorsedToName) {
                <div appFact label="Endorsed to" icon="lucideUser">{{ c.endorsedToName }}</div>
              }
              <div appFact label="Voucher" icon="lucideFileText">
                <a class="text-primary bidi-ltr underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', c.journalEntryId]">{{ c.voucherNo }}</a>
              </div>
              @if (c.reference) {
                <div appFact label="Reference" icon="lucideHash"><span class="bidi-ltr">{{ c.reference }}</span></div>
              }
              <div appFact label="Recorded by" icon="lucideUser">{{ c.createdBy ?? 'System' }} · {{ c.createdAt | appDate: true }}</div>
            </dl>
            @if (c.narration) {
              <p class="text-muted-foreground border-t pt-4 text-sm">{{ c.narration }}</p>
            }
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

      @if (canCancel(c)) {
        <app-danger-zone>
          <app-danger-action [title]="'Cancel cheque ' + c.chequeNo" actionLabel="Cancel cheque" testId="cheque-cancel" [minDate]="c.entryDate" [maxReason]="200"
            [busy]="pending()" (confirmed)="cancel(c, $event)">
            Reverses {{ c.voucherNo }}; both vouchers stay in the books and the cheque leaves the pending list.
          </app-danger-action>
        </app-danger-zone>
      }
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
    const order: ChequeAction[] = ['Endorse', 'Bounce', 'Deposit', 'Clear'];   // Cancel lives in the danger zone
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

  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly canCancel = (c: Cheque) => c.actions.includes('Cancel') && this.canReverse();

  /** The danger zone's second click is the confirmation. */
  protected async cancel(c: Cheque, d: DangerConfirm): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.chequeAction(c.id, 'Cancel', { date: d.date, reason: d.reason }));
      this.cheque.data.set(saved);
      toast.success(`Cheque ${saved.chequeNo} cancelled`);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected saved(c: Cheque): void {
    this.cheque.data.set(c);
    this.acting.set(null);
  }
}
