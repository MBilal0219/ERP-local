import { ChangeDetectionStrategy, Component, computed, effect, inject, input, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { TenantForm } from '../../components/tenant-form/tenant-form';
import { PlatformApi } from '../../data-access/platform.api';
import { CreateTenant, TenantDetails } from '../../data-access/platform.models';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/**
 * /platform/tenants/new (optionally ?organizationId=…) and /platform/tenants/:id/edit.
 * A new organization can be created from the dropdown without leaving the page.
 */
@Component({
  selector: 'app-tenant-form-page',
  imports: [HlmSpinnerImports, HlmButtonImports, HlmSkeletonImports, FormErrorAlert, PageHeader, TenantForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-form.html',
})
export class TenantFormPage implements OnInit {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);

  /** Route param; absent on /new. */
  readonly id = input<string | undefined>(undefined);
  /** Query param: preselects the organization (from the organization screen). */
  readonly organizationIdParam = input<string | undefined>(undefined, { alias: 'organizationId' });

  protected readonly isNew = computed(() => !this.id());
  protected readonly tenant = signal<TenantDetails | null>(null);
  protected readonly organizations = signal<EntityOption[]>([]);
  protected readonly organizationId = signal<string | null>(null);
  protected readonly creatingOrganization = signal(false);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
  }

  async ngOnInit(): Promise<void> {
    try {
      const page = await firstValueFrom(this.api.organizations());
      this.organizations.set(page.items.map((o) => ({ id: o.id, label: o.name, hint: o.city })));
      if (this.isNew() && this.organizationIdParam()) this.organizationId.set(this.organizationIdParam()!);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  /** "Create organization" inside the dropdown: create it by name, add it to the list and select it. */
  protected async createOrganization(name: string): Promise<void> {
    this.creatingOrganization.set(true);
    try {
      const created = await firstValueFrom(this.api.createOrganization({ name }));
      this.organizations.update((list) => [...list, { id: created.id, label: created.name }].sort((a, b) => a.label.localeCompare(b.label)));
      this.organizationId.set(created.id);
      toast.success(`Organization "${created.name}" created — add its details later from Organizations`);
    } catch (error) {
      toastError(error);
    } finally {
      this.creatingOrganization.set(false);
    }
  }

  protected async save(body: CreateTenant): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.id();
      const saved = await firstValueFrom(
        id ? this.api.update(id, { organizationId: body.organizationId, name: body.name, limits: body.limits }) : this.api.create(body),
      );
      toast.success(id ? `${saved.name} saved` : body.ownerPassword ? `${saved.name} created — ${body.ownerEmail} can sign in now` : `${saved.name} created — invitation sent to ${body.ownerEmail}`);
      await this.router.navigate(['/platform/tenants', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    const id = this.id();
    void this.router.navigate(id ? ['/platform/tenants', id] : ['/platform/tenants']);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      const tenant = await firstValueFrom(this.api.tenant(id));
      this.organizationId.set(tenant.organizationId);
      this.tenant.set(tenant);
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }
}
