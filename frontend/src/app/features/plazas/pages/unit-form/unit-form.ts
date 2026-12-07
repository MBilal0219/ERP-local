import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PlazasApi } from '../../data-access/plazas.api';
import { SaveUnit, UNIT_STATUSES, UNIT_TYPES, UnitStatus, UnitType } from '../../data-access/plazas.models';
import { FormSection } from '../../../../shared/components/form-section/form-section';

const amount = () => new FormControl<number | null>(null, { validators: [Validators.min(0)] });

/** /app/plazas/:id/shops/new and /app/plazas/:id/shops/:unitId — add or edit a shop / unit of a plaza. */
@Component({
  selector: 'app-unit-form-page',
  imports: [FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmNativeSelectImports,
    HlmSpinnerImports, HlmTextareaImports, FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './unit-form.html',
})
export class UnitFormPage {
  private readonly api = inject(PlazasApi);
  private readonly router = inject(Router);

  /** Plaza id (route param of the parent). */
  readonly id = input.required<string>();
  /** Absent on /shops/new. */
  readonly unitId = input<string | undefined>(undefined);

  protected readonly types = UNIT_TYPES;
  protected readonly statuses = UNIT_STATUSES;
  protected readonly isNew = computed(() => !this.unitId());
  protected readonly plazaName = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly form = new FormGroup({
    unitNo: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(50)] }),
    floor: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    type: new FormControl<UnitType>('Shop', { nonNullable: true }),
    status: new FormControl<UnitStatus>('Available', { nonNullable: true }),
    areaSqFt: amount(),
    monthlyRent: amount(),
    salePrice: amount(),
    occupantName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
    notes: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
  });

  constructor() {
    effect(() => void this.load(this.id(), this.unitId()));
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const body: SaveUnit = {
      unitNo: v.unitNo.trim(), floor: v.floor.trim() || null, type: v.type, status: v.status, areaSqFt: v.areaSqFt,
      monthlyRent: v.monthlyRent, salePrice: v.salePrice, occupantName: v.occupantName.trim() || null, notes: v.notes.trim() || null,
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const unitId = this.unitId();
      await firstValueFrom(unitId ? this.api.updateUnit(unitId, body) : this.api.createUnit(this.id(), body));
      toast.success(unitId ? `Shop ${body.unitNo} saved` : `Shop ${body.unitNo} added`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/plazas', this.id()]);
  }

  private async load(plazaId: string, unitId: string | undefined): Promise<void> {
    try {
      this.plazaName.set((await firstValueFrom(this.api.plaza(plazaId))).name);
      if (!unitId) return;
      const u = await firstValueFrom(this.api.unit(unitId));
      this.form.reset({
        unitNo: u.unitNo, floor: u.floor ?? '', type: u.type, status: u.status, areaSqFt: u.areaSqFt, monthlyRent: u.monthlyRent,
        salePrice: u.salePrice, occupantName: u.occupantName ?? '', notes: u.notes ?? '',
      });
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
