import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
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
import { DangerConfirm, DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucidePencil, lucideUndo2 } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
/** /app/sales/invoices/:id and /app/sales/returns/:id — a sale invoice or a sales return: its lines with cost and profit, the batches they took, its vouchers, and what is still to come in. */
@Component({
  selector: 'app-sale-detail-page',
  imports: [DocumentSkeleton, ShortcutKey, DangerZoneImports, DocImports, DocRelated, NgIcon, HlmBadgeImports,
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, PrintActions, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucidePencil, lucideUndo2 })],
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
        <span status class="flex flex-wrap items-center gap-1.5">
          <app-status-badge [variant]="st.variant" [text]="st.label" />
          @if (credit) {
            <app-status-badge variant="warning" text="Credit" />
          }
          @if (overdue(s)) {
            <app-status-badge variant="danger" text="Overdue" />
          }
          @if (!s.customerPartyId) {
            <app-status-badge variant="neutral" text="Walk-in" />
          }
        </span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" [routerLink]="k.base"><ng-icon name="lucideArrowLeft" />Back</a>
        <app-print-actions [target]="{ doc: 'sales', id: s.id }" [fileName]="s.invoiceNo ?? 'draft-' + k.noun.replace(' ', '-')" />
        @if (s.status === 'Posted' && s.kind === 'Invoice' && canManage()) {
          <a hlmBtn variant="outline" routerLink="/app/sales/returns/new" [queryParams]="{ from: s.id }" data-testid="sale-return-goods"><ng-icon name="lucideUndo2" />Return goods</a>
        }
        @if (s.status === 'Draft' && canManage()) {
          <a appShortcut="mod+e" hlmBtn variant="outline" [routerLink]="[k.base, s.id, 'edit']" data-testid="sale-edit"><ng-icon name="lucidePencil" />Edit</a>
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
      @if (s.status === 'Cancelled') {
        <app-doc-cancelled [date]="s.cancelDate" [reason]="s.cancelReason" />
      }

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>{{ s.kind === 'Return' ? 'Return' : 'Invoice' }} information</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Date" icon="lucideCalendar">{{ s.date | appDate }}</div>
            <div appFact label="Branch" icon="lucideBuilding2">{{ s.branchName }}</div>
            <div appFact label="Store" icon="lucideWarehouse">{{ s.storeName }}</div>
            <div appFact label="Price list" icon="lucideTag">{{ s.priceList }} prices</div>
            @if (s.dueDate) {
              <div appFact label="Due date" icon="lucideCalendarClock">{{ s.dueDate | appDate }}</div>
            }
            @if (s.walkInPhone || s.customerPhone; as phone) {
              <div appFact label="Phone" icon="lucidePhone"><span class="bidi-ltr">{{ phone }}</span></div>
            }
            @if (s.customerRef) {
              <div appFact label="Customer ref" icon="lucideHash"><span class="bidi-ltr">{{ s.customerRef }}</span></div>
            }
            @if (s.biltyNo || s.vehicleNo) {
              <div appFact label="Transport" icon="lucideTruck">{{ join(s.biltyNo && 'Bilty ' + s.biltyNo, s.vehicleNo && 'Vehicle ' + s.vehicleNo) }}</div>
            }
            @if (s.customerNtn || s.customerStrn) {
              <div appFact label="Tax numbers" icon="lucideLandmark">{{ join(s.customerNtn && 'NTN ' + s.customerNtn, s.customerStrn && 'STRN ' + s.customerStrn) }}</div>
            }
          </dl>
          @if (s.notes) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ s.notes }}</p>
          }
        </div>
      </section>

      <div class="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
        <section hlmCard>
          <div hlmCardHeader class="flex items-center justify-between gap-2">
            <h2 hlmCardTitle>Items</h2>
            <span hlmBadge variant="secondary" class="tabular-nums">{{ s.lines.length }} {{ s.lines.length === 1 ? 'line' : 'lines' }}</span>
          </div>
          <div hlmCardContent>
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh class="w-8">#</th>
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
                      <td hlmTd class="text-muted-foreground tabular-nums">{{ l.lineNo }}</td>
                      <td hlmTd>
                        <span class="font-medium">{{ l.productName }}</span>
                        @if (l.variantName) {
                          <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                        }
                        @if (l.isReturn) {
                          <span class="text-destructive ms-1 text-sm">· returned{{ l.returnOfNo ? ' from ' + l.returnOfNo : '' }}</span>
                        }
                        <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.notes ? ' · ' + l.notes : '' }}</span>
                      </td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums whitespace-nowrap">{{ qtyText(l) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.rate | money: '' : false }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">
                        @if (l.discountAmount) {
                          {{ l.discountAmount | money: '' : false }}{{ l.discountPercent ? ' (' + l.discountPercent + '%)' : '' }}
                        } @else { <span class="text-muted-foreground">—</span> }
                      </td>
                      <td hlmTd class="bidi-ltr text-end font-medium tabular-nums" [class.text-destructive]="l.isReturn">{{ l.isReturn ? '−' : '' }}{{ l.amount | money: '' : false }}</td>
                      @if (s.taxTotal) {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.isReturn && l.taxAmount ? '−' : '' }}{{ l.taxAmount | money: '' : false }}{{ l.taxAmount ? ' (' + l.taxPercent + '%)' : '' }}</td>
                      }
                      <td hlmTd class="bidi-ltr text-muted-foreground text-end tabular-nums">{{ l.costAmount === null ? '—' : (l.costAmount | money: '' : false) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-destructive]="(l.profit ?? 0) < 0" [class.text-success]="(l.profit ?? 0) > 0">
                        {{ l.profit === null ? '—' : (l.profit | money: '' : false) }}
                      </td>
                      <td hlmTd class="bidi-ltr text-muted-foreground text-xs">
                        @for (b of l.batches; track b.batchId) {
                          <span class="block tabular-nums whitespace-nowrap">{{ b.batchNo }} · {{ fmt(b.baseQty) }} {{ l.baseUnitCode }} @ {{ b.unitCost | money: '' : false }}</span>
                        } @empty {
                          {{ l.batchNo ?? 'FIFO' }}
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </ng-scrollbar>
          </div>
        </section>

        <section hlmCard data-testid="sale-detail-totals">
          <div hlmCardHeader><h2 hlmCardTitle>Summary</h2></div>
          <dl appTotals hlmCardContent>
            <div appTotal label="Subtotal">{{ s.subtotal | money }}</div>
            @if (s.discount) {
              <div appTotal label="Bill discount">−{{ s.discount | money }}</div>
            }
            @if (s.freight) {
              <div appTotal label="Freight">{{ s.freight | money }}</div>
            }
            @if (s.taxTotal) {
              <div appTotal label="Sales tax">{{ s.taxTotal | money }}</div>
            }
            <div appTotal [label]="credit ? 'Credit to customer' : (s.kind === 'Return' ? 'Return total' : 'Invoice total')" strong rule class="text-base">
              {{ (credit ? -s.total : s.total) | money }}
            </div>
            @if (s.receivedAmount) {
              <div appTotal [label]="(credit ? 'Paid back' : 'Received') + (s.receivedAccountName ? ' · ' + s.receivedAccountName : '')">
                {{ (credit ? -s.receivedAmount : s.receivedAmount) | money }}
              </div>
            }
            @if (s.outstanding !== null && s.customerPartyId && !credit) {
              <div appTotal label="Still to receive" strong data-testid="sale-outstanding"
                [class]="overdue(s) ? 'text-destructive' : s.outstanding === 0 ? 'text-success' : ''">{{ s.outstanding | money }}</div>
            }
            @if (s.costTotal !== null) {
              <div appTotal label="Cost of goods" rule>{{ s.costTotal | money }}</div>
              <div appTotal label="Profit" strong data-testid="sale-profit"
                [class]="(s.profit ?? 0) < 0 ? 'text-destructive' : (s.profit ?? 0) > 0 ? 'text-success' : ''">{{ s.profit | money }}</div>
            }
          </dl>
        </section>
      </div>

      <app-doc-related [entityId]="s.id" [createdAt]="s.createdAt" [version]="s.status">
        @if (s.customerAccountId) {
          <a class="text-primary font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/ledger', s.customerAccountId]">Customer ledger</a>
        }
        @if (s.journalEntryId) {
          <span><span class="text-muted-foreground">{{ s.kind === 'Return' ? 'Return voucher' : 'Sale voucher' }}</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', s.journalEntryId]">{{ s.voucherNo }}</a></span>
        }
        @if (s.receiptEntryId) {
          <span><span class="text-muted-foreground">{{ credit ? 'Payment' : 'Receipt' }}</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', s.receiptEntryId]">{{ s.receiptVoucherNo }}</a></span>
        }
        @for (r of s.returns; track r.id) {
          <span><span class="text-muted-foreground">{{ r.kind === 'Return' ? 'Return' : 'Exchange' }}</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="[kinds[r.kind].base, r.id]">{{ r.no ?? 'draft' }}</a>
            <span class="text-muted-foreground ms-1">{{ r.date | appDate }}{{ r.status === 'Draft' ? ' · draft' : '' }}</span></span>
        }
      </app-doc-related>

      @if ((s.status === 'Posted' && canPost()) || (s.status === 'Draft' && canManage())) {
        <app-danger-zone>
          @if (s.status === 'Posted') {
            <app-danger-action [title]="'Cancel this ' + k.noun" [actionLabel]="'Cancel ' + k.noun" testId="sale-cancel" [minDate]="s.date" [maxReason]="500"
              [busy]="busy()" [(open)]="cancelOpen"
              [blocked]="s.canCancel ? null : 'Goods were returned against it: cancel ' + (s.returns.length === 1 ? 'that return' : 'those returns') + ' first.'"
              (confirmed)="cancel(s, $event)">
              @if (s.kind === 'Return') {
                Takes the goods back out of {{ s.storeName }} and reverses its vouchers; the customer owes again what was credited.
              } @else {
                Brings the goods back into {{ s.storeName }} at the cost they left at, and reverses its vouchers. The number stays used.
              }
            </app-danger-action>
          } @else {
            <app-danger-action [title]="'Delete this draft'" actionLabel="Delete draft" testId="sale-delete" withDate="false" withReason="false"
              [busy]="busy()" (confirmed)="remove(s)">
              Removes the draft for good. Nothing was posted, so stock and accounts are not touched.
            </app-danger-action>
          }
        </app-danger-zone>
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
  protected readonly cancelOpen = signal(false);

  protected readonly status = (s: Sale) => saleStatus(s.status);
  protected readonly kinds = SALE_KINDS;
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  private readonly todayIso = computed(() => today());

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.invoice(id)));
    });
    // The list's "Cancel…" lands here with #cancel: open the danger zone's cancel, once.
    let openCancel = inject(ActivatedRoute).snapshot.fragment === 'cancel';
    effect(() => {
      if (!openCancel || this.doc.data()?.status !== 'Posted') return;
      openCancel = false;
      this.cancelOpen.set(true);
    });
  }

  protected readonly join = (...parts: (string | null | false)[]) => parts.filter(Boolean).join(' · ');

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

  /** The danger zone's second click is the confirmation. */
  protected cancel(s: Sale, c: DangerConfirm): Promise<void> {
    return this.run(this.api.cancel(s.id, c.date, c.reason), (r) => `${r.invoiceNo} cancelled`);
  }

  protected async remove(s: Sale): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.remove(s.id));
      toast.success('Draft deleted');
      await this.router.navigate([SALE_KINDS[s.kind].base]);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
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
