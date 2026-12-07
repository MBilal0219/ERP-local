import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PlazasApi } from '../../data-access/plazas.api';
import { Plaza } from '../../data-access/plazas.models';
import { FormSection } from '../../../../shared/components/form-section/form-section';

/** /app/plazas/new and /app/plazas/:id/edit. */
@Component({
  selector: 'app-plaza-form-page',
  imports: [FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    HlmTextareaImports, FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './plaza-form.html',
})
export class PlazaFormPage {
  private readonly api = inject(PlazasApi);
  private readonly router = inject(Router);

  /** Route param; absent on /new. */
  readonly id = input<string | undefined>(undefined);

  protected readonly isNew = computed(() => !this.id());
  protected readonly plaza = signal<Plaza | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(200)] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    city: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    address: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    floors: new FormControl<number | null>(null, { validators: [Validators.min(1), Validators.max(200)] }),
    notes: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(2000)] }),
  });

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    const body = { name: v.name.trim(), code: clean(v.code), city: clean(v.city), address: clean(v.address), floors: v.floors, notes: clean(v.notes) };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.id();
      const saved = await firstValueFrom(id ? this.api.updatePlaza(id, body) : this.api.createPlaza(body));
      toast.success(id ? `${saved.name} saved` : `${saved.name} created — now add its shops`);
      await this.router.navigate(['/app/plazas', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    const id = this.id();
    void this.router.navigate(id ? ['/app/plazas', id] : ['/app/plazas']);
  }

  private async load(id: string): Promise<void> {
    try {
      const p = await firstValueFrom(this.api.plaza(id));
      this.plaza.set(p);
      this.form.reset({ name: p.name, code: p.code ?? '', city: p.city ?? '', address: p.address ?? '', floors: p.floors, notes: p.notes ?? '' });
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
