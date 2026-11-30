import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { landingUrl } from '../../../../core/auth/navigation';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { Credentials, LoginForm } from '../../components/login-form/login-form';

const LOCKOUT_MESSAGES: Record<string, string> = {
  tenant_suspended: 'Your organization has been suspended. Contact EAS or your organization owner.',
  membership_inactive: 'Your access to this organization was deactivated. Contact your administrator.',
};

/** Sign in (M02 §6.1). One membership → straight in; several → organization picker. No public sign-up. */
@Component({
  selector: 'app-login-page',
  imports: [HlmCardImports, AuthCardHeader, LoginForm, FormErrorAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.html',
})
export class LoginPage {
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);

  /** ?returnUrl=… (bound by withComponentInputBinding). */
  readonly returnUrl = input<string>();
  /** ?reason=tenant_suspended|membership_inactive (set by the interceptor on a lockout). */
  readonly reason = input<string>();

  protected readonly notice = computed(() => LOCKOUT_MESSAGES[this.reason() ?? ''] ?? null);

  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async signIn(credentials: Credentials): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const outcome = await this.store.login(credentials.email, credentials.password);
      if (outcome === 'change-password') {
        await this.router.navigate(['/change-password-required'], { queryParams: { returnUrl: this.returnUrl() ?? null } });
      } else if (outcome === 'select-tenant') {
        await this.router.navigate(['/select-tenant'], { queryParams: { returnUrl: this.returnUrl() ?? null } });
      } else {
        await this.router.navigateByUrl(landingUrl(this.store.isPlatform(), this.returnUrl()));
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
