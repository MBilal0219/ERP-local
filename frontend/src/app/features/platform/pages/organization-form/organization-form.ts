import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { OrganizationForm } from '../../components/organization-form/organization-form';
import { PlatformApi } from '../../data-access/platform.api';
import { OrganizationDetails, SaveOrganization } from '../../data-access/platform.models';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';

/** /platform/organizations/new and /platform/organizations/:id/edit — data entry on its own page (no drawers). */
@Component({
  selector: 'app-organization-form-page',
  imports: [HlmSpinnerImports, HlmButtonImports, HlmSkeletonImports, FormErrorAlert, PageHeader, OrganizationForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './organization-form.html',
})
export class OrganizationFormPage {
  private readonly api = inject(PlatformApi);
  private readonly router = inject(Router);

  /** Route param; absent on /new. */
  readonly id = input<string | undefined>(undefined);

  protected readonly isNew = computed(() => !this.id());
  protected readonly organization = signal<OrganizationDetails | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  constructor() {
    effect(() => {
      const id = this.id();
      if (id) void this.load(id);
    });
  }

  protected async save(body: SaveOrganization): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.id();
      const saved = await firstValueFrom(id ? this.api.updateOrganization(id, body) : this.api.createOrganization(body));
      toast.success(id ? `${saved.name} saved` : `${saved.name} created`);
      await this.router.navigate(['/platform/organizations', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    const id = this.id();
    void this.router.navigate(id ? ['/platform/organizations', id] : ['/platform/organizations']);
  }

  private async load(id: string): Promise<void> {
    this.loadError.set(null);
    try {
      this.organization.set(await firstValueFrom(this.api.organization(id)));
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }
}
