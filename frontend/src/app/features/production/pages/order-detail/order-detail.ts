import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable, firstValueFrom } from 'rxjs';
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
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe, formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { formatMoney, MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { today } from '../../../accounts/util/accounts.util';
import { Product, ProductsApi } from '../../../products/data-access/products.api';
import { formatQty } from '../../../products/data-access/units.api';
import { hasVariants, variantOptions } from '../../../products/data-access/variants';
import { EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { ProductionApi, ProductionOrder, productionStatus } from '../../data-access/production.api';
import { DocumentSkeleton } from '../../../../shared/components/document-skeleton/document-skeleton';
import { DangerConfirm, DangerZoneImports } from '../../../../shared/components/document/danger-zone';
import { DocImports } from '../../../../shared/components/document/doc-facts';
import { DocRelated } from '../../../../shared/components/document/doc-related';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucidePencil } from '@ng-icons/lucide';

const round = (v: number, d = 2) => Math.round(v * 10 ** d) / 10 ** d;

/**
 * /app/production/orders/:id — one production order, step by step: plan → issue material → receive finished goods.
 * Each step shows only when it is the next one; a finished order shows its cost sheet, planned against actual.
 */
@Component({
  selector: 'app-production-order-page',
  imports: [DocumentSkeleton, DangerZoneImports, DocImports, DocRelated, NgIcon,
    RouterLink, NgScrollbar, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    AppDatePicker, AppDatePipe, EmptyState, EntitySelect, FormErrorAlert, FormSection, LivePulse, MoneyPipe, PageHeader, StatusBadge,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucidePencil })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (doc.error(); as message) {
      <app-empty-state icon="lucideCircleAlert" title="Could not load the production order" [description]="message">
        <a hlmBtn variant="outline" routerLink="/app/production/orders">Back to production</a>
      </app-empty-state>
    } @else if (doc.data(); as o) {
      @let st = status(o);
      <app-page-header [title]="o.orderNo" [description]="o.productName + ' · ' + fmt(o.plannedQty) + ' ' + o.baseUnitCode + ' planned'">
        <span status><app-status-badge [variant]="st.variant" [text]="st.label" /></span>
        <app-live-pulse [at]="updatedAt()" />
        <a hlmBtn variant="outline" routerLink="/app/production/orders"><ng-icon name="lucideArrowLeft" />Back</a>
        @if (o.status === 'Planned' && canManage()) {
          <a hlmBtn variant="outline" [routerLink]="['/app/production/orders', o.id, 'edit']" data-testid="production-edit"><ng-icon name="lucidePencil" />Change plan</a>
        }
      </app-page-header>

      <!-- Where the order is: done steps ticked, the next one highlighted. -->
      <ol class="grid gap-2 sm:grid-cols-3" aria-label="Steps">
        @for (s of steps(o); track s.n) {
          <li class="bg-card flex items-center gap-3 rounded-lg border p-3" [class.border-primary]="s.state === 'now'" [attr.aria-current]="s.state === 'now' ? 'step' : null">
            <span class="flex size-7 shrink-0 items-center justify-center rounded-full text-sm font-semibold"
              [class]="s.state === 'done' ? 'bg-primary text-primary-foreground' : s.state === 'now' ? 'bg-accent text-primary' : 'bg-muted text-muted-foreground'">
              {{ s.state === 'done' ? '✓' : s.n }}
            </span>
            <span class="min-w-0">
              <span class="block text-sm font-medium">{{ s.title }}</span>
              <span class="text-muted-foreground block truncate text-xs">{{ s.hint }}</span>
            </span>
          </li>
        }
      </ol>

      <app-form-error-alert [message]="error()" title="Could not do that" />
      @if (o.status === 'Cancelled') {
        <app-doc-cancelled [date]="o.cancelDate" [reason]="o.cancelReason" />
      }

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>Order information</h2></div>
        <div hlmCardContent class="flex flex-col gap-4">
          <dl appFacts>
            <div appFact label="Date" icon="lucideCalendar">{{ o.date | appDate }}</div>
            <div appFact label="Product" icon="lucideTag">{{ o.productName }}</div>
            <div appFact label="BOM" icon="lucideFileText">Version {{ o.bomVersion }}</div>
            <div appFact label="Material from" icon="lucideWarehouse">{{ o.rawStoreName }}</div>
            <div appFact label="Goods into" icon="lucideWarehouse">{{ o.finishedStoreName }}</div>
            @if (o.contractorName) {
              <div appFact label="Contractor" icon="lucideUser">{{ o.contractorName }}</div>
            }
          </dl>
          @if (o.notes) {
            <p class="text-muted-foreground border-t pt-4 text-sm">{{ o.notes }}</p>
          }
        </div>
      </section>

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>Materials</h2></div>
        <div hlmCardContent>
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable data-testid="production-materials">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh>Material</th>
                  <th hlmTh class="text-end">Needed</th>
                  <th hlmTh class="text-end">Issued</th>
                  @if (open(o)) {
                    <th hlmTh class="text-end">In {{ o.rawStoreName }}</th>
                    <th hlmTh class="text-end">Issue now</th>
                  } @else {
                    <th hlmTh class="text-end">Used vs needed</th>
                  }
                  <th hlmTh class="text-end">Cost issued</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (m of o.materials; track m.productId) {
                  <tr hlmTr>
                    <td hlmTd><span class="font-medium">{{ m.name }}</span><span class="text-muted-foreground block text-xs bidi-ltr">{{ m.sku }}</span></td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(m.required) }} {{ m.unitCode }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ fmt(m.issued) }} {{ m.unitCode }}</td>
                    @if (open(o)) {
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-warning-text]="m.available < m.required - m.issued">{{ fmt(m.available) }} {{ m.unitCode }}</td>
                      <td hlmTd class="w-36">
                        @if (canPost()) {
                          <input hlmInput type="number" min="0" step="any" class="text-end tabular-nums" [attr.aria-label]="'Issue ' + m.name"
                            [value]="issueQty()[m.productId] ?? ''" (input)="setIssue(m.productId, $event)" [attr.data-testid]="'issue-' + m.sku" />
                        }
                      </td>
                    } @else {
                      <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-warning-text]="m.issued > m.required">
                        {{ m.required ? signed(round((m.issued / m.required - 1) * 100, 1)) + '%' : '—' }}
                      </td>
                    }
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ m.issuedValue | money: '' : false }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
          @if (open(o) && canPost()) {
            <div class="mt-3 flex flex-wrap items-end justify-end gap-3">
              <div hlmField class="w-44">
                <label hlmFieldLabel for="issue-date">Issue date</label>
                <app-date-picker inputId="issue-date" [value]="issueDate()" [min]="o.date" (valueChange)="issueDate.set($event)" />
              </div>
              <button hlmBtn type="button" [variant]="o.status === 'Planned' ? 'default' : 'outline'" [disabled]="busy() || !issueLines().length || !issueDate()"
                (click)="issue(o)" data-testid="production-issue">
                @if (busy()) {
                  <hlm-spinner />
                }
                {{ o.status === 'Planned' ? 'Issue material to the floor' : 'Issue more material' }}
              </button>
            </div>
          }
          @if (o.issues.length) {
            <p class="text-muted-foreground mt-3 text-sm">
              Issued:
              @for (i of o.issues; track i.id; let last = $last) {
                {{ i.date | appDate }} <span class="bidi-ltr">{{ i.voucherNo }}</span> {{ i.value | money }}{{ last ? '' : ' · ' }}
              }
            </p>
          }
        </div>
      </section>

      @if (o.status === 'InProgress' && canPost()) {
        <app-form-section title="Receive finished goods" [cols]="4"
          [description]="'Count what came off the floor. The good pieces go into ' + o.finishedStoreName + ' at the cost below; scrap goes back to ' + o.rawStoreName + '.'">
          @if (needsVariant()) {
            <div hlmField [attr.data-invalid]="!variantId() || null">
              <label hlmFieldLabel for="fin-variant">Colour / size made</label>
              <app-entity-select inputId="fin-variant" noun="colour or size" placeholder="Which one was made…" searchPlaceholder="Search colours and sizes…"
                [options]="variants()" [value]="variantId()" (valueChange)="variantId.set($event)" />
            </div>
          }
          <div hlmField>
            <label hlmFieldLabel for="fin-good">Good pieces ({{ o.baseUnitCode }})</label>
            <input hlmInput id="fin-good" type="number" min="0" step="any" class="text-end tabular-nums" [value]="good() ?? ''" (input)="good.set(num($event))" data-testid="finish-good" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="fin-rejected">Rejected</label>
            <input hlmInput id="fin-rejected" type="number" min="0" step="any" class="text-end tabular-nums" [value]="rejected() ?? ''" (input)="rejected.set(num($event))" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="fin-labour">Labour{{ o.contractorName ? ' · ' + o.contractorName : '' }}</label>
            <input hlmInput id="fin-labour" type="number" min="0" step="any" class="text-end tabular-nums" [value]="labour()" (input)="labourSet.set(num($event))" data-testid="finish-labour" />
            <p hlmFieldDescription>{{ o.labourPerPiece | money }} a piece from the BOM{{ labourSet() !== null ? ' (changed)' : '' }}</p>
          </div>
          <div hlmField>
            <label hlmFieldLabel for="fin-date">Date</label>
            <app-date-picker inputId="fin-date" [value]="finishDate()" [min]="o.date" (valueChange)="finishDate.set($event)" />
          </div>
          @for (s of o.plannedScrap; track s.productId) {
            <div hlmField>
              <label hlmFieldLabel [for]="'fin-scrap-' + s.productId">{{ s.name }} back ({{ s.unitCode }})</label>
              <input hlmInput [id]="'fin-scrap-' + s.productId" type="number" min="0" step="any" class="text-end tabular-nums"
                [value]="scrapQty()[s.productId] ?? ''" (input)="setScrap(s.productId, $event)" />
              <p hlmFieldDescription>BOM expects {{ fmt(s.qty) }} at {{ s.rate | money }}</p>
            </div>
          }
          <dl class="grid grid-cols-2 gap-x-4 gap-y-1 text-sm tabular-nums md:col-span-2 md:col-start-3" data-testid="finish-preview">
            @let c = preview(o);
            <dt class="text-muted-foreground">Material issued</dt><dd class="text-end">{{ c.material | money }}</dd>
            <dt class="text-muted-foreground">+ Labour</dt><dd class="text-end">{{ c.labour | money }}</dd>
            <dt class="text-muted-foreground">− Scrap back</dt><dd class="text-end">{{ c.scrap | money }}</dd>
            <dt class="border-t pt-1.5 font-medium">Total cost</dt><dd class="border-t pt-1.5 text-end font-medium">{{ c.total | money }}</dd>
            <dt class="font-semibold">Cost / piece</dt>
            <dd class="text-end text-lg font-semibold">{{ c.perPiece === null ? '—' : (c.perPiece | money) }}</dd>
            <dt class="text-muted-foreground">Standard / piece</dt><dd class="text-end">{{ o.standardUnitCost | money }}</dd>
          </dl>
          <div class="flex justify-end md:col-span-4">
            <button hlmBtn type="button" [disabled]="busy() || !(good()! > 0) || !finishDate() || (needsVariant() && !variantId())" (click)="finish(o)" data-testid="production-finish">
              @if (busy()) {
                <hlm-spinner />
              }
              Receive into {{ o.finishedStoreName }}
            </button>
          </div>
        </app-form-section>
      }

      @if (o.status === 'Completed') {
        @let sheet = costSheet(o);
        <app-form-section title="Cost sheet" [cols]="1"
          [description]="(o.outputVariantName ? o.outputVariantName + ' · ' : '') + 'Finished ' + (o.completedDate | appDate) + (o.finishVoucherNo ? ' · voucher ' + o.finishVoucherNo : '') + '. Planned is the BOM standard for ' + fmt(o.plannedQty) + ' ' + o.baseUnitCode + '.'">
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable data-testid="production-cost-sheet">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh></th>
                  <th hlmTh class="text-end">Planned</th>
                  <th hlmTh class="text-end">Actual</th>
                  <th hlmTh class="text-end">Difference</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (r of sheet; track r.label) {
                  <tr hlmTr [class.font-semibold]="r.strong">
                    <td hlmTd>{{ r.label }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ r.qty ? fmt(r.planned) : (r.planned | money: '' : false) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums">{{ r.qty ? fmt(r.actual) : (r.actual | money: '' : false) }}</td>
                    <td hlmTd class="bidi-ltr text-end tabular-nums" [class.text-destructive]="r.worse" [class.text-success]="r.better">
                      {{ r.actual === r.planned ? '—' : signed(r.qty ? round(r.actual - r.planned, 3) : round(r.actual - r.planned)) }}
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
          @if (o.rejectedQty) {
            <p class="text-sm">Wastage: {{ fmt(o.rejectedQty) }} {{ o.baseUnitCode }} rejected ({{ round(o.rejectedQty / (o.goodQty + o.rejectedQty) * 100, 1) }}% of what was made).</p>
          }
          @for (s of o.scrap; track s.productId) {
            <p class="text-muted-foreground text-sm">{{ s.name }}: {{ fmt(s.qty) }} {{ s.unitCode }} back into {{ o.rawStoreName }} at {{ s.rate | money }} = {{ s.value | money }}</p>
          }
        </app-form-section>
      }

      <app-doc-related [entityId]="o.id" [createdAt]="o.createdAt" [version]="o.status" />

      @if (((o.status === 'InProgress' || o.status === 'Completed') && canPost()) || (o.status === 'Planned' && canManage())) {
        <app-danger-zone>
          @if (o.status === 'Planned') {
            <app-danger-action title="Delete this order" actionLabel="Delete order" testId="production-delete" withDate="false" withReason="false"
              [busy]="busy()" (confirmed)="remove(o)">
              Nothing was issued on it, so it is removed for good. Stock and accounts are not touched.
            </app-danger-action>
          } @else {
            <app-danger-action title="Cancel this order" actionLabel="Cancel order" testId="production-cancel" [minDate]="o.date"
              [busy]="busy()" [(open)]="cancelOpen" (confirmed)="cancel(o, $event)">
              {{ o.status === 'Completed' ? 'Takes the finished goods and scrap back out, returns the material to ' + o.rawStoreName + ' and reverses the vouchers. Not possible once any of the goods were sold or moved.'
                : 'Returns the issued material to ' + o.rawStoreName + ' and reverses its vouchers.' }}
            </app-danger-action>
          }
        </app-danger-zone>
      }
    } @else {
      <app-document-skeleton [headers]="['Material', 'Needed', 'Issued', 'Cost issued']" [end]="['Needed', 'Issued', 'Cost issued']" />
    }
  `,
})
export class ProductionOrderPage {
  private readonly api = inject(ProductionApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);
  private readonly productsApi = inject(ProductsApi);

  readonly id = input.required<string>();

  protected readonly canManage = this.permissions.can(Permissions.Production.Manage);
  protected readonly canPost = this.permissions.can(Permissions.Production.Post);

  protected readonly doc = new ResourceState<ProductionOrder>();
  protected readonly updatedAt = liveRefresh([LiveTopics.production, LiveTopics.stock], () => this.doc.refresh(this.api.order(this.id())), {
    when: touches(() => this.id()),
  });
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly issueDate = signal(today());
  protected readonly issueQty = signal<Record<string, number | null>>({});
  protected readonly finishDate = signal(today());
  protected readonly good = signal<number | null>(null);
  protected readonly rejected = signal<number | null>(null);
  /** null = the BOM rate × good pieces; a typed amount wins. */
  protected readonly labourSet = signal<number | null>(null);
  protected readonly scrapQty = signal<Record<string, number | null>>({});
  /** The product being made, for its colours / sizes (loaded while the order is in progress). */
  private readonly product = signal<Product | null>(null);
  protected readonly needsVariant = computed(() => hasVariants(this.product()));
  protected readonly variants = computed(() => variantOptions(this.product()));
  protected readonly variantId = signal<string | null>(null);
  protected readonly cancelOpen = signal(false);

  protected readonly status = (o: ProductionOrder) => productionStatus(o.status);
  protected readonly open = (o: ProductionOrder) => o.status === 'Planned' || o.status === 'InProgress';
  protected readonly fmt = (v: number) => formatQty(round(v, 3));
  protected readonly round = round;
  protected readonly signed = (v: number) => (v > 0 ? `+${formatQty(v)}` : formatQty(v));

  protected readonly labour = computed(() => this.labourSet() ?? round((this.doc.data()?.labourPerPiece ?? 0) * (this.good() ?? 0)));
  protected readonly issueLines = computed(() =>
    Object.entries(this.issueQty()).filter(([, q]) => (q ?? 0) > 0).map(([productId, qty]) => ({ productId, qty: qty! })));

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.doc.load(this.api.order(id)));
    });
    // Prefill each step once per state of the order, so a live refresh does not wipe what is being typed.
    let filledFor = '';
    effect(() => {
      const o = this.doc.data();
      if (!o) return;
      const key = `${o.id}:${o.status}:${o.issues.length}`;
      if (key === filledFor) return;
      filledFor = key;
      untracked(() => this.prefill(o));
    });
    // The list's "Cancel…" lands here with #cancel: open the danger zone's cancel, once.
    let openCancel = inject(ActivatedRoute).snapshot.fragment === 'cancel';
    effect(() => {
      const s = this.doc.data()?.status;
      if (!openCancel || !(s === 'InProgress' || s === 'Completed')) return;
      openCancel = false;
      this.cancelOpen.set(true);
    });
  }

  protected steps(o: ProductionOrder): { n: number; title: string; hint: string; state: 'done' | 'now' | 'later' }[] {
    const issued = o.issues.length > 0;
    const done = o.status === 'Completed';
    const off = o.status === 'Cancelled';
    return [
      { n: 1, title: 'Plan', hint: `${this.fmt(o.plannedQty)} ${o.baseUnitCode} · ${formatAppDate(o.date)}`, state: 'done' },
      { n: 2, title: 'Issue material', hint: issued ? `${o.issues.length} issue${o.issues.length === 1 ? '' : 's'}` : 'Send the material to the floor', state: issued ? 'done' : off ? 'later' : 'now' },
      {
        n: 3, title: 'Receive goods',
        hint: done ? `${this.fmt(o.goodQty)} ${o.baseUnitCode} at ${round(o.unitCost)}` : off ? 'Cancelled' : 'Count the good pieces and scrap',
        state: done ? 'done' : issued && !off ? 'now' : 'later',
      },
    ];
  }

  protected preview(o: ProductionOrder): { material: number; labour: number; scrap: number; total: number; perPiece: number | null } {
    const material = round(o.materials.reduce((s, m) => s + m.issuedValue, 0));
    const scrap = round(o.plannedScrap.reduce((s, x) => s + (this.scrapQty()[x.productId] ?? 0) * x.rate, 0));
    const labour = this.labour();
    const total = round(material + labour - scrap);
    const good = this.good() ?? 0;
    return { material, labour, scrap, total, perPiece: good > 0 ? round(total / good) : null };
  }

  /** Planned (the BOM standard for the planned quantity) against actual. Higher cost is worse; more scrap back and more good pieces are better. */
  protected costSheet(o: ProductionOrder) {
    const plannedMaterial = round(o.materials.reduce((s, m) => s + m.standardCost, 0));
    const plannedLabour = round(o.labourPerPiece * o.plannedQty);
    const plannedScrap = round(o.plannedScrap.reduce((s, x) => s + x.qty * x.rate, 0));
    const row = (label: string, planned: number, actual: number, higherIsBetter = false, qty = false, strong = false) => ({
      label, planned, actual, qty, strong,
      worse: higherIsBetter ? actual < planned : actual > planned,
      better: higherIsBetter ? actual > planned : actual < planned,
    });
    return [
      row(`Good pieces (${o.baseUnitCode})`, o.plannedQty, o.goodQty, true, true),
      row('Material', plannedMaterial, o.materialCost),
      row('Labour', plannedLabour, o.labourCost),
      row('Scrap back', plannedScrap, o.scrapValue, true),
      row('Total cost', round(plannedMaterial + plannedLabour - plannedScrap), o.totalCost),
      row('Cost / piece', o.standardUnitCost, o.unitCost, false, false, true),
    ];
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  protected setIssue(productId: string, event: Event): void {
    this.issueQty.update((m) => ({ ...m, [productId]: this.num(event) }));
  }

  protected setScrap(productId: string, event: Event): void {
    this.scrapQty.update((m) => ({ ...m, [productId]: this.num(event) }));
  }

  protected async issue(o: ProductionOrder): Promise<void> {
    const lines = this.issueLines();
    const ok = await this.confirm.ask({
      title: `Issue material to ${o.orderNo}?`,
      description: `${lines.length} material${lines.length === 1 ? ' goes' : 's go'} out of ${o.rawStoreName} into production (work in progress), oldest batch first.`,
      confirmLabel: 'Issue',
    });
    if (ok) await this.run(this.api.issue(o.id, this.issueDate(), lines), () => 'Material issued. Next: receive the finished goods');
  }

  protected async finish(o: ProductionOrder): Promise<void> {
    const c = this.preview(o);
    const ok = await this.confirm.ask({
      title: `Receive ${this.fmt(this.good()!)} ${o.baseUnitCode} into ${o.finishedStoreName}?`,
      description: `At ${formatMoney(c.perPiece ?? 0)} a piece (total ${formatMoney(c.total)}). ${o.contractorName && c.labour ? `${formatMoney(c.labour)} labour goes to ${o.contractorName}'s account. ` : ''}This completes the order.`,
      confirmLabel: 'Receive goods',
    });
    if (!ok) return;
    const scrap = o.plannedScrap.map((s) => ({ productId: s.productId, qty: this.scrapQty()[s.productId] ?? 0 })).filter((s) => s.qty > 0);
    await this.run(
      this.api.finish(o.id, { date: this.finishDate(), goodQty: this.good()!, rejectedQty: this.rejected() ?? 0, labourCost: this.labour(), scrap, variantId: this.variantId() }),
      (r) => `${this.fmt(r.goodQty)} ${r.baseUnitCode} into ${r.finishedStoreName} at ${round(r.unitCost)} a piece`,
    );
  }

  /** The danger zone's second click is the confirmation. */
  protected cancel(o: ProductionOrder, c: DangerConfirm): Promise<void> {
    return this.run(this.api.cancel(o.id, c.date, c.reason), (r) => `${r.orderNo} cancelled`);
  }

  protected async remove(o: ProductionOrder): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.remove(o.id));
      toast.success('Production order deleted');
      await this.router.navigate(['/app/production/orders']);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }

  private prefill(o: ProductionOrder): void {
    // What is still to issue, as far as the store has it.
    this.issueQty.set(Object.fromEntries(o.materials.map((m) => {
      const left = Math.max(0, Math.min(m.required - m.issued, m.available));
      return [m.productId, left > 0 ? round(left, 3) : null];
    })));
    this.good.set(o.plannedQty);
    this.rejected.set(null);
    this.labourSet.set(null);
    this.scrapQty.set(Object.fromEntries(o.plannedScrap.map((s) => [s.productId, round(s.qty, 3)])));
    this.variantId.set(null);
    if (o.status === 'InProgress' && this.product()?.id !== o.productId) {
      firstValueFrom(this.productsApi.get(o.productId)).then((p) => this.product.set(p), () => this.product.set(null));
    }
  }

  private async run(request: Observable<ProductionOrder>, message: (o: ProductionOrder) => string): Promise<void> {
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
