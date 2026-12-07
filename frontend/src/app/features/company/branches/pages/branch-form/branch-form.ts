import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../../core/http/problem';
import { FormErrorAlert } from '../../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../../shared/components/page-header/page-header';
import { Branch, BranchesApi } from '../../data-access/branches.api';
import { FormSection } from '../../../../../shared/components/form-section/form-section';

/** /app/settings/branches/new and /app/settings/branches/:id. */
@Component({
  selector: 'app-branch-form-page',
  imports: [FormSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './branch-form.html',
})
export class BranchFormPage {
  private readonly api = inject(BranchesApi);
  private readonly router = inject(Router);

  readonly id = input<string | undefined>(undefined);

  protected readonly isNew = computed(() => !this.id());
  protected readonly branch = signal<Branch | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly form = new FormGroup({
    code: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.pattern(/^[A-Za-z0-9-]{1,20}$/)] }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(150)] }),
    city: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    phone: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(50)] }),
    address: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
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
    const body = { code: v.code.trim(), name: v.name.trim(), city: clean(v.city), phone: clean(v.phone), address: clean(v.address), isActive: v.isActive };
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
    return this.router.navigate(['/app/settings/branches']);
  }

  private async load(id: string): Promise<void> {
    try {
      const b = await firstValueFrom(this.api.branch(id));
      this.branch.set(b);
      this.form.reset({ code: b.code, name: b.name, city: b.city ?? '', phone: b.phone ?? '', address: b.address ?? '', isActive: b.isActive });
      if (b.isHeadOffice) this.form.controls.isActive.disable();
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
