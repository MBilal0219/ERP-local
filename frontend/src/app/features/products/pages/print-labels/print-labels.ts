import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucidePrinter, lucideQrCode, lucideTrash2 } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { firstValueFrom } from 'rxjs';
import { BranchStore } from '../../../../core/company/branch.store';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { timeAgo } from '../../../../shared/pipes/time-ago';
import { CodeScan } from '../../components/code-scan/code-scan';
import { LabelSheet, pageCount } from '../../components/label-sheet/label-sheet';
import { PX_PER_MM } from '../../components/label-view/label-view';
import { BarcodesApi } from '../../data-access/barcodes.api';
import { LabelPrintService } from '../../data-access/label-print.service';
import {
  LabelData, LabelsApi, LabelTemplate, PrinterProfile, PrintLogEntry, PrintRow, PrintSource, printerKindLabel, targetLabel,
} from '../../data-access/labels.api';
import { Product, ProductLookup, ProductsApi } from '../../data-access/products.api';
import { activeVariants } from '../../data-access/variants';

/** Labels in one print (the browser lays every one of them out before printing). */
export const MAX_LABELS = 2000;
const MAX_COPIES = 1000;
const PREVIEW_WIDTH_PX = 420;
const SOURCES = ['product', 'purchase', 'stock', 'batch'] as const;

/** One line to print: an item (pack, batch) or a quick code typed by hand, and how many labels. */
export interface PrintLine {
  key: number;
  productId: string | null;
  variantId: string | null;
  productUnitId: string | null;
  batchId: string | null;
  /** Quick code: the text itself is the code. */
  quick: string | null;
  copies: number;
  data: LabelData | null;
  /** Came from a purchase, stock document or batch: item, pack and batch are fixed. */
  locked: boolean;
  /** Ticked lines print; the others stay in the list for later. */
  checked: boolean;
}

/** Quick code: a label whose code, name and SKU are the typed text (a bag sticker in seconds). */
export function quickData(text: string): LabelData {
  return { title: text, code: text, symbology: 'Code128', fields: { name: text, sku: text, code: text, qty: '1' } };
}

/** Expands lines into one label per copy, in order. */
export function expand(lines: { data: LabelData | null; copies: number }[]): LabelData[] {
  return lines.flatMap((l) => (l.data && l.copies > 0 ? Array.from({ length: l.copies }, () => l.data as LabelData) : []));
}

/** "Mixer tap × 12, Ball valve · Dozen × 1, … and 4 more" for the print log. */
export function summary(lines: { data: LabelData | null; copies: number }[], max = 6): string {
  const parts = lines.filter((l) => l.data && l.copies > 0).map((l) => `${l.data!.title} × ${l.copies}`);
  return parts.length > max ? `${parts.slice(0, max).join(', ')} and ${parts.length - max} more` : parts.join(', ');
}

/** The printer a print starts with: the template's own, else this branch's default, else the all-branches default. */
export function pickPrinter(printers: PrinterProfile[], template: LabelTemplate | null, branchId: string | null): PrinterProfile | null {
  const active = printers.filter((p) => p.isActive);
  return (template?.printerProfileId ? active.find((p) => p.id === template.printerProfileId) : undefined)
    ?? active.find((p) => p.isDefault && p.branchId === branchId && branchId !== null)
    ?? active.find((p) => p.isDefault && p.branchId === null)
    ?? active[0] ?? null;
}

/**
 * Print labels (module 06b step 3): pick items, packs and batches (or open it from a product, purchase, stock document or
 * batch), or type a quick code; set how many of each; choose the template and printer; see the first page; print.
 * Every print is logged. Bars are rounded to the printer's dots and the printer's offset is applied.
 */
@Component({
  selector: 'app-print-labels-page',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    NgIcon, RouterLink, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmTableImports,
    SelectImports, HlmCheckboxImports, CodeScan, EmptyState, EntitySelect, LabelSheet, PageHeader,
  ],
  providers: [provideIcons({ lucidePlus, lucidePrinter, lucideQrCode, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './print-labels.html',
})
export class PrintLabelsPage implements OnInit {
  private readonly api = inject(LabelsApi);
  private readonly productsApi = inject(ProductsApi);
  private readonly barcodesApi = inject(BarcodesApi);
  private readonly printing = inject(LabelPrintService);
  private readonly branches = inject(BranchStore);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly loading = signal(true);
  protected readonly templates = signal<LabelTemplate[]>([]);
  protected readonly printers = signal<PrinterProfile[]>([]);
  protected readonly products = signal<{ id: string; name: string; sku: string; isActive: boolean }[]>([]);
  protected readonly details = signal(new Map<string, Product>());
  protected readonly lines = signal<PrintLine[]>([]);
  protected readonly templateId = signal<string | null>(null);
  protected readonly printerId = signal<string | null>(null);
  protected readonly logo = signal<string | null>(null);
  protected readonly logoPercent = signal(16);
  protected readonly source = signal<{ source: PrintSource; id: string | null; label: string | null }>({ source: 'screen', id: null, label: null });
  protected readonly quickText = signal('');
  protected readonly pickProduct = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly log = signal<PrintLogEntry[] | null>(null);
  protected readonly now = signal(Date.now());
  private nextKey = 1;

  protected readonly MAX_LABELS = MAX_LABELS;
  protected readonly printerKindLabel = printerKindLabel;
  protected readonly targetLabel = targetLabel;
  protected readonly timeAgo = timeAgo;

  protected readonly activeTemplates = computed(() => this.templates().filter((t) => t.isActive));
  protected readonly template = computed(() => this.templates().find((t) => t.id === this.templateId()) ?? null);
  protected readonly printer = computed(() => this.printers().find((p) => p.id === this.printerId()) ?? null);
  protected readonly activePrinters = computed(() => this.printers().filter((p) => p.isActive));
  protected readonly productOptions = computed<EntityOption[]>(() =>
    this.products().filter((p) => p.isActive).map((p) => ({ id: p.id, label: p.name, hint: p.sku })));
  /** The ticked lines: only they print. */
  protected readonly chosen = computed(() => this.lines().filter((l) => l.checked));
  protected readonly allChecked = computed(() => this.lines().length > 0 && this.chosen().length === this.lines().length);
  protected readonly labels = computed(() => expand(this.chosen()));
  protected readonly total = computed(() => this.chosen().reduce((s, l) => s + (l.copies > 0 ? l.copies : 0), 0));
  protected readonly loadingData = computed(() => this.lines().some((l) => !l.data && (l.variantId || l.quick)));
  protected readonly pages = computed(() => (this.template() ? pageCount(this.template()!.design, this.total()) : 0));
  protected readonly job = computed(() => {
    const t = this.template();
    return t ? { widthMm: t.widthMm, heightMm: t.heightMm, design: t.design, labels: this.labels() } : null;
  });
  /** Preview scale: the first page fits the card. */
  protected readonly previewScale = computed(() => {
    const t = this.template();
    if (!t) return 1;
    const width = t.design.sheet.layout === 'Sheet' ? t.design.sheet.pageWidthMm : t.widthMm;
    return Math.min(PREVIEW_WIDTH_PX / (width * PX_PER_MM), 3);
  });
  protected readonly previewSize = computed(() => {
    const t = this.template();
    if (!t) return { w: 0, h: 0 };
    const sheet = t.design.sheet.layout === 'Sheet';
    const w = (sheet ? t.design.sheet.pageWidthMm : t.widthMm) * PX_PER_MM * this.previewScale();
    const h = (sheet ? t.design.sheet.pageHeightMm : t.heightMm) * PX_PER_MM * this.previewScale();
    return { w, h };
  });
  protected readonly problem = computed(() => {
    if (!this.template()) return 'Choose a template.';
    if (this.lines().length === 0) return 'Add something to print.';
    if (this.chosen().length === 0) return 'Tick the lines to print.';
    if (this.chosen().some((l) => !l.variantId && !l.quick)) return 'Choose the colour / size on every ticked line.';
    if (this.total() === 0) return 'Set how many labels to print.';
    if (this.total() > MAX_LABELS) return `Print at most ${MAX_LABELS.toLocaleString()} labels at a time.`;
    return null;
  });

  protected readonly updatedAt = liveRefresh([LiveTopics.anyChange], () => this.reloadSetup(), {
    when: (e) => e.topic === 'barcodes.changed' || e.topic === 'products.changed',
  });

  async ngOnInit(): Promise<void> {
    try {
      await this.reloadSetup();
      const q = this.route.snapshot.queryParamMap;
      const source = q.get('source');
      const id = q.get('id');
      if (id && SOURCES.includes(source as (typeof SOURCES)[number])) await this.loadSource(source as (typeof SOURCES)[number], id);
      void this.reloadLog();
    } finally {
      this.loading.set(false);
    }
  }

  private async reloadSetup(): Promise<void> {
    const [templates, printers, products, settings, logo] = await Promise.all([
      firstValueFrom(this.api.templates()),
      firstValueFrom(this.api.printers()),
      firstValueFrom(this.productsApi.list(false)),
      firstValueFrom(this.barcodesApi.settings()).catch(() => null),
      firstValueFrom(this.barcodesApi.logo()).catch(() => null),
    ]);
    this.templates.set(templates);
    this.printers.set(printers);
    this.products.set(products);
    this.logo.set(logo?.dataUrl ?? null);
    if (settings) this.logoPercent.set(settings.qrLogoPercent);
    if (!this.template() || !this.template()!.isActive) {
      const first = templates.find((t) => t.isActive && t.isDefault && t.targetType === 'Variant') ?? templates.find((t) => t.isActive) ?? null;
      this.chooseTemplate(first?.id ?? null);
    }
  }

  private async reloadLog(): Promise<void> {
    this.log.set(await firstValueFrom(this.api.printLog(null, 10)).catch(() => []));
    this.now.set(Date.now());
  }

  /** Opened from a print button: that record's lines, fixed items, copies one per pack. */
  private async loadSource(source: (typeof SOURCES)[number], id: string): Promise<void> {
    const rows = await firstValueFrom(this.api.printRows(source, id));
    this.source.set({ source, id, label: rows.sourceLabel });
    const locked = source !== 'product';
    this.lines.set(rows.rows.map((r) => this.line({ ...r, productId: null, locked })));
    if (source === 'product') await this.ensureProduct(id);
    if (source === 'product') this.lines.update((list) => list.map((l) => ({ ...l, productId: id })));
    if (source === 'batch') this.pickTemplateFor('Batch');
    await this.loadData();
  }

  private line(p: Partial<PrintLine>): PrintLine {
    return {
      key: this.nextKey++, productId: null, variantId: null, productUnitId: null, batchId: null, quick: null, copies: 1, data: null,
      locked: false, checked: true, ...p,
    };
  }

  /** Reads the label data of every line that has none yet (one call for all of them). */
  private async loadData(): Promise<void> {
    const wanted = this.lines().filter((l) => !l.data && l.variantId);
    if (wanted.length === 0) return;
    const rows: PrintRow[] = wanted.map((l) => ({ variantId: l.variantId!, productUnitId: l.productUnitId, batchId: l.batchId, copies: l.copies }));
    try {
      const data = await firstValueFrom(this.api.printData(rows));
      const byKey = new Map(wanted.map((l, i) => [l.key, data[i]]));
      this.lines.update((list) => list.map((l) => (byKey.has(l.key) ? { ...l, data: byKey.get(l.key)! } : l)));
    } catch (error) {
      toastError(error);
    }
  }

  private async ensureProduct(id: string): Promise<Product | null> {
    const known = this.details().get(id);
    if (known) return known;
    try {
      const product = await firstValueFrom(this.productsApi.get(id));
      this.details.update((m) => new Map(m).set(id, product));
      return product;
    } catch (error) {
      toastError(error);
      return null;
    }
  }

  protected chooseTemplate(id: string | null): void {
    this.templateId.set(id);
    this.printerId.set(pickPrinter(this.printers(), this.template(), this.branches.forNewRecords()?.id ?? null)?.id ?? null);
  }

  private pickTemplateFor(target: string): void {
    const t = this.activeTemplates().find((x) => x.targetType === target && x.isDefault) ?? this.activeTemplates().find((x) => x.targetType === target);
    if (t) this.chooseTemplate(t.id);
  }

  /** Picking a product adds a line; a product without colours / sizes is ready at once. */
  protected async addProduct(id: string | null): Promise<void> {
    if (!id) return;
    this.pickProduct.set(null);
    const product = await this.ensureProduct(id);
    if (!product) return;
    const variants = activeVariants(product);
    const variantId = variants.length === 0 ? (product.variants.find((v) => v.isDefault)?.id ?? null) : variants.length === 1 ? variants[0].id : null;
    this.lines.update((list) => [...list, this.line({ productId: id, variantId })]);
    await this.loadData();
  }

  /** A scanned code adds its item (and pack) — or one more label when that line is already there. */
  protected async addScanned(hit: ProductLookup): Promise<void> {
    const unit = hit.productUnitId ?? null;
    const same = this.lines().find((l) => !l.locked && l.variantId === hit.variantId && l.productUnitId === unit && !l.batchId);
    if (same) {
      this.setCopies(same.key, same.copies + 1);
      return;
    }
    await this.ensureProduct(hit.productId);
    this.lines.update((list) => [...list, this.line({ productId: hit.productId, variantId: hit.variantId, productUnitId: unit })]);
    await this.loadData();
  }

  protected addQuick(): void {
    const text = this.quickText().trim();
    if (!text) return;
    if (text.length > 80) {
      toast.error('A quick code is at most 80 characters.');
      return;
    }
    this.lines.update((list) => [...list, this.line({ quick: text, data: quickData(text) })]);
    this.quickText.set('');
  }

  protected setVariant(key: number, variantId: string | null): void {
    this.patch(key, { variantId, data: null });
    void this.loadData();
  }

  protected setUnit(key: number, unitId: unknown): void {
    this.patch(key, { productUnitId: typeof unitId === 'string' && unitId ? unitId : null, data: null });
    void this.loadData();
  }

  protected setCopies(key: number, value: number | string): void {
    const n = Math.max(0, Math.min(MAX_COPIES, Math.floor(Number(value) || 0)));
    this.patch(key, { copies: n });
  }

  protected check(key: number, checked: boolean): void {
    this.patch(key, { checked });
  }

  protected checkAll(checked: boolean): void {
    this.lines.update((list) => list.map((l) => ({ ...l, checked })));
  }

  protected clear(): void {
    this.lines.set([]);
    this.source.set({ source: 'screen', id: null, label: null });
    void this.router.navigate([], { queryParams: {}, replaceUrl: true });
  }

  private patch(key: number, change: Partial<PrintLine>): void {
    this.lines.update((list) => list.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  protected product(line: PrintLine): Product | null {
    return line.productId ? (this.details().get(line.productId) ?? null) : null;
  }

  protected variantOptions(line: PrintLine): EntityOption[] {
    return activeVariants(this.product(line)).map((v) => ({ id: v.id, label: v.name ?? v.sku, hint: v.sku }));
  }

  protected units(line: PrintLine): { id: string; code: string; isBase: boolean }[] {
    return (this.product(line)?.units ?? []).filter((u) => u.isActive);
  }

  protected async print(): Promise<void> {
    const template = this.template();
    const problem = this.problem();
    if (problem || !template) {
      toast.error(problem ?? 'Choose a template.');
      return;
    }
    this.busy.set(true);
    try {
      const lines = this.chosen();
      const allQuick = lines.every((l) => l.quick);
      await this.printing.print({
        widthMm: template.widthMm, heightMm: template.heightMm, design: template.design, labels: this.labels(),
        printer: this.printer(), logo: this.logo(), logoPercent: this.logoPercent(),
      });
      const src = this.source();
      await firstValueFrom(this.api.logPrint({
        templateId: template.id, printerProfileId: this.printer()?.id ?? null, source: allQuick ? 'quick' : src.source, sourceId: src.id,
        labels: this.total(), items: lines.filter((l) => l.copies > 0).length, summary: summary(lines),
      }));
      toast.success(this.total() === 1 ? '1 label sent to the printer' : `${this.total()} labels sent to the printer`);
      void this.reloadLog();
    } catch (error) {
      if (error instanceof Error && !('status' in error)) toast.error(error.message);
      else toastError(error);
    } finally {
      this.busy.set(false);
    }
  }
}
