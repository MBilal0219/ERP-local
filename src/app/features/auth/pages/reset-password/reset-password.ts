import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthApi } from '../../../../core/auth/data-access/auth.api';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { NewPassword, SetPasswordForm } from '../../components/set-password-form/set-password-form';

/** /reset-password?email=…&token=… from the email link. Success signs out every device (M02 §6.6). */
@Component({
  selector: 'app-reset-password-page',
  imports: [RouterLink, HlmButtonImports, HlmCardImports, AuthCardHeader, SetPasswordForm, FormErrorAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reset-password.html',
})
export class ResetPasswordPage {
  private readonly api = inject(AuthApi);
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);

  readonly email = input<string>();
  readonly token = input<string>();

  protected readonly linkValid = computed(() => !!this.email() && !!this.token());
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async save(value: NewPassword): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.resetPassword(this.email()!, this.token()!, value.password));
      this.store.clear();
      toast.success('Password changed. Sign in with your new password.');
      await this.router.navigate(['/login']);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
