import { ChangeDetectionStrategy, Component, effect, inject, input, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { formatQty } from '../../../products/data-access/units.api';
import { StockApi, StockDocument, StockDocumentLine, stockDocumentLabel } from '../../data-access/stock.api';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';

import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideBarcode } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';

/** /app/stock/documents/:id — a posted stock document: its lines, the batches each line took or made, and its voucher. */
@Component({
  selector: 'app-stock-document-detail-page',
  imports: [DocumentSkeleton, 
    DocImports, DocRelated, NgIcon, HlmBadgeImports, RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmScrollAreaImports, HlmSkeletonImports, HlmTableImports,
    AppDatePipe, EmptyState, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucideBarcode })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the document" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/stock/documents">Back to stock documents</a>
      </app-empty-state>
    } @else if (doc.data(); as d) {
      <app-page-header [title]="d.docNo" [description]="label(d)">
        <span status><app-status-badge variant="success" text="Posted" /></span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/stock/documents"><ng-icon name="lucideArrowLeft" />Back</a>
        @if (canPrint()) {
          <a hlmBtn variant="outline" routerLink="/app/products/print-labels" [queryParams]="{ source: 'stock', id: d.id }" data-testid="stock-labels"><ng-icon name="lucideBarcode" />Print labels</a>
        }
      </app-page-header>

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>{{ label(d) }} information</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Date" icon="lucideCalendar">{{ d.date | appDate }}</div>
            <div appFact label="Branch" icon="lucideBuilding2">{{ d.branchName }}</div>
            <div appFact [label]="d.toStoreName ? 'From store' : 'Store'" icon="lucideWarehouse">{{ d.storeName }}</div>
            @if (d.toStoreName) {
              <div appFact label="To store" icon="lucideWarehouse">{{ d.toStoreName }}{{ d.toBranchName ? ' (' + d.toBranchName + ')' : '' }}</div>
            }
          </dl>
          @if (d.notes) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ d.notes }}</p>
          }
        </div>
      </section>

      <div class="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_22rem]">
        <section hlmCard>
          <div hlmCardHeader class="flex items-center justify-between gap-2">
            <h2 hlmCardTitle>Items</h2>
            <span hlmBadge variant="secondary" class="tabular-nums">{{ d.lines.length }} {{ d.lines.length === 1 ? 'line' : 'lines' }}</span>
          </div>
          <div hlmCardContent>
            <ng-scrollbar hlm orientation="horizontal">
              <table hlmTable>
                <thead hlmTHead>
                  <tr hlmTr>
                    <th hlmTh class="w-8">#</th>
                    <th hlmTh>Product</th>
                    @if (d.kind === 'Adjustment') {
                      <th hlmTh class="text-end">Book</th><th hlmTh class="text-end">Counted</th><th hlmTh class="text-end">Difference</th>
                    } @else {
                      <th hlmTh class="text-end">Quantity</th>
                    }
                    <th hlmTh>Batches</th>
                    <th hlmTh class="text-end">Value</th>
                  </tr>
                </thead>
                <tbody hlmTBody>
                  @for (l of d.lines; track l.id) {
                    <tr hlmTr>
                      <td hlmTd class="text-muted-foreground tabular-nums">{{ l.lineNo }}</td>
                      <td hlmTd>
                        <span class="font-medium">{{ l.productName }}</span>
                        @if (l.variantName) {
                          <span class="text-muted-foreground ms-1 text-sm">· {{ l.variantName }}</span>
                        }
                        <span class="text-muted-foreground block text-xs bidi-ltr">{{ l.variantName ? l.variantSku : l.sku }}{{ l.notes ? ' · ' + l.notes : '' }}</span>
                      </td>
                      @if (d.kind === 'Adjustment') {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(l.bookQty ?? 0) }} {{ l.baseUnitCode }}</td>
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ qtyText(l) }}</td>
                        <td hlmTd class="bidi-ltr text-end tabular-nums font-medium" [class.text-destructive]="(l.difference ?? 0) < 0">
                          {{ (l.difference ?? 0) > 0 ? '+' : '' }}{{ fmt(l.difference ?? 0) }} {{ l.baseUnitCode }}
                        </td>
                      } @else {
                        <td hlmTd class="bidi-ltr text-end tabular-nums">{{ qtyText(l) }}</td>
                      }
                      <td hlmTd>
                        @for (p of shownParts(d, l); track $index) {
                          <div class="bidi-ltr text-sm tabular-nums">
                            <span class="font-medium">{{ p.batchNo }}</span> · {{ fmt(p.qty) }} {{ l.baseUnitCode }} &#64; {{ p.unitCost | money: '' : false }}
                          </div>
                        } @empty {
                          <span class="text-muted-foreground text-sm">—</span>
                        }
                      </td>
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-destructive]="l.value < 0">{{ l.value | money: '' : false }}</td>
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
            <div appTotal label="Lines">{{ d.lines.length }}</div>
            @if (d.kind === 'Adjustment') {
              <div appTotal label="Lines short">{{ countWhere(d, -1) }}</div>
              <div appTotal label="Lines over">{{ countWhere(d, 1) }}</div>
              <div appTotal [label]="d.value > 0 ? 'Net gain' : d.value < 0 ? 'Net loss' : 'Difference'" strong rule class="text-base"
                [class]="d.value < 0 ? 'text-destructive' : d.value > 0 ? 'text-success' : ''">{{ d.value | money }}</div>
            } @else {
              <div appTotal [label]="d.kind === 'Transfer' ? 'Value moved' : 'Value'" strong rule class="text-base" [class.text-destructive]="d.value < 0">{{ d.value | money }}</div>
            }
          </dl>
        </section>
      </div>

      <app-doc-related [entityId]="d.id" [createdAt]="d.createdAt">
        @if (d.journalEntryId) {
          <span><span class="text-muted-foreground">Voucher</span>
            <a class="text-primary bidi-ltr ms-1 font-medium underline-offset-4 hover:underline" [routerLink]="['/app/accounts/transactions/vouchers', d.journalEntryId]">{{ d.voucherNo }}</a></span>
        } @else {
          <span class="text-muted-foreground">{{ d.kind === 'Transfer' ? 'Moved within the branch: no voucher.' : 'Nothing to post: no value.' }}</span>
        }
      </app-doc-related>
    } @else {
      <app-document-skeleton [headers]="['#', 'Product', 'Quantity', 'Batches', 'Value']" [end]="['Quantity', 'Value']" />
    }
  `,
})
export class StockDocumentDetailPage {
  private readonly api = inject(StockApi);
  protected readonly canPrint = inject(PermissionService).can(Permissions.Barcodes.Print);

  readonly id = input.required<string>();

  protected readonly doc = new ResourceState<StockDocument>();
  protected readonly updatedAt = liveRefresh([LiveTopics.stock], () => this.doc.refresh(this.api.document(this.id())), {
    when: touches(() => this.id()),
  });
  protected readonly fmt = (v: number) => formatQty(Math.round(v * 1000) / 1000);
  protected readonly label = (d: StockDocument) => stockDocumentLabel(d.kind);

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.document(id)));
    });
  }

  protected qtyText(l: StockDocumentLine): string {
    return l.unitCode === l.baseUnitCode ? `${this.fmt(l.qty)} ${l.unitCode}` : `${this.fmt(l.qty)} ${l.unitCode} (${this.fmt(l.baseQty)} ${l.baseUnitCode})`;
  }

  /** Counted lines below (-1) or above (1) the book. */
  protected countWhere(d: StockDocument, sign: number): number {
    return d.lines.filter((l) => Math.sign(l.difference ?? 0) === sign).length;
  }

  /** A transfer writes each batch twice (out and in): show what left. */
  protected shownParts(d: StockDocument, l: StockDocumentLine) {
    return d.kind === 'Transfer' ? l.parts.filter((p) => p.direction === 'Out') : l.parts;
  }
}
