import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../../core/http/problem';
import { FormErrorAlert } from '../../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../../shared/components/page-header/page-header';
import { Branch, BranchesApi } from '../../../branches/data-access/branches.api';
import { SaveSeries, Series, SERIES_RESETS, SERIES_TOKENS, SeriesApi, SeriesReset, seriesSample, SeriesSetup } from '../../data-access/series.api';

/** /app/settings/numbering/new (?type=CRV) and /app/settings/numbering/:id. */
@Component({
  selector: 'app-series-form-page',
  imports: [
    ReactiveFormsModule, HlmButtonImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmNativeSelectImports, HlmSpinnerImports,
    FormErrorAlert, FormSection, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './series-form.html',
})
export class SeriesFormPage {
  private readonly api = inject(SeriesApi);
  private readonly branchesApi = inject(BranchesApi);
  private readonly router = inject(Router);

  readonly id = input<string | undefined>(undefined);
  /** Query param: the document type a new series starts with. */
  readonly type = input<string | undefined>(undefined);

  protected readonly resets = SERIES_RESETS;
  protected readonly tokens = SERIES_TOKENS;
  protected readonly isNew = computed(() => !this.id());
  protected readonly setup = signal<SeriesSetup | null>(null);
  protected readonly series = signal<Series | null>(null);
  protected readonly branches = signal<Branch[]>([]);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly form = new FormGroup({
    documentType: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    branchId: new FormControl('', { nonNullable: true }),
    prefix: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(30)] }),
    suffix: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(20)] }),
    digits: new FormControl(5, { nonNullable: true, validators: [Validators.required, Validators.min(3), Validators.max(8)] }),
    reset: new FormControl<SeriesReset>('FiscalYear', { nonNullable: true }),
    isActive: new FormControl(true, { nonNullable: true }),
    remarks: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(300)] }),
  });

  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  /** What the first number of this pattern looks like today (the list shows the real next one). */
  protected readonly sample = computed(() => {
    const v = { ...this.form.getRawValue(), ...this.value() };
    const digits = Math.min(8, Math.max(3, Number(v.digits) || 5));
    const next = this.series() && !this.isNew() ? Number(this.series()!.next.match(/(\d+)\D*$/)?.[1] ?? 1) : 1;
    return seriesSample({ prefix: v.prefix ?? '', suffix: v.suffix ?? '', digits }, next, new Date(), this.setup()?.fyCode ?? null);
  });

  /** The rule the server enforces, shown before saving. */
  protected readonly patternHint = computed(() => {
    const v = { ...this.form.getRawValue(), ...this.value() };
    const pattern = (v.prefix ?? '') + (v.suffix ?? '');
    if (!pattern.trim()) return 'Enter a prefix or a suffix, so numbers of different documents cannot clash.';
    if (v.reset === 'FiscalYear' && !pattern.includes('{FY}')) return 'Starting again every financial year needs {FY} in the prefix or suffix.';
    if (v.reset === 'Month' && !(pattern.includes('{MM}') && (pattern.includes('{FY}') || pattern.includes('{YY'))))
      return 'Starting again every month needs {MM} and a year ({FY}, {YYYY} or {YY}).';
    return null;
  });

  constructor() {
    void this.loadSetup();
    effect(() => {
      const id = this.id();
      const setup = this.setup();
      if (id && setup) this.fill(setup.series.find((s) => s.id === id) ?? null);
    });
    effect(() => {
      const type = this.type();
      const setup = this.setup();
      if (!this.id() && type && setup?.types.some((t) => t.code === type)) this.pickType(type);
    });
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
      const id = this.id();
      const saved = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(`${saved.name} saved`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/settings/numbering']);
  }

  private pickType(code: string): void {
    const type = this.setup()?.types.find((t) => t.code === code);
    const c = this.form.controls;
    c.documentType.setValue(code);
    if (type && !c.name.dirty) c.name.setValue(type.name);
    if (!c.prefix.dirty) c.prefix.setValue(code ? `${code}-{FY}-` : '');
  }

  private fill(s: Series | null): void {
    this.series.set(s);
    if (!s) return void this.error.set('Series not found.');
    this.form.reset({
      documentType: s.documentType, name: s.name, branchId: s.branchId ?? '', prefix: s.prefix, suffix: s.suffix ?? '', digits: s.digits,
      reset: s.reset, isActive: s.isActive, remarks: s.remarks ?? '',
    });
    this.form.controls.documentType.disable();
    if (s.used) this.form.controls.reset.disable();
  }

  private async loadSetup(): Promise<void> {
    try {
      const [setup, branches] = await Promise.all([firstValueFrom(this.api.setup()), firstValueFrom(this.branchesApi.branches())]);
      this.branches.set(branches.filter((b) => b.isActive || b.id === this.series()?.branchId));
      this.setup.set(setup);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
