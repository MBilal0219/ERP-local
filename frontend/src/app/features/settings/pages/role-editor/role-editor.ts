import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { ChangedElsewhere } from '../../../../shared/components/changed-elsewhere/changed-elsewhere';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PermissionMatrix } from '../../components/permission-matrix/permission-matrix';
import { SettingsApi } from '../../data-access/settings.api';
import { PermissionGroup, Role } from '../../data-access/settings.models';
import { FormSection } from '../../../../shared/components/form-section/form-section';

/** Create / edit a role: name, description and the permission matrix (M03 §6, §8). */
@Component({
  selector: 'app-role-editor-page',
  imports: [FormSection, 
    ReactiveFormsModule, RouterLink, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    ChangedElsewhere, FormErrorAlert, LivePulse, PageHeader, PermissionMatrix,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './role-editor.html',
})
export class RoleEditorPage {
  private readonly api = inject(SettingsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);
  private readonly canManage = inject(PermissionService).can(Permissions.Roles.Manage);

  /** Route param (`new` or a role id). */
  readonly id = input.required<string>();

  protected readonly isNew = computed(() => this.id() === 'new');
  protected readonly role = signal<Role | null>(null);
  protected readonly catalog = signal<PermissionGroup[]>([]);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  /** Permission codes as loaded; a different selection or a dirty form = unsaved edits. */
  private readonly saved = signal<ReadonlySet<string>>(new Set());
  protected readonly stale = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly readonly = computed(() => !this.canManage() || !!this.role()?.isOwnerRole);
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(300)] }),
  });

  /** Live: another screen changed this role → reload quietly, or only show a notice when there are unsaved edits. */
  protected readonly updatedAt = liveRefresh([LiveTopics.roles], () => this.remoteChange(), {
    when: (e) => !this.isNew() && touches(this.id)(e),
  });

  constructor() {
    effect(() => void this.load(this.id()));
    effect(() => {
      const lockName = this.readonly() || !!this.role()?.isSystem;
      if (lockName) this.form.controls.name.disable();
      else this.form.controls.name.enable();
      if (this.readonly()) this.form.controls.description.disable();
      else this.form.controls.description.enable();
    });
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const { name, description } = this.form.getRawValue();
    const body = { name: name.trim(), description: description.trim() || null, permissions: [...this.selected()] };
    this.pending.set(true);
    this.error.set(null);
    try {
      const role = this.role();
      await firstValueFrom(role ? this.api.updateRole(role.id, body) : this.api.createRole(body));
      toast.success(`Role "${body.name}" saved`);
      await this.router.navigate(['/app/settings/roles']);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(): Promise<void> {
    const role = this.role();
    if (!role) return;
    const deleted = await this.confirm.remove({
      what: `role "${role.name}"`,
      description: 'A role that is still assigned to users cannot be deleted — reassign them first.',
      request: () => this.api.deleteRole(role.id),
      success: `Role "${role.name}" deleted`,
    });
    if (deleted) await this.router.navigate(['/app/settings/roles']);
  }

  protected reloadLatest(): Promise<void> {
    return this.load(this.id());
  }

  private async remoteChange(): Promise<void> {
    if (this.pending()) return;   // our own save: we are leaving the page
    const sel = this.selected(), saved = this.saved();
    const dirty = this.form.dirty || sel.size !== saved.size || [...sel].some((c) => !saved.has(c));
    if (dirty) this.stale.set(true);
    else await this.load(this.id());
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    this.stale.set(false);
    try {
      this.catalog.set(await firstValueFrom(this.api.permissionCatalog()));
      const role = id === 'new' ? null : await firstValueFrom(this.api.role(id));
      this.role.set(role);
      this.form.reset({ name: role?.name ?? '', description: role?.description ?? '' });
      this.selected.set(new Set(role?.isOwnerRole ? this.catalog().flatMap((g) => g.permissions.map((p) => p.code)) : role?.permissions ?? []));
      this.saved.set(this.selected());
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }
}
