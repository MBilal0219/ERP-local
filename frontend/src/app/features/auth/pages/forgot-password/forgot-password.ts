import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideMailCheck } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthApi } from '../../../../core/auth/data-access/auth.api';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { EmailRequestForm } from '../../components/email-request-form/email-request-form';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

/** Request a reset link. The answer is identical whether or not the email exists (M02 §6.6). */
@Component({
  selector: 'app-forgot-password-page',
  imports: [AnimateIcon, 
    RouterLink, NgIcon, HlmAlertImports, HlmButtonImports, HlmCardImports,
    AuthCardHeader, EmailRequestForm, FormErrorAlert,
  ],
  providers: [provideIcons({ lucideArrowLeft, lucideMailCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './forgot-password.html',
})
export class ForgotPasswordPage {
  private readonly api = inject(AuthApi);

  protected readonly pending = signal(false);
  protected readonly sent = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async request(email: string): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.forgotPassword(email));
      this.sent.set(true);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
