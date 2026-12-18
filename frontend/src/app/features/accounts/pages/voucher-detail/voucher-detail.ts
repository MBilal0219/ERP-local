import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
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
import { formatAmount, today, voucherLabel } from '../../util/accounts.util';
import { openPrintWindow, writeVoucherPrint } from '../../util/voucher-print';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePrinter } from '@ng-icons/lucide';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/** /app/accounts/transactions/vouchers/:id — a posted voucher and, with the right, its reversal. */
@Component({
  selector: 'app-voucher-detail-page',
  imports: [AppDatePicker, AnimateIcon, NgScrollbar, HlmScrollAreaImports, 
    NgIcon, RouterLink, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucidePrinter })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (voucher.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the voucher" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/accounts/transactions/vouchers">Back to vouchers</a>
      </app-empty-state>
    } @else if (voucher.data(); as v) {
      <app-page-header [title]="v.voucherNo" [description]="label(v.voucherType)">
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/accounts/transactions/vouchers">Back</a>
        <button hlmBtn variant="outline" type="button" [disabled]="printing()" (click)="print(v)"><ng-icon animate name="lucidePrinter" /> Print</button>
        @if (v.canReverse && canReverse() && !reversing()) {
          <button hlmBtn variant="destructive" type="button" (click)="reversing.set(true)">Reverse</button>
        }
      </app-page-header>

      @if (reversing()) {
        <section hlmCard>
          <div hlmCardHeader>
            <h2 hlmCardTitle>Reverse {{ v.voucherNo }}</h2>
            <p hlmCardDescription>Posts the opposite entry. Both vouchers stay in the books.</p>
          </div>
          <div hlmCardContent class="flex flex-col gap-4">
            <app-form-error-alert [message]="error()" title="Could not reverse" />
            <div class="grid gap-4 md:grid-cols-3">
              <div hlmField>
                <label hlmFieldLabel for="reverse-date">Date</label>
                <app-date-picker inputId="reverse-date" [value]="date()" [min]="v.date" (valueChange)="date.set($event)" />
              </div>
              <div hlmField class="md:col-span-2">
                <label hlmFieldLabel for="reverse-reason">Reason</label>
                <input hlmInput id="reverse-reason" maxlength="300" autocomplete="off" [value]="reason()" (input)="reason.set($any($event.target).value)" />
              </div>
            </div>
            <div class="flex flex-wrap gap-2">
              <button hlmBtn variant="destructive" type="button" [disabled]="pending() || !reason().trim() || !date()" (click)="reverse(v)">
                @if (pending()) {
                  <hlm-spinner />
                }
                Post reversal
              </button>
              <button hlmBtn variant="outline" type="button" (click)="reversing.set(false)">Cancel</button>
            </div>
          </div>
        </section>
      }

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle class="flex flex-wrap items-center gap-2">
            {{ v.amount | money }}
            <app-status-badge [variant]="v.status === 'Reversed' ? 'warning' : 'success'" [text]="v.status" />
            @if (v.reversalOf; as r) {
              <a class="text-sm font-normal underline" [routerLink]="['/app/accounts/transactions/vouchers', r.id]">Reversal of {{ r.voucherNo }}</a>
            }
            @if (v.reversedBy; as r) {
              <a class="text-sm font-normal underline" [routerLink]="['/app/accounts/transactions/vouchers', r.id]">Reversed by {{ r.voucherNo }}</a>
            }
          </h2>
          <p hlmCardDescription>
            {{ v.date | appDate }} · {{ v.branchName }}{{ v.reference ? ' · Ref ' + v.reference : '' }} · posted by {{ v.createdBy ?? 'System' }} on
            {{ v.createdAt | appDate: true }}
          </p>
          @if (v.narration) {
            <p class="text-sm">{{ v.narration }}</p>
          }
          @if (v.reversalReason) {
            <p class="text-muted-foreground text-sm">Reversal reason: {{ v.reversalReason }}</p>
          }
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
                        <a class="hover:underline" [routerLink]="['/app/accounts/transactions/ledger', l.accountId]">{{ l.accountName }}</a>
                      } @else {
                        {{ l.accountName }}
                      }
                      <span class="text-muted-foreground block text-xs">{{ l.accountCode }}</span>
                    </td>
                    <td hlmTd class="text-muted-foreground">{{ l.narration }}</td>
                    <td hlmTd class="text-end tabular-nums">{{ amount(l.debit) }}</td>
                    <td hlmTd class="text-end tabular-nums">{{ amount(l.credit) }}</td>
                  </tr>
                }
              </tbody>
              <tfoot hlmTFoot>
                <tr hlmTr>
                  <td hlmTd colspan="2" class="font-semibold">Total</td>
                  <td hlmTd class="text-end font-semibold tabular-nums">{{ amount(v.amount) }}</td>
                  <td hlmTd class="text-end font-semibold tabular-nums">{{ amount(v.amount) }}</td>
                </tr>
              </tfoot>
            </table>
          </ng-scrollbar>
        </div>
      </section>
    } @else {
      <div hlmSkeleton class="h-72 w-full" aria-busy="true"></div>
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
  protected readonly date = signal(today());
  protected readonly reason = signal('');
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly updatedAt = liveRefresh([LiveTopics.vouchers], () => this.voucher.refresh(this.api.voucher(this.id())), { when: touches(() => this.id()) });

  constructor() {
    effect(() => {
      const id = this.id();
      this.reversing.set(false);
      void this.voucher.load(this.api.voucher(id));
    });
  }

  protected readonly printing = signal(false);

  /** A4 voucher print (eas-accounts' day book voucher print). */
  protected async print(v: Voucher): Promise<void> {
    const win = openPrintWindow();
    if (!win) return void toast.error('The browser blocked the print window. Allow pop-ups for this site.');
    this.printing.set(true);
    try {
      writeVoucherPrint(win, await firstValueFrom(this.api.voucherPrint(v.id)));
    } catch (error) {
      win.close();
      toastError(error);
    } finally {
      this.printing.set(false);
    }
  }

  protected async reverse(v: Voucher): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const reversal = await firstValueFrom(this.api.reverseVoucher(v.id, this.date(), this.reason().trim()));
      toast.success(`${v.voucherNo} reversed by ${reversal.voucherNo}`);
      await this.router.navigate(['/app/accounts/transactions/vouchers', reversal.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
