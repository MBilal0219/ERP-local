import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PrintActions } from '../../../../shared/components/print-actions/print-actions';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { formatQty } from '../../../products/data-access/units.api';
import { SALE_KINDS, Sale, SaleLine, SalesApi, saleStatus } from '../../data-access/sales.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';
/** /app/sales/invoices/:id and /app/sales/returns/:id — a sale invoice or a sales return: its lines with cost and profit, the batches they took, its vouchers, and what is still to come in. */
@Component({
  selector: 'app-sale-detail-page',
  imports: [DocumentSkeleton, ShortcutKey, 
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePicker, AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, PrintActions, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the document" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/sales/invoices">Back to sales</a>
      </app-empty-state>
    } @else if (doc.data(); as s) {
      @let st = status(s);
      @let k = kinds[s.kind];
      @let credit = s.total < 0;
      <app-page-header [title]="s.invoiceNo ?? 'Draft ' + k.noun" [description]="s.customerName">
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" [routerLink]="k.base">Back</a>
        <app-print-actions [target]="{ doc: 'sales', id: s.id }" [fileName]="s.invoiceNo ?? 'draft-' + k.noun.replace(' ', '-')" />
        @if (s.status === 'Posted' && s.kind === 'Invoice' && canManage()) {
          <a hlmBtn variant="outline" routerLink="/app/sales/returns/new" [queryParams]="{ from: s.id }" data-testid="sale-return-goods">Return goods</a>
        }
        @if (s.status === 'Draft' && canManage()) {
          <button hlmBtn variant="outline" type="button" [disabled]="busy()" (click)="remove(s)" data-testid="sale-delete">Delete</button>
          <a appShortcut="mod+e" hlmBtn variant="outline" [routerLink]="[k.base, s.id, 'edit']" data-testid="sale-edit">Edit</a>
          @if (canPost()) {
            <button hlmBtn type="button" [disabled]="busy()" (click)="post(s)" data-testid="sale-post">
              @if (busy()) {
                <hlm-spinner />
              }
              Post {{ k.noun }}
            </button>
          }
        }
      </app-page-header>

      <app-form-error-alert [message]="error()" title="Could not do that" />

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle class="flex flex-wrap items-center gap-2">
            <span class="tabular-nums">{{ (credit ? -s.total : s.total) | money }}</span>
            @if (credit) {
              <app-status-badge variant="warning" text="Credit" />
            }
            <app-status-badge [variant]="st.variant" [text]="st.label" />
            @if (overdue(s)) {
              <app-status-badge variant="danger" text="Overdue" />
            }
            @if (!s.customerPartyId) {
              <app-status-badge variant="neutral" text="Walk-in" />
            }
          </h2>
          <p hlmCardDescription>
            {{ s.date | appDate }} · {{ s.branchName }} · {{ s.storeName }} · {{ s.priceList }} prices
            @if (s.walkInPhone || s.customerPhone) { · {{ s.walkInPhone || s.customerPhone }} }
            @if (s.customerRef) { · ref {{ s.customerRef }} }
            @if (s.biltyNo) { · bilty {{ s.biltyNo }} }
            @if (s.vehicleNo) { · vehicle {{ s.vehicleNo }} }
            @if (s.dueDate) { · due {{ s.dueDate | appDate }} }
            @if (s.customerNtn) { · NTN {{ s.customerNtn }} }
            @if (s.customerStrn) { · STRN {{ s.customerStrn }} }
          </p>
          <div class="flex flex-wrap gap-x-6 gap-y-1 text-sm">
            @if (s.customerAccountId) {
              <a class="underline" [routerLink]="['/app/accounts/transactions/ledger', s.customerAccountId]">Customer ledger</a>
            }
            @if (s.journalEntryId) {
              <span>{{ s.kind === 'Return' ? 'Return voucher' : 'Sale voucher' }} <a class="bidi-ltr font-medium underline" [routerLink]="['/app/accounts/transactions/vouchers', s.journalEntryId]">{{ s.voucherNo }}</a></span>
            }
            @for (r of s.returns; track r.id) {
              <span>{{ r.kind === 'Return' ? 'Return' : 'Exchange' }}
                <a class="bidi-ltr font-medium underline" [routerLink]="[kinds[r.kind].base, r.id]">{{ r.no ?? 'draft' }}</a>
                {{ r.date | appDate }}{{ r.status === 'Draft' ? ' · draft' : '' }}</span>
            }
            @if (s.receiptEntryId) {
              <span>{{ credit ? 'Payment' : 'Receipt' }} <a class="bidi-ltr font-medium underline" [routerLink]="['/app/accounts/transactions/vouchers', s.receiptEntryId]">{{ s.receiptVoucherNo }}</a></span>
            }
          </div>
          @if (s.status === 'Cancelled') {
            <p class="text-destructive text-sm">Cancelled {{ s.cancelDate | appDate }}{{ s.cancelReason ? ': ' + s.cancelReason : '' }}</p>
          }
          @if (s.notes) {
            <p class="text-sm">{{ s.notes }}</p>
          }
        </div>
        <div hlmCardContent class="flex flex-col gap-4">
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable>
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh>#</th>
                  <th hlmTh>Product</th>
                  <th hlmTh class="text-end">Quantity</th>
                  <th hlmTh class="text-end">Rate</th>
                  <th hlmTh class="text-end">Discount</th>
                  <th hlmTh class="text-end">Amount</th>
                  @if (s.taxTotal) { <th hlmTh class="text-end">Tax</th> }
                  <th hlmTh class="text-end">Cost</th>
                  <th hlmTh class="text-end">Profit</th>
                  <th hlmTh>Batches</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (l of s.lines; track l.id) {
                  <tr hlmTr [class]="l.isReturn ? 'bg-destructive/5' : ''" [attr.data-return]="l.isReturn || null">
                    <td hlmTd class="tabular-nums">{{ l.lineNo }}</td>
                    <td hlmTd>
                      <span class="font-medium">{{ l.productName }}</span>
                      @if (l.isReturn) {
                        <span class="text-destructive ms-1 text-sm">· returned{{ l.returnOfNo ? ' from ' + l.returnOfNo : '' }}</span>
                      }
                      @if (l.variantName) {
                        <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                      }
                      <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.notes ? ' · ' + l.notes : '' }}</span>
                    </td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ qtyText(l) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.rate | money: '' : false }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">
                      @if (l.discountAmount) {
                        {{ l.discountAmount | money: '' : false }}{{ l.discountPercent ? ' (' + l.discountPercent + '%)' : '' }}
                      } @else { — }
                    </td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-destructive]="l.isReturn">{{ l.isReturn ? '−' : '' }}{{ l.amount | money: '' : false }}</td>
                    @if (s.taxTotal) {
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.isReturn && l.taxAmount ? '−' : '' }}{{ l.taxAmount | money: '' : false }}{{ l.taxAmount ? ' (' + l.taxPercent + '%)' : '' }}</td>
                    }
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.costAmount === null ? '—' : (l.costAmount | money: '' : false) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-destructive]="(l.profit ?? 0) < 0">
                      {{ l.profit === null ? '—' : (l.profit | money: '' : false) }}
                    </td>
                    <td hlmTd class="bidi-ltr text-xs">
                      @for (b of l.batches; track b.batchId) {
                        <span class="block tabular-nums">{{ b.batchNo }} · {{ fmt(b.baseQty) }} {{ l.baseUnitCode }} @ {{ b.unitCost | money: '' : false }}</span>
                      } @empty {
                        {{ l.batchNo ?? 'FIFO' }}
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
          <dl class="ms-auto grid w-full max-w-sm grid-cols-2 gap-x-4 gap-y-1 text-sm tabular-nums" data-testid="sale-detail-totals">
            <dt class="text-muted-foreground">Subtotal</dt><dd class="text-end">{{ s.subtotal | money }}</dd>
            @if (s.discount) {
              <dt class="text-muted-foreground">Bill discount</dt><dd class="text-end">−{{ s.discount | money }}</dd>
            }
            @if (s.freight) {
              <dt class="text-muted-foreground">Freight</dt><dd class="text-end">{{ s.freight | money }}</dd>
            }
            @if (s.taxTotal) {
              <dt class="text-muted-foreground">Sales tax</dt><dd class="text-end">{{ s.taxTotal | money }}</dd>
            }
            <dt class="font-medium">{{ credit ? 'Credit to customer' : 'Invoice total' }}</dt><dd class="text-end font-medium">{{ (credit ? -s.total : s.total) | money }}</dd>
            @if (s.receivedAmount) {
              <dt class="text-muted-foreground">{{ credit ? 'Paid back' : 'Received' }}{{ s.receivedAccountName ? ' · ' + s.receivedAccountName : '' }}</dt>
              <dd class="text-end">{{ (credit ? -s.receivedAmount : s.receivedAmount) | money }}</dd>
            }
            @if (s.outstanding !== null && s.customerPartyId && !credit) {
              <dt class="font-medium">Still to receive</dt>
              <dd class="text-end font-medium" [class.text-destructive]="overdue(s)" data-testid="sale-outstanding">{{ s.outstanding | money }}</dd>
            }
            @if (s.costTotal !== null) {
              <div class="col-span-2 my-1 border-t"></div>
              <dt class="text-muted-foreground">Cost of goods</dt><dd class="text-end">{{ s.costTotal | money }}</dd>
              <dt class="font-medium">Profit</dt>
              <dd class="text-end font-medium" [class.text-destructive]="(s.profit ?? 0) < 0" data-testid="sale-profit">{{ s.profit | money }}</dd>
            }
          </dl>
        </div>
      </section>

      @if (s.status === 'Posted' && canPost()) {
        <section hlmCard>
          <div hlmCardHeader>
            <h2 hlmCardTitle>Cancel this {{ k.noun }}</h2>
            <p hlmCardDescription>
              @if (!s.canCancel) {
                Goods were returned against it: cancel {{ s.returns.length === 1 ? 'that return' : 'those returns' }} first.
              } @else if (s.kind === 'Return') {
                Takes the goods back out of {{ s.storeName }} and reverses its vouchers; the customer owes again what was credited.
              } @else {
                Brings the goods back into {{ s.storeName }} at the cost they left at, and reverses its vouchers.
              }
            </p>
          </div>
          @if (s.canCancel) {
          <div hlmCardContent class="grid items-end gap-3 md:grid-cols-12">
            <div hlmField class="md:col-span-3">
              <label hlmFieldLabel for="cancel-date">Date</label>
              <app-date-picker inputId="cancel-date" [value]="cancelDate()" [min]="s.date" (valueChange)="cancelDate.set($event)" />
            </div>
            <div hlmField class="md:col-span-6">
              <label hlmFieldLabel for="cancel-reason">Reason</label>
              <input hlmInput id="cancel-reason" maxlength="500" autocomplete="off" [value]="cancelReason()" (input)="cancelReason.set($any($event.target).value)" />
            </div>
            <div class="md:col-span-3">
              <button hlmBtn variant="destructive" type="button" class="w-full" [disabled]="busy() || !cancelReason().trim() || !cancelDate()"
                (click)="cancel(s)" data-testid="sale-cancel">
                @if (busy()) {
                  <hlm-spinner />
                }
                Cancel {{ k.noun }}
              </button>
            </div>
          </div>
          }
        </section>
      }
    } @else {
      <app-document-skeleton [headers]="['#', 'Product', 'Quantity', 'Rate', 'Discount', 'Amount', 'Cost', 'Profit', 'Batches']" [end]="['Quantity', 'Rate', 'Discount', 'Amount', 'Cost', 'Profit']" />
    }
  `,
})
export class SaleDetailPage {
  private readonly api = inject(SalesApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);

  readonly id = input.required<string>();

  protected readonly canManage = this.permissions.can(Permissions.Sales.Manage);
  /** Posting and cancelling a posted invoice need the same right. */
  protected readonly canPost = this.permissions.can(Permissions.Sales.Post);

  protected readonly doc = new ResourceState<Sale>();
  protected readonly updatedAt = liveRefresh([LiveTopics.sales, LiveTopics.vouchers], () => this.doc.refresh(this.api.invoice(this.id())), {
    when: touches(() => this.id()),
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly cancelDate = signal(today());
  protected readonly cancelReason = signal('');

  protected readonly status = (s: Sale) => saleStatus(s.status);
  protected readonly kinds = SALE_KINDS;
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  private readonly todayIso = computed(() => today());

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.invoice(id)));
    });
    // The list's "Cancel…" lands here with #cancel: put the cursor in the reason, once.
    let focusCancel = inject(ActivatedRoute).snapshot.fragment === 'cancel';
    effect(() => {
      if (!focusCancel || this.doc.data()?.status !== 'Posted') return;
      focusCancel = false;
      setTimeout(() => document.getElementById('cancel-reason')?.focus());
    });
  }

  protected overdue(s: Sale): boolean {
    return s.status === 'Posted' && (s.outstanding ?? 0) > 0 && !!s.dueDate && s.dueDate < this.todayIso();
  }

  protected qtyText(l: SaleLine): string {
    return l.unitCode === l.baseUnitCode ? `${this.fmt(l.qty)} ${l.unitCode}` : `${this.fmt(l.qty)} ${l.unitCode} (${this.fmt(l.baseQty)} ${l.baseUnitCode})`;
  }

  protected async post(s: Sale): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Post this ${SALE_KINDS[s.kind].noun}?`,
      description: s.total < 0
        ? `Brings the goods back into ${s.storeName} and credits ${(-s.total).toLocaleString('en-PK')} to ${s.customerName}'s account. It cannot be edited after.`
        : `Takes the goods out of ${s.storeName} at their cost and adds ${s.total.toLocaleString('en-PK')} to ${s.customerName}'s account. It cannot be edited after.`,
      confirmLabel: 'Post',
    });
    if (ok) await this.run(this.api.post(s.id), (r) => `${r.invoiceNo} posted`);
  }

  protected async cancel(s: Sale): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Cancel ${s.invoiceNo}?`,
      description: s.kind === 'Return' ? 'The goods go back out of stock and its vouchers are reversed.' : 'The goods come back into stock and its vouchers are reversed.',
      confirmLabel: `Cancel ${SALE_KINDS[s.kind].noun}`,
      cancelLabel: 'Keep it',
      destructive: true,
    });
    if (ok) await this.run(this.api.cancel(s.id, this.cancelDate(), this.cancelReason().trim()), (r) => `${r.invoiceNo} cancelled`);
  }

  protected async remove(s: Sale): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `this draft ${SALE_KINDS[s.kind].noun}`,
      request: () => this.api.remove(s.id),
      success: 'Draft deleted',
    });
    if (deleted) await this.router.navigate([SALE_KINDS[s.kind].base]);
  }

  private async run(request: ReturnType<SalesApi['post']>, message: (s: Sale) => string): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      const result = await firstValueFrom(request);
      this.doc.data.set(result);
      toast.success(message(result));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
