import { HlmItemImports } from '@spartan-ng/helm/item';
import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { SessionItem } from '../../components/session-item/session-item';
import { AccountApi, AccountSession, deviceTitle } from '../../data-access/account.api';

/**
 * My account → Sessions (M02 §6.5a; pattern from nexa-bee SES-4/5): every device signed in to my account, this one
 * first and marked. Any other device can be signed out, or all of them at once — it leaves immediately (its next
 * request is refused and its live connection tells it right away). Live: a sign-in or sign-out anywhere updates the list.
 */
@Component({
  selector: 'app-sessions-page',
  imports: [HlmButtonImports, HlmCardImports, HlmItemImports, HlmSkeletonImports, HlmSpinnerImports, FormErrorAlert, LivePulse, PageHeader, SessionItem],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sessions.html',
})
export class SessionsPage implements OnInit {
  private readonly api = inject(AccountApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly sessions = new ResourceState<AccountSession[]>();
  protected readonly now = signal(Date.now());
  protected readonly revoking = signal<string | null>(null);
  protected readonly revokingOthers = signal(false);
  protected readonly others = computed(() => (this.sessions.data() ?? []).filter((s) => !s.current).length);
  protected readonly updatedAt = liveRefresh([LiveTopics.sessions], () => this.reload(true));

  ngOnInit(): void {
    void this.reload();
  }

  protected async reload(quiet = false): Promise<void> {
    await this.sessions[quiet ? 'refresh' : 'load'](this.api.sessions());
    this.now.set(Date.now());
  }

  protected async revoke(session: AccountSession): Promise<void> {
    const title = deviceTitle(session);
    const ok = await this.confirm.ask({
      title: `Sign out ${title}?`,
      description: 'That device is signed out right away and has to sign in again with the password.',
      confirmLabel: 'Sign out',
      destructive: true,
    });
    if (!ok) return;
    this.revoking.set(session.id);
    try {
      await firstValueFrom(this.api.revoke(session.id));
      toast.success(`${title} signed out`);
      await this.reload(true);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.revoking.set(null);
    }
  }

  protected async revokeOthers(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Sign out all other devices?',
      description: 'Every device except this one is signed out right away. Use this if you lost a phone or signed in on a shared computer.',
      confirmLabel: 'Sign out others',
      destructive: true,
    });
    if (!ok) return;
    this.revokingOthers.set(true);
    try {
      const { revoked } = await firstValueFrom(this.api.revokeOthers());
      toast.success(revoked === 1 ? '1 device signed out' : `${revoked} devices signed out`);
      await this.reload(true);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.revokingOthers.set(false);
    }
  }
}
