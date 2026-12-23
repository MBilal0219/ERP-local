import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { ColDef } from '../../../../../shared/components/data-grid/grid-column';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../../shared/components/select/select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../../core/http/problem';
import { liveRefresh } from '../../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../../core/live/live.models';
import { ConfirmService } from '../../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../../shared/components/data-grid/data-grid';
import { FormErrorAlert } from '../../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../../shared/util/resource-state';
import { Branch, BranchesApi } from '../../../branches/data-access/branches.api';
import {
  SaveSeries, Series, SERIES_RESETS, SERIES_TOKENS, SeriesApi, SeriesReset, seriesSample, SeriesSetup,
} from '../../data-access/series.api';

const RESET_SHORT: Record<SeriesReset, string> = { FiscalYear: 'Yearly', Month: 'Monthly', Never: 'Never' };

/**
 * Settings → Series setup, laid out as eas-accounts' Series Setup: the form on the left (new or the series being edited),
 * the configured series on the right; a row click loads it into the form. /numbering/:id opens with that series.
 */
@Component({
  selector: 'app-series-setup-page',
  imports: [
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, SelectImports,
    HlmSpinnerImports, DataGrid, FormErrorAlert, LivePulse, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './series-setup.html',
})
export class SeriesSetupPage {
  private readonly api = inject(SeriesApi);
  private readonly branchesApi = inject(BranchesApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** Route param: the series to open in the form. */
  readonly id = input<string | undefined>(undefined);
  /** Query param: the document type a new series starts with. */
  readonly type = input<string | undefined>(undefined);

  protected readonly resets = SERIES_RESETS;
  protected readonly tokens = SERIES_TOKENS;
  protected readonly setup = new ResourceState<SeriesSetup>();
  protected readonly branches = signal<Branch[]>([]);
  /** The series in the form; null = a new one. */
  protected readonly editing = signal<Series | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.series], () => this.setup.refresh(this.api.setup()));

  protected readonly form = new FormGroup({
    documentType: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    branchId: new FormControl('', { nonNullable: true }),
    reset: new FormControl<SeriesReset>('FiscalYear', { nonNullable: true }),
    prefix: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(30)] }),
    suffix: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    digits: new FormControl(5, { nonNullable: true, validators: [Validators.required, Validators.min(3), Validators.max(8)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(300)] }),
  });

  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  /** The next number of the series in the form, as of today (a new series starts at 1). */
  protected readonly preview = computed(() => {
    const v = { ...this.form.getRawValue(), ...this.value() };
    const digits = Math.min(8, Math.max(3, Number(v.digits) || 5));
    const s = this.editing();
    const next = s ? Number(s.next.match(/(\d+)\D*$/)?.[1] ?? 1) : 1;
    return seriesSample({ prefix: v.prefix ?? '', suffix: v.suffix ?? '', digits }, next, new Date(), this.setup.data()?.fyCode ?? null);
  });

  /** Last number taken in the current period (eas-accounts' "Current Counter"; read-only here — the engine owns it). */
  protected readonly counter = computed(() => {
    const s = this.editing();
    return s ? Math.max(0, Number(s.next.match(/(\d+)\D*$/)?.[1] ?? 1) - 1) : 0;
  });

  /** The rule the server enforces, shown before saving. */
  protected readonly patternHint = computed(() => {
    const v = { ...this.form.getRawValue(), ...this.value() };
    if (!v.documentType && !this.editing()) return null;   // nothing chosen yet: no red text on an empty form
    const pattern = (v.prefix ?? '') + (v.suffix ?? '');
    if (!pattern.trim()) return 'Enter a prefix or a suffix, so numbers of different documents cannot clash.';
    if (v.reset === 'FiscalYear' && !pattern.includes('{FY}')) return 'Every financial year needs {FY} in the prefix or suffix.';
    if (v.reset === 'Month' && !(pattern.includes('{MM}') && (pattern.includes('{FY}') || pattern.includes('{YY'))))
      return 'Every month needs {MM} and a year ({FY}, {YYYY} or {YY}).';
    return null;
  });

  protected readonly rowId = ({ data }: { data: Series }) => data.id;
  protected readonly gridContext = { actionsFor: (s: Series) => this.actionsFor(s) };
  protected readonly columns: ColDef<Series>[] = [
    { headerName: 'Document', field: 'documentType', minWidth: 80, maxWidth: 90, cellClass: 'font-mono' },
    { headerName: 'Name', field: 'name', minWidth: 120, tooltipField: 'name' },
    { headerName: 'Branch', colId: 'branch', minWidth: 80, valueGetter: ({ data }) => data?.branchName ?? 'All' },
    { headerName: 'Reset', colId: 'reset', minWidth: 80, maxWidth: 90, valueGetter: ({ data }) => RESET_SHORT[data?.reset ?? 'Never'] },
    { headerName: 'Next number', field: 'next', minWidth: 155, cellClass: 'bidi-ltr font-mono tabular-nums' },
    {
      headerName: 'Active',
      colId: 'status',
      minWidth: 95,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) => [
        data?.isActive ? { text: 'Yes', variant: 'success' } : { text: 'No', variant: 'neutral' },
        ...(data?.used ? [{ text: 'In use', variant: 'info' }] : []),
      ],
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    void this.load();
    // The route names a series: open it once the list is here (and again after a live refresh, unless the user is typing).
    effect(() => {
      const id = this.id();
      const rows = this.setup.data()?.series;
      if (!id || !rows) return;
      const found = rows.find((s) => s.id === id) ?? null;
      untracked(() => {
        if (!found) return this.error.set('Series not found.');
        if (this.editing()?.id !== id || !this.form.dirty) this.fill(found);
      });
    });
    effect(() => {
      const type = this.type();
      const types = this.setup.data()?.types;
      if (!this.id() && type && types?.some((t) => t.code === type)) untracked(() => this.pickType(type));
    });
  }

  protected newSeries(): void {
    this.editing.set(null);
    this.error.set(null);
    this.form.reset({ documentType: '', name: '', branchId: '', reset: 'FiscalYear', prefix: '', suffix: '', digits: 5, isActive: true, remarks: '' });
    this.form.controls.documentType.enable();
    this.form.controls.reset.enable();
    if (this.id()) void this.router.navigate(['/app/settings/numbering']);
  }

  protected edit(series: Series): void {
    void this.router.navigate(['/app/settings/numbering', series.id]);
    this.fill(series);
  }

  protected typeChanged(code: string): void {
    this.pickType(code);
  }

  protected addToken(token: string): void {
    const prefix = this.form.controls.prefix;
    prefix.setValue(prefix.value + token);
    prefix.markAsDirty();
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const body: SaveSeries = {
      documentType: v.documentType, name: v.name.trim(), branchId: v.branchId || null, prefix: v.prefix.trim(), suffix: v.suffix.trim() || null,
      digits: Number(v.digits), reset: v.reset, isActive: v.isActive, remarks: v.remarks.trim() || null,
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.editing()?.id;
      const saved = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(`${saved.name} saved`);
      await this.setup.refresh(this.api.setup());
      this.edit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(series: Series): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `series "${series.name}"`,
      description: 'Only a series that has not numbered any document can be deleted.',
      request: () => this.api.remove(series.id),
      success: `${series.name} deleted`,
    });
    if (!deleted) return;
    if (this.editing()?.id === series.id) this.newSeries();
    await this.setup.refresh(this.api.setup());
  }

  protected reload(): Promise<void> {
    return this.setup.load(this.api.setup());
  }

  private actionsFor(series: Series): RowAction[] {
    const actions: RowAction[] = [{ label: 'Edit', run: () => this.edit(series) }];
    if (!series.used) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(series) });
    return actions;
  }

  private pickType(code: string): void {
    const type = this.setup.data()?.types.find((t) => t.code === code);
    const c = this.form.controls;
    c.documentType.setValue(code);
    if (type && !c.name.dirty) c.name.setValue(type.name);
    if (!c.prefix.dirty) c.prefix.setValue(code ? `${code}-{FY}-` : '');
  }

  private fill(s: Series): void {
    this.editing.set(s);
    this.error.set(null);
    this.form.reset({
      documentType: s.documentType, name: s.name, branchId: s.branchId ?? '', reset: s.reset, prefix: s.prefix, suffix: s.suffix ?? '',
      digits: s.digits, isActive: s.isActive, remarks: s.remarks ?? '',
    });
    this.form.controls.documentType.disable();
    if (s.used) this.form.controls.reset.disable();
    else this.form.controls.reset.enable();
  }

  private async load(): Promise<void> {
    await this.reload();
    try {
      this.branches.set((await firstValueFrom(this.branchesApi.branches())).filter((b) => b.isActive));
    } catch {
      this.branches.set([]);   // without Branches.View: "All branches" only
    }
  }
}
