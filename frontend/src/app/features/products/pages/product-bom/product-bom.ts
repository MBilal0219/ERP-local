import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideTrash2 } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatMoney } from '../../../../shared/pipes/money.pipe';
import {
  Bom, BomVersion, isMade, LabourRateType, OverheadBasis, Product, ProductListItem, ProductsApi, productTypeLabel, SaveBom,
} from '../../data-access/products.api';
import { formatQty } from '../../data-access/units.api';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { SuggestInput } from '../../../../shared/components/suggest-input/suggest-input';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

interface DraftLine {
  key: number;
  componentId: string;
  productUnitId: string;
  qty: number | null;
  scrapProductId: string;
  scrapQty: number | null;
}

interface DraftLabour {
  key: number;
  operation: string;
  rateType: LabourRateType;
  rate: number | null;
  hours: number | null;
}

interface DraftOverhead {
  key: number;
  name: string;
  basis: OverheadBasis;
  value: number | null;
}

let nextKey = 1;

/** Operations a brass works usually has; any other name can be typed. */
const OPERATIONS = ['Cutting', 'Turning', 'Threading', 'Drilling', 'Polishing', 'Plating', 'Assembly', 'Packing'];

/**
 * /app/products/items/:id/bom (module 06 step 3). A made product's bill of materials, as eas-accounts keeps it: versions
 * (one in use), the materials in their own units with the scrap they leave, labour per piece or per hour, and overheads.
 * The cost per unit is worked out by the server while editing (preview), with the same rules a save uses.
 */
@Component({
  selector: 'app-product-bom-page',
  imports: [AnimateIcon, SuggestInput, NgScrollbar, HlmScrollAreaImports, 
    NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSkeletonImports,
    HlmSpinnerImports, HlmTableImports, HlmTabsImports, HlmTextareaImports, EntitySelect, FormErrorAlert, FormSection, PageHeader,
  ],
  providers: [provideIcons({ lucidePlus, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './product-bom.html',
})
export class ProductBomPage {
  private readonly api = inject(ProductsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** The product's id, from the route. */
  readonly id = input.required<string>();

  protected readonly operations = OPERATIONS;
  protected readonly formatQty = formatQty;
  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);

  protected readonly product = signal<Product | null>(null);
  protected readonly products = signal<ProductListItem[]>([]);
  protected readonly versions = signal<BomVersion[]>([]);
  protected readonly saved = signal<Bom | null>(null);
  protected readonly loaded = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  protected readonly outputQty = signal<number | null>(100);
  protected readonly notes = signal('');
  protected readonly lines = signal<DraftLine[]>([]);
  protected readonly labour = signal<DraftLabour[]>([]);
  protected readonly overheads = signal<DraftOverhead[]>([]);
  /** Materials' details (their units), by id. */
  protected readonly components = signal<ReadonlyMap<string, Product>>(new Map());

  protected readonly preview = signal<Bom | null>(null);
  protected readonly previewError = signal<string | null>(null);
  protected readonly previewing = signal(false);

  protected readonly baseCode = computed(() => this.product()?.baseUnitCode ?? '');
  protected readonly made = computed(() => (this.product() ? isMade(this.product()!.type) : true));
  /** What the cost and row amounts come from: the live preview while editing, else the saved version (none while the preview fails). */
  private readonly source = computed(() =>
    this.canManage() ? this.preview() ?? (this.previewError() ? null : this.saved()) : this.saved());
  protected readonly cost = computed(() => this.source()?.cost ?? null);
  protected readonly activeVersion = computed(() => this.versions().find((v) => v.isActive) ?? null);

  protected readonly materialOptions = computed<EntityOption[]>(() =>
    this.products().filter((p) => p.id !== this.id() && p.type !== 'Scrap' && p.type !== 'Service')
      .map((p) => ({ id: p.id, label: p.name, hint: `${p.sku} · ${productTypeLabel(p.type)} · ${p.baseUnitCode}` })));
  protected readonly scrapOptions = computed(() => this.products().filter((p) => p.type === 'Scrap'));

  /** Rows sent for the cost: materials with a unit and a quantity; labour and overheads with a name. */
  private readonly completeLines = computed(() =>
    this.lines().filter((l) => l.componentId && l.productUnitId && Number(l.qty) > 0));
  private readonly body = computed<SaveBom | null>(() => {
    const output = Number(this.outputQty());
    if (!(output > 0) || this.completeLines().length === 0) return null;
    return {
      outputQty: output,
      notes: this.notes().trim() || null,
      lines: this.completeLines().map((l) => ({
        componentId: l.componentId, productUnitId: l.productUnitId, qty: Number(l.qty),
        scrapProductId: l.scrapProductId && Number(l.scrapQty) > 0 ? l.scrapProductId : null,
        scrapQty: l.scrapProductId && Number(l.scrapQty) > 0 ? Number(l.scrapQty) : null,
      })),
      labour: this.labour().filter((x) => x.operation.trim() && (x.rateType === 'PerPiece' || Number(x.hours) > 0)).map((x) => ({
        operation: x.operation.trim(), rateType: x.rateType, rate: Number(x.rate) || 0, hours: x.rateType === 'PerHour' ? Number(x.hours) : null,
      })),
      overheads: this.overheads().filter((x) => x.name.trim()).map((x) => ({ name: x.name.trim(), basis: x.basis, value: Number(x.value) || 0 })),
    };
  });

  private previewTimer: ReturnType<typeof setTimeout> | undefined;
  private previewSeq = 0;

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
    // The live cost: asked for 300 ms after the last change.
    effect(() => {
      const body = this.body();
      if (!this.canManage() || !this.loaded() || !this.made()) return;
      clearTimeout(this.previewTimer);
      if (!body) {
        this.preview.set(null);
        return;
      }
      this.previewTimer = setTimeout(() => void this.runPreview(body), 300);
    });
  }

  // ------------------------------------------------------------------ row values from the cost

  /** The preview's (or saved version's) row for a draft material, when it was costed. */
  protected costed(line: DraftLine) {
    const source = this.source();
    const index = this.completeLines().findIndex((l) => l.key === line.key);
    return index >= 0 ? source?.lines[index] ?? null : null;
  }

  protected labourAmount(index: number): number | null {
    const source = this.source();
    const row = this.labour()[index];
    const sent = this.labour().filter((x) => x.operation.trim() && (x.rateType === 'PerPiece' || Number(x.hours) > 0));
    const i = sent.indexOf(row);
    return i >= 0 ? source?.labour[i]?.amount ?? null : null;
  }

  protected overheadAmount(index: number): number | null {
    const source = this.source();
    const row = this.overheads()[index];
    const i = this.overheads().filter((x) => x.name.trim()).indexOf(row);
    return i >= 0 ? source?.overheads[i]?.amount ?? null : null;
  }

  protected unitsOf(line: DraftLine) {
    return this.components().get(line.componentId)?.units.filter((u) => u.isActive || u.id === line.productUnitId) ?? [];
  }

  protected scrapUnit(line: DraftLine): string {
    return this.products().find((p) => p.id === line.scrapProductId)?.baseUnitCode ?? '';
  }

  protected componentName(line: DraftLine): string {
    return this.products().find((p) => p.id === line.componentId)?.name ?? this.components().get(line.componentId)?.name ?? '';
  }

  protected money(value: number | null | undefined): string {
    return value === null || value === undefined ? '' : formatMoney(value, '', false);
  }

  // ------------------------------------------------------------------ editing

  protected addLine(): void {
    this.lines.update((l) => [...l, { key: nextKey++, componentId: '', productUnitId: '', qty: null, scrapProductId: '', scrapQty: null }]);
  }

  protected patchLine(key: number, change: Partial<DraftLine>): void {
    this.lines.update((rows) => rows.map((r) => (r.key === key ? { ...r, ...change } : r)));
  }

  protected removeLine(key: number): void {
    this.lines.update((rows) => rows.filter((r) => r.key !== key));
  }

  /** A new material starts in its base unit. */
  protected async pickMaterial(key: number, componentId: string | null): Promise<void> {
    this.patchLine(key, { componentId: componentId ?? '', productUnitId: '' });
    if (!componentId) return;
    const comp = await this.ensureComponent(componentId);
    const line = this.lines().find((l) => l.key === key);
    if (comp && line?.componentId === componentId) this.patchLine(key, { productUnitId: comp.units.find((u) => u.isBase)?.id ?? '' });
  }

  protected addLabour(): void {
    this.labour.update((l) => [...l, { key: nextKey++, operation: '', rateType: 'PerPiece', rate: null, hours: null }]);
  }

  protected patchLabour(key: number, change: Partial<DraftLabour>): void {
    this.labour.update((rows) => rows.map((r) => (r.key === key ? { ...r, ...change } : r)));
  }

  protected removeLabour(key: number): void {
    this.labour.update((rows) => rows.filter((r) => r.key !== key));
  }

  protected addOverhead(): void {
    this.overheads.update((l) => [...l, { key: nextKey++, name: '', basis: 'PerPiece', value: null }]);
  }

  protected patchOverhead(key: number, change: Partial<DraftOverhead>): void {
    this.overheads.update((rows) => rows.map((r) => (r.key === key ? { ...r, ...change } : r)));
  }

  protected removeOverhead(key: number): void {
    this.overheads.update((rows) => rows.filter((r) => r.key !== key));
  }

  protected num(event: Event): number | null {
    const raw = (event.target as HTMLInputElement).value;
    return raw === '' ? null : Number(raw);
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  // ------------------------------------------------------------------ versions

  protected async pickVersion(bomId: string): Promise<void> {
    if (bomId === this.saved()?.id) return;
    await this.loadVersion(bomId);
  }

  /** Saves the version shown, or (asNew, or none yet) a new version. */
  protected async save(asNew: boolean): Promise<void> {
    const p = this.product();
    if (!p || !this.canManage()) return;
    const problem = this.check();
    if (problem) return this.error.set(problem);
    const body = this.body()!;
    const current = this.saved();
    this.pending.set(true);
    this.error.set(null);
    try {
      const bom = await firstValueFrom(current && !asNew ? this.api.updateBom(p.id, current.id, body) : this.api.createBom(p.id, body));
      toast.success(current && !asNew ? `Version ${bom.version} saved` : `Version ${bom.version} created${bom.isActive ? ' and in use' : ''}`);
      this.versions.set(await firstValueFrom(this.api.boms(p.id)));
      await this.fill(bom);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async activate(): Promise<void> {
    const p = this.product();
    const bom = this.saved();
    if (!p || !bom) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      const active = await firstValueFrom(this.api.activateBom(p.id, bom.id));
      toast.success(`Version ${active.version} is now in use`);
      this.versions.set(await firstValueFrom(this.api.boms(p.id)));
      this.saved.set(active);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async removeVersion(): Promise<void> {
    const p = this.product();
    const bom = this.saved();
    if (!p || !bom) return;
    const deleted = await this.confirm.remove({
      what: `version ${bom.version}`,
      description: bom.isActive ? 'It is the only version; the product will have no BOM.' : 'The version in use stays as it is.',
      request: () => this.api.removeBom(p.id, bom.id),
      success: `Version ${bom.version} deleted`,
    });
    if (!deleted) return;
    this.versions.set(await firstValueFrom(this.api.boms(p.id)));
    const next = this.activeVersion() ?? this.versions()[0];
    if (next) await this.loadVersion(next.id);
    else this.blank();
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/products/items', this.id()]);
  }

  /** What stops a save, in words; null when it can be saved. */
  private check(): string | null {
    if (!(Number(this.outputQty()) > 0)) return `Enter how many ${this.baseCode()} the BOM makes.`;
    if (this.lines().some((l) => (l.componentId || l.qty !== null) && !(l.componentId && l.productUnitId && Number(l.qty) > 0)))
      return 'Every material needs a product, a unit and a quantity (or remove the row).';
    if (this.completeLines().length === 0) return 'Add at least one material.';
    if (this.lines().some((l) => l.scrapProductId && !(Number(l.scrapQty) > 0))) return 'Enter how much scrap each material leaves.';
    if (this.labour().some((x) => !x.operation.trim() || (x.rateType === 'PerHour' && !(Number(x.hours) > 0))))
      return 'Every labour row needs an operation (and hours, when paid per hour).';
    if (this.overheads().some((x) => !x.name.trim())) return 'Name every overhead (or remove the row).';
    return null;
  }

  // ------------------------------------------------------------------ loading

  private async load(id: string): Promise<void> {
    this.loaded.set(false);
    this.error.set(null);
    try {
      const [product, versions, products] = await Promise.all([
        firstValueFrom(this.api.get(id)), firstValueFrom(this.api.boms(id)), firstValueFrom(this.api.list(false)),
      ]);
      this.product.set(product);
      this.products.set(products);
      this.versions.set(versions);
      const first = versions.find((v) => v.isActive) ?? versions[0];
      if (first) await this.loadVersion(first.id);
      else this.blank();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loaded.set(true);
    }
  }

  private async loadVersion(bomId: string): Promise<void> {
    try {
      await this.fill(await firstValueFrom(this.api.bom(this.id(), bomId)));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async fill(bom: Bom): Promise<void> {
    await Promise.all([...new Set(bom.lines.map((l) => l.componentId))].map((c) => this.ensureComponent(c)));
    this.saved.set(bom);
    this.preview.set(null);
    this.outputQty.set(bom.outputQty);
    this.notes.set(bom.notes ?? '');
    this.lines.set(bom.lines.map((l) => ({
      key: nextKey++, componentId: l.componentId, productUnitId: l.productUnitId, qty: l.qty, scrapProductId: l.scrapProductId ?? '', scrapQty: l.scrapQty,
    })));
    this.labour.set(bom.labour.map((x) => ({ key: nextKey++, operation: x.operation, rateType: x.rateType, rate: x.rate, hours: x.hours })));
    this.overheads.set(bom.overheads.map((x) => ({ key: nextKey++, name: x.name, basis: x.basis, value: x.value })));
  }

  /** No version yet: one empty material row to start from. */
  private blank(): void {
    this.saved.set(null);
    this.preview.set(null);
    this.outputQty.set(100);
    this.notes.set('');
    this.lines.set([]);
    this.labour.set([]);
    this.overheads.set([]);
    this.addLine();
  }

  private async ensureComponent(id: string): Promise<Product | null> {
    const hit = this.components().get(id);
    if (hit) return hit;
    try {
      const p = await firstValueFrom(this.api.get(id));
      this.components.update((m) => new Map(m).set(id, p));
      return p;
    } catch {
      return null;
    }
  }

  private async runPreview(body: SaveBom): Promise<void> {
    const seq = ++this.previewSeq;
    this.previewing.set(true);
    try {
      const result = await firstValueFrom(this.api.previewBom(this.id(), body));
      if (seq !== this.previewSeq) return;
      this.preview.set(result);
      this.previewError.set(null);
    } catch (error) {
      if (seq !== this.previewSeq) return;
      this.preview.set(null);
      this.previewError.set(problemMessage(error));
    } finally {
      if (seq === this.previewSeq) this.previewing.set(false);
    }
  }
}
