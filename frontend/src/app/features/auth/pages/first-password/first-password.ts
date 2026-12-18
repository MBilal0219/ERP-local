import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { landingUrl } from '../../../../core/auth/navigation';
import { problemMessage } from '../../../../core/http/problem';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AuthCardHeader } from '../../components/auth-card-header/auth-card-header';
import { NewPassword, SetPasswordForm } from '../../components/set-password-form/set-password-form';

/** /change-password-required — first sign-in with a password an administrator typed (M02 §6.7a). */
@Component({
  selector: 'app-first-password-page',
  imports: [HlmCardImports, AuthCardHeader, FormErrorAlert, SetPasswordForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <app-auth-card-header title="Choose your own password" description="Your administrator set a temporary password. Replace it to continue." />
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" title="Could not save the password" />
        <app-set-password-form [pending]="pending()" submitLabel="Save and sign in" (submitted)="save($event)" />
      </div>
    </section>
  `,
})
export class FirstPasswordPage {
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);

  readonly returnUrl = input<string>();

  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async save(value: NewPassword): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      const outcome = await this.store.firstPasswordChange(value.password);
      toast.success('Password changed');
      if (outcome === 'select-tenant') await this.router.navigate(['/select-tenant'], { queryParams: { returnUrl: this.returnUrl() ?? null } });
      else await this.router.navigateByUrl(landingUrl(this.store.isPlatform(), this.returnUrl()));
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }
}
