import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { BranchChecklist } from '../../../company/branches/components/branch-checklist/branch-checklist';
import { Branch } from '../../../company/branches/data-access/branches.api';
import { InviteUser, Role } from '../../data-access/settings.models';
import { RoleChecklist } from '../role-checklist/role-checklist';

/** Invite a user by email with initial roles (M03 §6). Existing EAS accounts join after entering their password. */
@Component({
  selector: 'app-invite-user-form',
  imports: [
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    BranchChecklist, FormErrorAlert, RoleChecklist,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './invite-user-form.html',
})
export class InviteUserForm {
  readonly roles = input.required<Role[]>();
  readonly branches = input<Branch[]>([]);
  readonly pending = input(false);
  readonly error = input<string | null>(null);
  readonly submitted = output<InviteUser>();
  readonly cancelled = output<void>();

  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly branchIds = signal<ReadonlySet<string>>(new Set());
  protected readonly form = new FormGroup({
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    fullName: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(200)] }),
  });

  protected submit(): void {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const { email, fullName } = this.form.getRawValue();
    this.submitted.emit({ email: email.trim(), fullName: fullName.trim() || null, roleIds: [...this.selected()], branchIds: [...this.branchIds()] });
  }
}
