import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { Voucher } from '../../data-access/accounts.models';
import { formatAmount, voucherLabel } from '../../util/accounts.util';
import { PrintActions } from '../../../../shared/components/print-actions/print-actions';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';
import { DangerConfirm, DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft } from '@ng-icons/lucide';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';

/** /app/accounts/transactions/vouchers/:id — a posted voucher and, with the right, its reversal. */
@Component({
  selector: 'app-voucher-detail-page',
  imports: [DocumentSkeleton, DangerZoneImports, DocImports, DocRelated, NgIcon, HlmAlertImports, HlmBadgeImports, NgScrollbar, HlmScrollAreaImports, 
    PrintActions, RouterLink, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (voucher.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the voucher" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/accounts/transactions/vouchers">Back to vouchers</a>
      </app-empty-state>
    } @else if (voucher.data(); as v) {
      <app-page-header [title]="v.voucherNo" [description]="label(v.voucherType)">
        <span status><app-status-badge [variant]="v.status === 'Reversed' ? 'warning' : 'success'" [text]="v.status" /></span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/accounts/transactions/vouchers"><ng-icon name="lucideArrowLeft" />Back</a>
        <app-print-actions [target]="{ doc: 'vouchers', id: v.id }" [fileName]="v.voucherNo" />
      </app-page-header>

      <app-form-error-alert [message]="error()" title="Could not reverse" />
      @if (v.reversedBy; as r) {
        <app-doc-cancelled label="Reversed" [reason]="v.reversalReason">
          <div hlmAlertDescription>By <a class="bidi-ltr font-medium underline" [routerLink]="['/app/accounts/transactions/vouchers', r.id]">{{ r.voucherNo }}</a></div>
        </app-doc-cancelled>
      }

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>Voucher information</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Date" icon="lucideCalendar">{{ v.date | appDate }}</div>
            <div appFact label="Branch" icon="lucideBuilding2">{{ v.branchName }}</div>
            <div appFact label="Amount" icon="lucideBanknote"><span class="tabular-nums">{{ v.amount | money }}</span></div>
            @if (v.reference) {
              <div appFact label="Reference" icon="lucideHash"><span class="bidi-ltr">{{ v.reference }}</span></div>
            }
            <div appFact label="Posted by" icon="lucideUser">{{ v.createdBy ?? 'System' }}</div>
            @if (v.reversalOf; as r) {
              <div appFact label="Reversal of" icon="lucideFileText">
                <a class="text-primary bidi-ltr underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', r.id]">{{ r.voucherNo }}</a>
              </div>
            }
          </dl>
          @if (v.narration) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ v.narration }}</p>
          }
          @if (v.reversalOf && v.reversalReason) {
            <p class="text-muted-foreground text-sm">Reversal reason: {{ v.reversalReason }}</p>
          }
        </div>
      </section>

      <section hlmCard>
        <div hlmCardHeader class="flex items-center justify-between gap-2">
          <h2 hlmCardTitle>Entries</h2>
          <span hlmBadge variant="secondary" class="tabular-nums">{{ v.lines.length }} lines</span>
        </div>
        <div hlmCardContent>
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable>
              <thead hlmTHead>
                <tr hlmTr><th hlmTh>Account</th><th hlmTh>Note</th><th hlmTh class="text-end">Debit</th><th hlmTh class="text-end">Credit</th></tr>
              </thead>
              <tbody hlmTBody>
                @for (l of v.lines; track l.lineNo) {
                  <tr hlmTr>
                    <td hlmTd>
                      @if (canLedger()) {
                        <a class="font-medium hover:underline" [routerLink]="['/app/accounts/transactions/ledger', l.accountId]">{{ l.accountName }}</a>
                      } @else {
                        <span class="font-medium">{{ l.accountName }}</span>
                      }
                      <span class="text-muted-foreground block text-xs">{{ l.accountCode }}</span>
                    </td>
                    <td hlmTd class="text-muted-foreground">{{ l.narration }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ amount(l.debit) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ amount(l.credit) }}</td>
                  </tr>
                }
              </tbody>
              <tfoot hlmTFoot>
                <tr hlmTr>
                  <td hlmTd colspan="2" class="font-semibold">Total</td>
                  <td hlmTd class="bidi-ltr text-end font-semibold tabular-nums">{{ amount(v.amount) }}</td>
                  <td hlmTd class="bidi-ltr text-end font-semibold tabular-nums">{{ amount(v.amount) }}</td>
                </tr>
              </tfoot>
            </table>
          </ng-scrollbar>
        </div>
      </section>

      <app-doc-related [entityId]="v.id" [createdAt]="v.createdAt" [version]="v.status" />

      @if (v.canReverse && canReverse()) {
        <app-danger-zone>
          <app-danger-action [title]="'Reverse ' + v.voucherNo" actionLabel="Post reversal" testId="voucher-reverse" [minDate]="v.date"
            [busy]="pending()" [(open)]="reversing" (confirmed)="reverse(v, $event)">
            Posts the opposite entry on the date you choose. Both vouchers stay in the books; balances go back to what they were before it.
          </app-danger-action>
        </app-danger-zone>
      }
    } @else {
      <app-document-skeleton [headers]="['Account', 'Note', 'Debit', 'Credit']" [end]="['Debit', 'Credit']" />
    }
  `,
})
export class VoucherDetailPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);

  readonly id = input.required<string>();

  protected readonly label = voucherLabel;
  protected readonly amount = formatAmount;
  protected readonly canReverse = this.permissions.can(Permissions.Vouchers.Reverse);
  protected readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  protected readonly voucher = new ResourceState<Voucher>();
  protected readonly reversing = signal(false);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers], () => this.voucher.refresh(this.api.voucher(this.id())), { when: touches(() => this.id()) });

  constructor() {
    effect(() => {
      const id = this.id();
      this.reversing.set(false);
      void this.voucher.load(this.api.voucher(id));
    });
    // The list's "Reverse…" lands here with #reverse: open the form with the cursor in the reason, once.
    let openReverse = inject(ActivatedRoute).snapshot.fragment === 'reverse';
    effect(() => {
      const v = this.voucher.data();
      if (!openReverse || !v) return;
      openReverse = false;
      if (!v.canReverse || !this.canReverse()) return;
      this.reversing.set(true);
    });
  }

  /** The danger zone's second click is the confirmation. */
  protected async reverse(v: Voucher, c: DangerConfirm): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const reversal = await firstValueFrom(this.api.reverseVoucher(v.id, c.date, c.reason));
      toast.success(`${v.voucherNo} reversed by ${reversal.voucherNo}`);
      await this.router.navigate(['/app/accounts/transactions/vouchers', reversal.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
