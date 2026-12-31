import { ChangeDetectionStrategy, Component, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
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
import { formatQty } from '../../../products/data-access/units.api';
import { PURCHASE_KINDS, PurchaseOrder, purchaseStatus, PurchasingApi } from '../../data-access/purchasing.api';
import { orderProgress } from '../orders-list/orders-list';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';
import { DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideLock, lucideLockOpen, lucidePackageCheck, lucidePencil } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
/** /app/purchasing/orders/:id — an order: each line ordered, received and still to come, and the GRNs that received it. */
@Component({
  selector: 'app-order-detail-page',
  imports: [DocumentSkeleton, ShortcutKey, DangerZoneImports, DocImports, DocRelated, NgIcon, HlmBadgeImports, 
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucideLock, lucideLockOpen, lucidePackageCheck, lucidePencil })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the purchase order" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/purchasing/orders">Back to purchase orders</a>
      </app-empty-state>
    } @else if (doc.data(); as o) {
      @let pr = progress(o);
      <app-page-header [title]="o.orderNo" [description]="o.vendorName">
        <span status><app-status-badge [variant]="pr.variant" [text]="pr.text" /></span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/purchasing/orders"><ng-icon name="lucideArrowLeft" />Back</a>
        @if (canManage()) {
          @if (o.canChange) {
            <a appShortcut="mod+e" hlmBtn variant="outline" [routerLink]="['/app/purchasing/orders', o.id, 'edit']" data-testid="order-edit"><ng-icon name="lucidePencil" />Edit</a>
          }
          <button hlmBtn variant="outline" type="button" [disabled]="busy()" (click)="setClosed(o, o.status === 'Open')" data-testid="order-close">
            <ng-icon [name]="o.status === 'Open' ? 'lucideLock' : 'lucideLockOpen'" />{{ o.status === 'Open' ? 'Close order' : 'Open again' }}
          </button>
          @if (o.status === 'Open' && o.received < 1) {
            <a hlmBtn [routerLink]="['/app/purchasing/grns/new']" [queryParams]="{ order: o.id }" data-testid="order-receive"><ng-icon name="lucidePackageCheck" />Receive goods</a>
          }
        }
      </app-page-header>

      <app-form-error-alert [message]="error()" title="Could not do that" />

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>Order information</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Order date" icon="lucideCalendar">{{ o.date | appDate }}</div>
            <div appFact label="Branch" icon="lucideBuilding2">{{ o.branchName }}</div>
            <div appFact label="Deliver to" icon="lucideWarehouse">{{ o.storeName }}</div>
            @if (o.expectedDate) {
              <div appFact label="Expected" icon="lucideCalendarClock">{{ o.expectedDate | appDate }}</div>
            }
          </dl>
          @if (o.notes) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ o.notes }}</p>
          }
          @if (!o.canChange && o.status === 'Open') {
            <p class="text-muted-foreground text-sm">Goods are received on it, so it is not edited any more. If the rest is not coming, close it.</p>
          }
        </div>
      </section>

      <div class="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
        <section hlmCard>
          <div hlmCardHeader class="flex items-center justify-between gap-2">
            <h2 hlmCardTitle>Items</h2>
            <span hlmBadge variant="secondary" class="tabular-nums">{{ o.lines.length }} {{ o.lines.length === 1 ? 'line' : 'lines' }}</span>
          </div>
          <div hlmCardContent>
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh class="w-8">#</th>
                    <th hlmTh>Product</th>
                    <th hlmTh class="text-end">Ordered</th>
                    <th hlmTh class="text-end">Received</th>
                    <th hlmTh class="text-end">To come</th>
                    <th hlmTh class="text-end">Rate</th>
                    <th hlmTh class="text-end">Amount</th>
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (l of o.lines; track l.id) {
                    <tr hlmTr>
                      <td hlmTd class="text-muted-foreground tabular-nums">{{ l.lineNo }}</td>
                      <td hlmTd>
                        <span class="font-medium">{{ l.productName }}</span>
                        @if (l.variantName) {
                          <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                        }
                        <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.notes ? ' · ' + l.notes : '' }}</span>
                      </td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums whitespace-nowrap">{{ fmt(l.qty) }} {{ l.unitCode }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-success]="!l.remainingQty && l.receivedQty">{{ fmt(l.receivedQty) }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-muted-foreground]="!l.remainingQty">{{ l.remainingQty ? fmt(l.remainingQty) : '—' }}</td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.rate | money: '' : false }}</td>
                      <td hlmTd class="bidi-ltr text-end font-medium tabular-nums">{{ l.amount | money: '' : false }}</td>
                    </tr>
                  }
                </tbody>
              </table>
            </ng-scrollbar>
          </div>
        </section>

        <section hlmCard>
          <div hlmCardHeader><h2 hlmCardTitle>Summary</h2></div>
          <dl appTotals hlmCardContent>
            <div appTotal label="Order value" strong class="text-base">{{ o.total | money }}</div>
            <div appTotal label="Received" rule>{{ percent(o.received) }}</div>
            <div class="bg-muted h-1.5 overflow-hidden rounded-full" role="progressbar" aria-label="Received" [attr.aria-valuenow]="percent(o.received)"
              aria-valuemin="0" aria-valuemax="100">
              <div class="bg-primary h-full rounded-full" [style.width.%]="o.received * 100"></div>
            </div>
            <div appTotal label="Lines fully received">{{ doneLines(o) }} of {{ o.lines.length }}</div>
          </dl>
        </section>
      </div>

      <app-doc-related [entityId]="o.id" [createdAt]="o.createdAt" [version]="o.status + o.received">
        <div class="flex w-full flex-col gap-2" data-testid="order-receipts">
          <span class="text-muted-foreground text-xs">Goods received on it. Drafts and cancelled ones are listed but not counted.</span>
          @for (r of o.receipts; track r.id) {
            @let rs = receiptStatus(r.status);
            <span class="flex flex-wrap items-center gap-2">
              <a class="text-primary bidi-ltr font-medium underline-offset-4 hover:underline" [routerLink]="[kinds[r.kind].base, r.id]">{{ r.purchaseNo ?? 'Draft ' + kinds[r.kind].noun }}</a>
              <span class="text-muted-foreground">{{ r.date | appDate }}</span>
              <app-status-badge [variant]="rs.variant" [text]="rs.label" />
            </span>
          } @empty {
            <span class="text-muted-foreground">Nothing received yet.</span>
          }
        </div>
      </app-doc-related>

      @if (canManage() && o.canChange) {
        <app-danger-zone>
          <app-danger-action title="Delete this order" actionLabel="Delete order" testId="order-delete" withDate="false" withReason="false"
            [busy]="busy()" (confirmed)="remove(o)">
            No goods were received on it, so it is removed for good. Stock and accounts are not touched. To stop it but keep it, close it instead.
          </app-danger-action>
        </app-danger-zone>
      }
    } @else {
      <app-document-skeleton [headers]="['#', 'Product', 'Ordered', 'Received', 'To come', 'Rate', 'Amount']" [end]="['Ordered', 'Received', 'To come', 'Rate', 'Amount']" />
    }
  `,
})
export class OrderDetailPage {
  private readonly api = inject(PurchasingApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);

  readonly id = input.required<string>();

  protected readonly canManage = inject(PermissionService).can(Permissions.Purchases.Manage);
  protected readonly doc = new ResourceState<PurchaseOrder>();
  protected readonly updatedAt = liveRefresh([LiveTopics.purchases], () => this.doc.refresh(this.api.order(this.id())), { when: touches(() => this.id()) });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly kinds = PURCHASE_KINDS;
  protected readonly progress = orderProgress;
  protected readonly receiptStatus = purchaseStatus;
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  protected readonly percent = (share: number) => `${Math.floor(share * 1000) / 10}%`;
  protected readonly doneLines = (o: PurchaseOrder) => o.lines.filter((l) => !l.remainingQty).length;

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.order(id)));
    });
  }

  protected async setClosed(o: PurchaseOrder, closed: boolean): Promise<void> {
    if (closed && o.received < 1) {
      const ok = await this.confirm.ask({
        title: `Close ${o.orderNo}?`,
        description: 'The rest is no longer expected and no GRN can receive on it. You can open it again later.',
        confirmLabel: 'Close order',
      });
      if (!ok) return;
    }
    this.busy.set(true);
    this.error.set(null);
    try {
      this.doc.data.set(await firstValueFrom(this.api.setOrderClosed(o.id, closed)));
      toast.success(`${o.orderNo} ${closed ? 'closed' : 'open again'}`);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  /** The danger zone's second click is the confirmation. */
  protected async remove(o: PurchaseOrder): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.removeOrder(o.id));
      toast.success(`${o.orderNo} deleted`);
      await this.router.navigate(['/app/purchasing/orders']);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
