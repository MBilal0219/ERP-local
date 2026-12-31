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
/** /app/purchasing/orders/:id — an order: each line ordered, received and still to come, and the GRNs that received it. */
@Component({
  selector: 'app-order-detail-page',
  imports: [DocumentSkeleton, ShortcutKey, 
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmTableImports,
    AppDatePipe, EmptyState, FormErrorAlert, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the purchase order" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/purchasing/orders">Back to purchase orders</a>
      </app-empty-state>
    } @else if (doc.data(); as o) {
      @let pr = progress(o);
      <app-page-header [title]="o.orderNo" [description]="o.vendorName">
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/purchasing/orders">Back</a>
        @if (canManage()) {
          @if (o.canChange) {
            <button hlmBtn variant="outline" type="button" [disabled]="busy()" (click)="remove(o)" data-testid="order-delete">Delete</button>
            <a appShortcut="mod+e" hlmBtn variant="outline" [routerLink]="['/app/purchasing/orders', o.id, 'edit']" data-testid="order-edit">Edit</a>
          }
          <button hlmBtn variant="outline" type="button" [disabled]="busy()" (click)="setClosed(o, o.status === 'Open')" data-testid="order-close">
            {{ o.status === 'Open' ? 'Close order' : 'Open again' }}
          </button>
          @if (o.status === 'Open' && o.received < 1) {
            <a hlmBtn [routerLink]="['/app/purchasing/grns/new']" [queryParams]="{ order: o.id }" data-testid="order-receive">Receive goods</a>
          }
        }
      </app-page-header>

      <app-form-error-alert [message]="error()" title="Could not do that" />

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle class="flex flex-wrap items-center gap-2">
            <span class="tabular-nums">{{ o.total | money }}</span>
            <app-status-badge [variant]="pr.variant" [text]="pr.text" />
          </h2>
          <p hlmCardDescription>
            {{ o.date | appDate }} · {{ o.branchName }} · deliver to {{ o.storeName }}
            @if (o.expectedDate) { · expected {{ o.expectedDate | appDate }} }
          </p>
          @if (o.notes) {
            <p class="text-sm">{{ o.notes }}</p>
          }
          @if (!o.canChange && o.status === 'Open') {
            <p class="text-muted-foreground text-sm">Goods are received on it, so it is not edited any more. If the rest is not coming, close it.</p>
          }
        </div>
        <div hlmCardContent>
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable>
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh>#</th>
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
                    <td hlmTd class="tabular-nums">{{ l.lineNo }}</td>
                    <td hlmTd>
                      <span class="font-medium">{{ l.productName }}</span>
                      @if (l.variantName) {
                        <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                      }
                      <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.notes ? ' · ' + l.notes : '' }}</span>
                    </td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(l.qty) }} {{ l.unitCode }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(l.receivedQty) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-muted-foreground]="!l.remainingQty">{{ l.remainingQty ? fmt(l.remainingQty) : '—' }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.rate | money: '' : false }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ l.amount | money: '' : false }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
        </div>
      </section>

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>Goods received on it</h2>
          <p hlmCardDescription>GRNs and purchases that name this order. Drafts and cancelled ones are listed but not counted.</p>
        </div>
        <div hlmCardContent>
          @for (r of o.receipts; track r.id) {
            @let s = receiptStatus(r.status);
            <p class="flex flex-wrap items-center gap-2 py-1 text-sm">
              <a class="bidi-ltr font-medium underline" [routerLink]="[kinds[r.kind].base, r.id]">{{ r.purchaseNo ?? 'Draft ' + kinds[r.kind].noun }}</a>
              <span class="text-muted-foreground">{{ r.date | appDate }}</span>
              <app-status-badge [variant]="s.variant" [text]="s.label" />
            </p>
          } @empty {
            <p class="text-muted-foreground text-sm">Nothing received yet.</p>
          }
        </div>
      </section>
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

  protected async remove(o: PurchaseOrder): Promise<void> {
    const deleted = await this.confirm.remove({ what: o.orderNo, request: () => this.api.removeOrder(o.id), success: `${o.orderNo} deleted` });
    if (deleted) await this.router.navigate(['/app/purchasing/orders']);
  }
}
