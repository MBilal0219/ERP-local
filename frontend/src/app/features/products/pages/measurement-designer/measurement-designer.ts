import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideTrash2 } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { MEASURE_MODES, MeasureCombination, MeasureMode, MeasurementsApi, SaveMeasureCombination } from '../../data-access/measurements.api';
import { formatQty, MeasureUnit, UnitsApi } from '../../data-access/units.api';

/** A level while editing, top first; the last is the base (stock) unit. */
interface DraftLevel {
  key: number;
  caption: string;
  /** '' = a name (the product's own packing). */
  unitId: string;
  qty: number | null;
  isRateUnit: boolean;
  allowTransaction: boolean;
  /** Live preview: what is typed for this level. */
  sample: number | null;
}

let nextKey = 1;
const level = (l: Partial<DraftLevel> = {}): DraftLevel =>
  ({ key: nextKey++, caption: '', unitId: '', qty: null, isRateUnit: false, allowTransaction: true, sample: null, ...l });

/** Each mode's starting levels. */
const STARTER: Record<MeasureMode, () => DraftLevel[]> = {
  Single: () => [level()],
  Dual: () => [level({ caption: 'THAN' }), level({ isRateUnit: true })],
  Structured: () => [level({ caption: 'Carton', qty: 12 }), level({ caption: 'Box', qty: 10 }), level()],
};

/**
 * Products → Measurement designer (eas-accounts' Inventory Measurement Designer, on our units of measure): the templates
 * on the left; on the right the template's header (name, permanent key, mode, default), its levels, and a live preview
 * that works a typed quantity out to the base unit. A product picks a template and gets its units from it.
 */
@Component({
  selector: 'app-measurement-designer-page',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmEmptyImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    HlmSwitchImports, HlmTableImports, HlmTabsImports, HlmTextareaImports, SelectImports, FormErrorAlert, PageHeader,
  ],
  providers: [provideIcons({ lucidePlus, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './measurement-designer.html',
})
export class MeasurementDesignerPage {
  private readonly api = inject(MeasurementsApi);
  private readonly unitsApi = inject(UnitsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** Route param: the template to open. */
  readonly id = input<string | undefined>(undefined);

  protected readonly modes = MEASURE_MODES;
  protected readonly formatQty = formatQty;
  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);
  protected readonly combos = signal<MeasureCombination[] | null>(null);
  protected readonly units = signal<MeasureUnit[]>([]);
  protected readonly search = signal('');
  protected readonly editing = signal<MeasureCombination | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  // The header, as signals (a small form: no FormGroup needed).
  protected readonly name = signal('');
  protected readonly key = signal('');
  protected readonly description = signal('');
  protected readonly mode = signal<MeasureMode>('Structured');
  protected readonly isDefault = signal(false);
  protected readonly isActive = signal(true);
  protected readonly levels = signal<DraftLevel[]>(STARTER.Structured());

  protected readonly modeHint = computed(() => MEASURE_MODES.find((m) => m.value === this.mode())!.hint);
  protected readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    const all = this.combos() ?? [];
    return q ? all.filter((c) => c.name.toLowerCase().includes(q) || c.key.toLowerCase().includes(q)) : all;
  });
  protected readonly activeUnits = computed(() => this.units().filter((u) => u.isActive || this.levels().some((l) => l.unitId === u.id)));
  /** Structured levels above the base convert to it: only units of the base unit's group. */
  protected readonly levelUnits = computed(() => {
    const base = this.unit(this.levels().at(-1)?.unitId ?? '');
    return base ? this.activeUnits().filter((u) => u.group === base.group && u.id !== base.id) : [];
  });
  /** A key is suggested from the name until the template is saved (then it is permanent). */
  protected readonly keyLocked = computed(() => !!this.editing());

  /** What one of each level is in the base unit (structured), for the levels table and the preview. */
  protected readonly toBase = computed(() => {
    const ls = this.levels();
    const out: (number | null)[] = new Array(ls.length).fill(null);
    if (this.mode() !== 'Structured') return out;
    out[ls.length - 1] = 1;
    for (let i = ls.length - 2; i >= 0; i--) {
      const below = out[i + 1];
      out[i] = below !== null && ls[i].qty ? Math.round(below * ls[i].qty! * 1e10) / 1e10 : null;
    }
    return out;
  });

  /** The live preview's answer: the quantities typed, worked out to the base unit. */
  protected readonly preview = computed(() => {
    const ls = this.levels();
    const base = this.label(ls[ls.length - 1]);
    if (this.mode() === 'Dual') {
      const [count, size] = [ls[0].sample, ls[1].sample];
      return count && size ? `${formatQty(count)} ${this.label(ls[0])} × ${formatQty(size)} ${base} = ${formatQty(Math.round(count * size * 1e6) / 1e6)} ${base}` : null;
    }
    const factors = this.toBase();
    const parts = ls.map((l, i) => ({ l, n: l.sample, f: factors[i] ?? (this.mode() === 'Single' ? 1 : null) })).filter((x) => x.n);
    if (!parts.length || parts.some((x) => x.f === null)) return null;
    const total = parts.reduce((sum, x) => sum + x.n! * x.f!, 0);
    return `${parts.map((x) => `${formatQty(x.n!)} ${this.label(x.l)}`).join(' + ')} = ${formatQty(Math.round(total * 1e6) / 1e6)} ${base}`;
  });

  constructor() {
    void this.reload();
    void firstValueFrom(this.unitsApi.list()).then((u) => this.units.set(u)).catch(() => toast.error('Units of measure could not be loaded'));
    effect(() => {
      const id = this.id();
      const rows = this.combos();
      if (!id || !rows) return;
      const found = rows.find((c) => c.id === id);
      untracked(() => (found ? this.editing()?.id !== id && this.fill(found) : this.error.set('Measurement combination not found.')));
    });
  }

  protected unit(id: string): MeasureUnit | undefined {
    return this.units().find((u) => u.id === id);
  }

  /** A level's name: its unit's short name, or its own name. */
  protected label(l: DraftLevel): string {
    return this.unit(l.unitId)?.code ?? (l.caption.trim() || '?');
  }

  protected newCombo(): void {
    this.editing.set(null);
    this.error.set(null);
    this.name.set('');
    this.key.set('');
    this.description.set('');
    this.isDefault.set(!(this.combos() ?? []).length);
    this.isActive.set(true);
    this.setMode('Structured', true);
    if (this.id()) void this.router.navigate(['/app/products/measurements']);
  }

  protected open(c: MeasureCombination): void {
    void this.router.navigate(['/app/products/measurements', c.id]);
    this.fill(c);
  }

  /** A new mode starts from its own levels (the base unit chosen so far is kept). */
  protected setMode(mode: MeasureMode, fresh = false): void {
    const baseUnit = fresh ? '' : this.levels().at(-1)?.unitId ?? '';
    this.mode.set(mode);
    const ls = STARTER[mode]();
    ls[ls.length - 1].unitId = baseUnit;
    this.levels.set(ls);
  }

  protected nameChanged(value: string): void {
    this.name.set(value);
    if (!this.keyLocked()) this.key.set(value.trim().toUpperCase().replace(/[^A-Z0-9]+/g, '_').replace(/^_+|_+$/g, '').slice(0, 40));
  }

  protected patch(key: number, change: Partial<DraftLevel>): void {
    this.levels.update((ls) => ls.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  protected setRate(key: number): void {
    this.levels.update((ls) => ls.map((l) => ({ ...l, isRateUnit: l.key === key })));
  }

  /** A structured level goes in above the base unit. */
  protected addLevel(): void {
    this.levels.update((ls) => [...ls.slice(0, -1), level({ qty: null }), ls[ls.length - 1]]);
  }

  protected removeLevel(key: number): void {
    this.levels.update((ls) => ls.filter((l) => l.key !== key));
  }

  protected num(event: Event): number | null {
    const raw = (event.target as HTMLInputElement).value;
    return raw === '' ? null : Number(raw);
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    const body: SaveMeasureCombination = {
      name: this.name().trim(), key: this.key().trim(), description: this.description().trim() || null, mode: this.mode(),
      isDefault: this.isDefault(), isActive: this.isActive(),
      levels: this.levels().map((l) => ({ caption: l.caption.trim(), unitId: l.unitId || null, qty: l.qty, isRateUnit: l.isRateUnit, allowTransaction: l.allowTransaction })),
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.editing()?.id;
      const saved = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(`${saved.name} saved`, { description: saved.summary });
      await this.reload();
      this.open(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save the combination', { description: problemMessage(error) });
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(c: MeasureCombination): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `combination "${c.name}"`,
      description: 'A combination products use cannot be deleted; switch it off instead.',
      request: () => this.api.remove(c.id),
      success: `${c.name} deleted`,
    });
    if (!deleted) return;
    if (this.editing()?.id === c.id) this.newCombo();
    await this.reload();
  }

  protected async reload(): Promise<void> {
    try {
      this.combos.set(await firstValueFrom(this.api.list()));
    } catch (error) {
      this.combos.set([]);
      toast.error('Measurement combinations could not be loaded', { description: problemMessage(error) });
    }
  }

  private fill(c: MeasureCombination): void {
    this.editing.set(c);
    this.error.set(null);
    this.name.set(c.name);
    this.key.set(c.key);
    this.description.set(c.description ?? '');
    this.mode.set(c.mode);
    this.isDefault.set(c.isDefault);
    this.isActive.set(c.isActive);
    this.levels.set(c.levels.map((l) => level({ caption: l.unitId ? '' : l.caption, unitId: l.unitId ?? '', qty: l.qty, isRateUnit: l.isRateUnit, allowTransaction: l.allowTransaction })));
  }
}
