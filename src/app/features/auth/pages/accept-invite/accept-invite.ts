import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { AuthApi } from '../../../../core/auth/data-access/auth.api';
import { InviteInfo } from '../../../../core/auth/data-access/auth.models';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { Credentials, LoginForm } from '../../components/login-form/login-form';
import { NewPassword, SetPasswordForm } from '../../components/set-password-form/set-password-form';

/**
 * /accept-invite?token=… (M02 §6.5). New person: set name + password (sign-up pattern, no public sign-up).
 * Existing account: sign in with their password to join (decision Q6).
 */
@Component({
  selector: 'app-accept-invite-page',
  imports: [
    RouterLink, HlmButtonImports, HlmCardImports, HlmSkeletonImports,
    AuthCardHeader, SetPasswordForm, LoginForm, FormErrorAlert,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './accept-invite.html',
})
export class AcceptInvitePage {
  private readonly api = inject(AuthApi);
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);

  readonly token = input<string>();

  protected readonly invite = signal<InviteInfo | null>(null);
  protected readonly loading = signal(true);
  protected readonly loadError = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    effect(() => void this.load(this.token()));
  }

  protected async acceptAsNewUser(value: NewPassword): Promise<void> {
    await this.run(() => this.store.acceptInvite(this.token()!, value.fullName ?? '', value.password));
  }

  protected async acceptAsExistingUser(credentials: Credentials): Promise<void> {
    await this.run(() => this.store.acceptInviteExisting(this.token()!, credentials.password));
  }

  private async load(token: string | undefined): Promise<void> {
    this.loading.set(true);
    this.loadError.set(null);
    if (!token) {
      this.loadError.set('This invitation link is incomplete. Open the link from your email again.');
      this.loading.set(false);
      return;
    }
    try {
      this.invite.set(await firstValueFrom(this.api.getInvite(token)));
    } catch (error) {
      this.loadError.set(problemMessage(error, 'This invitation is invalid or has expired.'));
    } finally {
      this.loading.set(false);
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      await action();
      await this.router.navigate(['/app']);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
