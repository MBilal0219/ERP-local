import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { landingUrl } from '../../../../core/auth/navigation';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { TenantPicker } from '../../components/tenant-picker/tenant-picker';

/** Step 2 of a multi-tenant login: choose the organization (pre-auth token, 5 min, memory only). */
@Component({
  selector: 'app-select-tenant-page',
  imports: [RouterLink, HlmButtonImports, HlmCardImports, AuthCardHeader, TenantPicker, FormErrorAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './select-tenant.html',
})
export class SelectTenantPage {
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);

  readonly returnUrl = input<string>();

  protected readonly tenants = computed(() => this.store.pendingSelection()?.tenants ?? []);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async choose(tenantId: string): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      await this.store.selectTenant(tenantId);
      await this.router.navigateByUrl(landingUrl(false, this.returnUrl()));
    } catch (error) {
      this.error.set(problemMessage(error, 'Your sign-in expired. Please sign in again.'));
    } finally {
      this.pending.set(false);
    }
  }
}
