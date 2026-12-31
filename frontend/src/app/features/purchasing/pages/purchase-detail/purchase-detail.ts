import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideBarcode, lucideEllipsis, lucidePencil, lucideReceipt, lucideUndo2 } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { DangerConfirm, DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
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
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { formatQty } from '../../../products/data-access/units.api';
import { Purchase, PURCHASE_KINDS, PurchaseLine, PurchasingApi, purchaseStatus } from '../../data-access/purchasing.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';
/**
 * /app/purchasing/purchases/:id, /grns/:id, /bills/:id and /returns/:id — a purchase, GRN, bill or return: its lines (at landed cost,
 * with the batches they made, the GRN lines billed, or the lines sent back), its vouchers, what is still owed, for a GRN the bills it
 * is on, and for a purchase or bill the returns of its goods.
 */
@Component({
  selector: 'app-purchase-detail-page',
  imports: [DocumentSkeleton, ShortcutKey, DangerZoneImports, DocImports, DocRelated, HlmBadgeImports,
    RouterLink, NgScrollbar, NgIcon, HlmButtonImports, HlmCardImports, HlmDialogImports, HlmDropdownMenuImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucideBarcode, lucideEllipsis, lucidePencil, lucideReceipt, lucideUndo2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the document" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/purchasing/purchases">Back to purchases</a>
      </app-empty-state>
    } @else if (doc.data(); as p) {
      @let st = status(p);
      @let k = kinds[p.kind];
      <app-page-header [title]="p.purchaseNo ?? 'Draft ' + k.noun" [description]="p.vendorName">
        <span status class="flex flex-wrap items-center gap-1.5">
          <app-status-badge [variant]="st.variant" [text]="st.label" />
          @if (overdue(p)) {
            <app-status-badge variant="danger" text="Overdue" />
          }
        </span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" [routerLink]="k.base"><ng-icon name="lucideArrowLeft" />Back</a>
        @if (canPrint() && p.kind !== 'Return') {
          <a hlmBtn variant="outline" routerLink="/app/products/print-labels" [queryParams]="{ source: 'purchase', id: p.id }" data-testid="purchase-labels"><ng-icon name="lucideBarcode" />Print labels</a>
        }
        @if (p.kind === 'Grn' && p.status === 'Posted' && canManage()) {
          <a hlmBtn variant="outline" [routerLink]="[kinds.Bill.base, 'new']" [queryParams]="{ grn: p.id }" data-testid="grn-make-bill"><ng-icon name="lucideReceipt" />Make bill</a>
        }
        @if ((p.kind === 'Direct' || p.kind === 'Bill') && p.status === 'Posted' && canManage()) {
          <a hlmBtn variant="outline" [routerLink]="[kinds.Return.base, 'new']" [queryParams]="{ from: p.id }" data-testid="purchase-return-goods"><ng-icon name="lucideUndo2" />Return goods</a>
        }
        @if (p.status === 'Draft' && canManage()) {
          <a appShortcut="mod+e" hlmBtn variant="outline" [routerLink]="[k.base, p.id, 'edit']" data-testid="purchase-edit"><ng-icon name="lucidePencil" />Edit</a>
          @if (canPost()) {
            <button hlmBtn type="button" [disabled]="busy()" (click)="post(p)" data-testid="purchase-post">
              @if (busy()) {
                <hlm-spinner />
              }
              {{ p.kind === 'Bill' ? 'Post bill' : p.kind === 'Return' ? 'Post return' : 'Post into stock' }}
            </button>
          }
        }
      </app-page-header>

      <app-form-error-alert [message]="error()" title="Could not do that" />
      @if (p.status === 'Cancelled') {
        <app-doc-cancelled [date]="p.cancelDate" [reason]="p.cancelReason" />
      }

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>{{ infoTitle[p.kind] }}</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Date" icon="lucideCalendar">{{ p.date | appDate }}</div>
            <div appFact label="Branch" icon="lucideBuilding2">{{ p.branchName }}</div>
            <div appFact label="Store" icon="lucideWarehouse">{{ p.storeName }}</div>
            @if (p.vendorBillNo) {
              <div appFact [label]="p.kind === 'Grn' ? 'Vendor challan' : p.kind === 'Return' ? 'Debit note' : 'Vendor bill'" icon="lucideHash"><span class="bidi-ltr">{{ p.vendorBillNo }}</span></div>
            }
            @if (p.dueDate) {
              <div appFact label="Due date" icon="lucideCalendarClock">{{ p.dueDate | appDate }}</div>
            }
            @if (p.gatePassNo) {
              <div appFact label="Gate pass" icon="lucideFileText"><span class="bidi-ltr">{{ p.gatePassNo }}</span></div>
            }
            @if (p.transporter || p.biltyNo || p.vehicleNo || p.driverName) {
              <div appFact label="Transport" icon="lucideTruck">{{ join(p.transporter, p.biltyNo && 'Bilty ' + p.biltyNo, p.vehicleNo && 'Vehicle ' + p.vehicleNo, p.driverName && 'Driver ' + p.driverName) }}</div>
            }
          </dl>
          @if (p.notes) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ p.notes }}</p>
          }
        </div>
      </section>

      <div class="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
        <section hlmCard>
          <div hlmCardHeader class="flex items-center justify-between gap-2">
            <h2 hlmCardTitle>Items</h2>
            <span hlmBadge variant="secondary" class="tabular-nums">{{ p.lines.length }} {{ p.lines.length === 1 ? 'line' : 'lines' }}</span>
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
                    @if (hasCharges(p)) { <th hlmTh class="text-end">Discount</th> }
                    <th hlmTh class="text-end">Amount</th>
                    @if (p.taxTotal) { <th hlmTh class="text-end">Tax</th> }
                    @if (hasCharges(p)) { <th hlmTh class="text-end">Charges</th> }
                    <th hlmTh class="text-end">Cost / unit</th>
                    <th hlmTh>Batch</th>
                    @if (canReweigh(p)) { <th hlmTh class="w-10"><span class="sr-only">Actions</span></th> }
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (l of p.lines; track l.id) {
                    <tr hlmTr>
                      <td hlmTd class="text-muted-foreground tabular-nums">{{ l.lineNo }}</td>
                      <td hlmTd>
                        <span class="font-medium">{{ l.productName }}</span>
                        @if (l.variantName) {
                          <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                        }
                        <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.weightSlipNo ? ' · slip ' + l.weightSlipNo : '' }}{{ l.notes ? ' · ' + l.notes : '' }}{{ l.orderNo ? ' · on ' + l.orderNo : '' }}{{ l.grnNo ? ' · ' + l.grnNo : '' }}{{ l.returnOfNo ? ' · from ' + l.returnOfNo : '' }}{{ l.grnRate !== null && l.grnRate !== l.rate ? ' · GRN rate ' + l.grnRate : '' }}</span>
                      </td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums whitespace-nowrap">{{ qtyText(l) }}
                        @if (l.weighedBaseQty != null && l.weighedBaseQty !== l.baseQty) {
                          <span class="text-muted-foreground block text-xs" data-testid="purchase-line-weighed">Weighed {{ fmt(l.weighedBaseQty) }} {{ l.baseUnitCode }}</span>
                        }
                      </td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.rate | money: '' : false }}</td>
                      @if (hasCharges(p)) {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">
                          @if (l.discountAmount) {
                            {{ l.discountAmount | money: '' : false }}{{ l.discountPercent ? ' (' + l.discountPercent + '%)' : '' }}
                          } @else { <span class="text-muted-foreground">—</span> }
                        </td>
                      }
                      <td hlmTd class="bidi-ltr text-end font-medium tabular-nums">{{ l.amount | money: '' : false }}</td>
                      @if (p.taxTotal) {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.taxAmount | money: '' : false }}{{ l.taxAmount ? ' (' + l.taxPercent + '%)' : '' }}</td>
                      }
                      @if (hasCharges(p)) {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.landedShare ? (l.landedShare | money: '' : false) : '—' }}</td>
                      }
                      <td hlmTd class="bidi-ltr text-end tabular-nums whitespace-nowrap">
                        @if (l.unitCost !== null) {
                          {{ l.unitCost | money: '' : false }} / {{ l.baseUnitCode }}
                        } @else { <span class="text-muted-foreground">—</span> }
                      </td>
                      <td hlmTd class="bidi-ltr">{{ l.batchNo ?? '—' }}
                        @if (l.expiry || l.mfgDate) {
                          <span class="text-muted-foreground block text-xs">{{ l.mfgDate ? 'Mfg ' + (l.mfgDate | appDate) : '' }}{{ l.mfgDate && l.expiry ? ' · ' : '' }}{{ l.expiry ? 'Exp ' + (l.expiry | appDate) : '' }}</span>
                        }
                      </td>
                      @if (canReweigh(p)) {
                        <td hlmTd class="text-end">
                          @if (l.batchNo) {
                            <button hlmBtn variant="ghost" size="icon-sm" type="button" [hlmDropdownMenuTrigger]="lineMenu" align="end" [attr.aria-label]="'Actions for line ' + l.lineNo">
                              <ng-icon name="lucideEllipsis" />
                            </button>
                            <ng-template #lineMenu>
                              <hlm-dropdown-menu class="w-52">
                                <button hlmDropdownMenuItem (triggered)="openReweigh(l)" data-testid="purchase-line-reweigh">Correct weight…</button>
                              </hlm-dropdown-menu>
                            </ng-template>
                          }
                        </td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
            </ng-scrollbar>
          </div>
        </section>

        <section hlmCard data-testid="purchase-detail-totals">
          <div hlmCardHeader><h2 hlmCardTitle>Summary</h2></div>
          <dl appTotals hlmCardContent>
            <div appTotal label="Subtotal">{{ p.subtotal | money }}</div>
            @if (p.freight) {
              <div appTotal label="Freight">{{ p.freight | money }}</div>
            }
            @if (p.otherCharges) {
              <div appTotal label="Other charges">{{ p.otherCharges | money }}</div>
            }
            @if (p.discount) {
              <div appTotal label="Bill discount">−{{ p.discount | money }}</div>
            }
            @if (p.taxTotal) {
              <div appTotal label="Sales tax">{{ p.taxTotal | money }}</div>
            }
            <div appTotal [label]="p.kind === 'Grn' ? 'Value received' : p.kind === 'Return' ? 'Return total' : 'Bill total'" strong rule class="text-base">{{ p.total | money }}</div>
            @if (p.paidAmount) {
              <div appTotal [label]="'Paid now' + (p.paidFromName ? ' · ' + p.paidFromName : '')">{{ p.paidAmount | money }}</div>
            }
            @if (p.outstanding !== null) {
              <div appTotal label="Still owed" strong data-testid="purchase-outstanding"
                [class]="overdue(p) ? 'text-destructive' : p.outstanding === 0 ? 'text-success' : ''">{{ p.outstanding | money }}</div>
            }
          </dl>
        </section>
      </div>

      <app-doc-related [entityId]="p.id" [createdAt]="p.createdAt" [version]="p.status">
        <a class="text-primary font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/ledger', p.vendorAccountId]">Vendor ledger</a>
        @if (p.journalEntryId) {
          <span><span class="text-muted-foreground">{{ voucherLabel[p.kind] }}</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', p.journalEntryId]">{{ p.voucherNo }}</a></span>
        }
        @if (p.paymentEntryId) {
          <span><span class="text-muted-foreground">Payment</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', p.paymentEntryId]">{{ p.paymentVoucherNo }}</a></span>
        }
        @if (p.kind === 'Grn' && p.status === 'Posted') {
          <span data-testid="grn-bills">
            @if (liveBills(p).length) {
              <span class="text-muted-foreground">Billed on</span>
              @for (b of liveBills(p); track b.id; let last = $last) {
                <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="[kinds.Bill.base, b.id]">{{ b.purchaseNo ?? 'a draft bill' }}</a>{{ last ? '' : ',' }}
              }
            } @else {
              <span class="text-muted-foreground">Not billed yet: nothing is owed to the vendor until its bill is posted.</span>
              <span class="text-muted-foreground block" data-testid="grn-return-hint">
                Goods going back? Before the bill: {{ p.canCancel ? 'unpost it and correct the quantity.' : 'make its bill first (some of it is used already).' }}
                After the bill: Return goods on the bill.
              </span>
            }
          </span>
        }
        @if (liveReturns(p).length) {
          <span data-testid="purchase-returns"><span class="text-muted-foreground">Goods sent back on</span>
            @for (r of liveReturns(p); track r.id; let last = $last) {
              <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="[kinds.Return.base, r.id]">{{ r.purchaseNo ?? 'a draft return' }}</a>{{ last ? '' : ',' }}
            }
          </span>
        }
      </app-doc-related>

      @if ((p.status === 'Posted' && canPost()) || (p.status === 'Draft' && canManage())) {
        <app-danger-zone>
          @if (p.status === 'Posted') {
            @if (canManage() && p.canCancel) {
              <app-danger-action title="Unpost and edit" actionLabel="Unpost" testId="purchase-unpost" withDate="false" withReason="false"
                [busy]="busy()" (confirmed)="unpost(p)">
                {{ unpostText[p.kind] }} It becomes a draft again with the same number; post it again when it is right.
              </app-danger-action>
            }
            <app-danger-action [title]="'Cancel this ' + k.noun" [actionLabel]="'Cancel ' + k.noun" testId="purchase-cancel" [minDate]="p.date" [maxReason]="500"
              [busy]="busy()" [(open)]="cancelOpen" [blocked]="cancelBlocked(p)" (confirmed)="cancel(p, $event)">
              @if (p.kind === 'Return') {
                Brings the goods back into {{ p.storeName }}, into the same batches, and reverses its voucher.
              } @else if (p.kind === 'Bill') {
                Reverses its voucher and any payment with it; its GRN lines can then be billed again. No stock moves.
              } @else {
                Takes the stock back out of {{ p.storeName }} and reverses its vouchers. The number stays used.
              }
            </app-danger-action>
          } @else {
            <app-danger-action title="Delete this draft" actionLabel="Delete draft" testId="purchase-delete" withDate="false" withReason="false"
              [busy]="busy()" (confirmed)="remove(p)">
              Removes the draft for good. Nothing was posted, so stock and accounts are not touched.
            </app-danger-action>
          }
        </app-danger-zone>
      }
    } @else {
      <app-document-skeleton [headers]="['#', 'Product', 'Quantity', 'Rate', 'Amount', 'Cost / unit', 'Batch']" [end]="['Quantity', 'Rate', 'Amount', 'Cost / unit']" />
    }

    <hlm-dialog [state]="reweighLine() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && reweighLine.set(null)">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-md">
        @if (reweighLine(); as l) {
          <hlm-dialog-header>
            <h3 hlmDialogTitle class="text-lg font-semibold pe-8 break-words">Correct the weight of {{ l.productName }}</h3>
            <p hlmDialogDescription>
              The lot {{ l.batchNo }} is set to the new weight. The bill and {{ doc.data()?.vendorName }}'s account do not change; the cost a {{ l.baseUnitCode }} of what is left follows.
            </p>
          </hlm-dialog-header>
          <div class="grid gap-4">
            <div hlmField>
              <label hlmFieldLabel for="reweigh-qty">Weight now ({{ l.unitCode }})</label>
              <input hlmInput id="reweigh-qty" type="number" min="0" step="any" class="text-end tabular-nums" autocomplete="off"
                [value]="reweighQty()" (input)="reweighQty.set($any($event.target).value)" data-testid="reweigh-qty" />
              <p hlmFieldDescription class="bidi-ltr">Now {{ fmt((l.weighedBaseQty ?? l.baseQty) / l.factor) }} {{ l.unitCode }} · billed {{ fmt(l.qty) }} {{ l.unitCode }}</p>
            </div>
            <div hlmField>
              <label hlmFieldLabel for="reweigh-reason">Reason</label>
              <input hlmInput id="reweigh-reason" maxlength="300" autocomplete="off" placeholder="e.g. scale slip no."
                [value]="reweighReason()" (input)="reweighReason.set($any($event.target).value)" />
            </div>
          </div>
          <hlm-dialog-footer>
            <button hlmBtn variant="outline" type="button" (click)="reweighLine.set(null)">Cancel</button>
            <button hlmBtn type="button" [disabled]="busy() || !(+reweighQty() > 0)" (click)="reweigh(l)" data-testid="reweigh-save">
              @if (busy()) { <hlm-spinner /> }
              Save weight
            </button>
          </hlm-dialog-footer>
        }
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class PurchaseDetailPage {
  private readonly api = inject(PurchasingApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);

  readonly id = input.required<string>();

  protected readonly canManage = this.permissions.can(Permissions.Purchases.Manage);
  protected readonly canPost = this.permissions.can(Permissions.Purchases.Post);
  protected readonly canPrint = this.permissions.can(Permissions.Barcodes.Print);
  /** Cancelling a posted purchase needs the same right as posting one. */
  protected readonly canCancelPerm = this.canPost;

  protected readonly doc = new ResourceState<Purchase>();
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases, LiveTopics.vouchers], () => this.doc.refresh(this.api.purchase(this.id())), {
    when: touches(() => this.id()),
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly cancelOpen = signal(false);
  protected readonly reweighLine = signal<PurchaseLine | null>(null);
  protected readonly reweighQty = signal<string>('');
  protected readonly reweighReason = signal('');
  /** A posted purchase or GRN brought the stock in, so its lots can be weighed again. */
  protected readonly canReweigh = (p: Purchase) => p.status === 'Posted' && (p.kind === 'Direct' || p.kind === 'Grn') && this.canPost();

  protected readonly status = (p: Purchase) => purchaseStatus(p.status);
  protected readonly kinds = PURCHASE_KINDS;
  protected readonly liveBills = (p: Purchase) => (p.bills ?? []).filter((b) => b.status !== 'Cancelled');
  protected readonly liveReturns = (p: Purchase) => (p.returns ?? []).filter((r) => r.status !== 'Cancelled');
  /** Discount and charges are typed on a purchase or bill; a GRN and a return have none. */
  protected readonly hasCharges = (p: Purchase) => p.kind === 'Direct' || p.kind === 'Bill';
  protected readonly voucherLabel: Record<Purchase['kind'], string> = {
    Direct: 'Purchase voucher', Grn: 'Goods received voucher', Bill: 'Purchase voucher', Return: 'Purchase return voucher',
  };
  protected readonly infoTitle: Record<Purchase['kind'], string> = {
    Direct: 'Purchase information', Grn: 'Goods received information', Bill: 'Bill information', Return: 'Return information',
  };
  protected readonly unpostText: Record<Purchase['kind'], string> = {
    Direct: 'Reverses its vouchers and takes its stock out.', Grn: 'Reverses its voucher and takes its stock out.',
    Bill: 'Reverses its vouchers.', Return: 'Reverses its voucher and brings the goods back into stock.',
  };
  protected readonly join = (...parts: (string | null | false)[]) => parts.filter(Boolean).join(' · ');
  /** Why cancelling is not possible now, in the order the server checks it, or null. */
  protected cancelBlocked(p: Purchase): string | null {
    if (this.liveReturns(p).length) return 'Goods of it are on a return. Cancel or delete that return first.';
    if (p.canCancel) return null;
    if (p.kind === 'Grn' && this.liveBills(p).length) return 'It is on a bill. Cancel or delete that bill first.';
    return 'Some of its stock has already been used or moved, so it cannot be cancelled. Return it to the vendor instead.';
  }
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  private readonly todayIso = computed(() => today());

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.purchase(id)));
    });
    // The list's "Cancel…" lands here with #cancel: open the danger zone's cancel, once.
    let openCancel = inject(ActivatedRoute).snapshot.fragment === 'cancel';
    effect(() => {
      if (!openCancel || this.doc.data()?.status !== 'Posted') return;
      openCancel = false;
      this.cancelOpen.set(true);
    });
  }

  protected overdue(p: Purchase): boolean {
    return p.status === 'Posted' && (p.outstanding ?? 0) > 0 && !!p.dueDate && p.dueDate < this.todayIso();
  }

  protected qtyText(l: PurchaseLine): string {
    return l.unitCode === l.baseUnitCode ? `${this.fmt(l.qty)} ${l.unitCode}` : `${this.fmt(l.qty)} ${l.unitCode} (${this.fmt(l.baseQty)} ${l.baseUnitCode})`;
  }

  protected async post(p: Purchase): Promise<void> {
    const amount = p.total.toLocaleString('en-PK');
    const description = {
      Direct: `Brings the stock into ${p.storeName} at landed cost and adds ${amount} to ${p.vendorName}'s account. To correct it later, unpost it.`,
      Grn: `Brings the stock into ${p.storeName} at the GRN rates (${amount}). ${p.vendorName} is owed nothing until the bill is posted.`,
      Bill: `Adds ${amount} to ${p.vendorName}'s account for the goods on its GRNs. No stock moves. To correct it later, unpost it.`,
      Return: `Sends the goods out of ${p.storeName} and takes ${amount} off what ${p.vendorName} is owed. To correct it later, unpost it.`,
    }[p.kind];
    const ok = await this.confirm.ask({ title: `Post this ${PURCHASE_KINDS[p.kind].noun}?`, description, confirmLabel: 'Post' });
    if (ok) await this.run(this.api.post(p.id), (r) => `${r.purchaseNo} posted${{ Bill: '', Return: ': goods out of stock' }[r.kind as string] ?? ' into stock'}`);
  }

  /** The danger zone's second click is the confirmation. */
  protected cancel(p: Purchase, c: DangerConfirm): Promise<void> {
    return this.run(this.api.cancel(p.id, c.date, c.reason), (r) => `${r.purchaseNo} cancelled`);
  }

  /** Back to a draft (vouchers reversed, stock out, same number), then straight to its form. */
  protected async unpost(p: Purchase): Promise<void> {
    await this.run(this.api.unpost(p.id), (r) => `${r.purchaseNo} is a draft again`);
    if (this.doc.data()?.status === 'Draft') await this.router.navigate([PURCHASE_KINDS[p.kind].base, p.id, 'edit']);
  }

  protected openReweigh(l: PurchaseLine): void {
    this.reweighQty.set(String(this.fmt((l.weighedBaseQty ?? l.baseQty) / l.factor)).replace(/,/g, ''));
    this.reweighReason.set('');
    this.reweighLine.set(l);
  }

  protected async reweigh(l: PurchaseLine): Promise<void> {
    this.busy.set(true);
    try {
      const result = await firstValueFrom(this.api.reweigh(this.id(), l.id, +this.reweighQty(), this.reweighReason().trim() || null));
      this.doc.data.set(result);
      this.reweighLine.set(null);
      toast.success(`${l.productName}: weight corrected`);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  protected async remove(p: Purchase): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.remove(p.id));
      toast.success('Draft deleted');
      await this.router.navigate([PURCHASE_KINDS[p.kind].base]);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  private async run(request: ReturnType<PurchasingApi['post']>, message: (p: Purchase) => string): Promise<void> {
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
