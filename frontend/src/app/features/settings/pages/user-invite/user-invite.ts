import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, Observable } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { problemMessage } from '../../../../core/http/problem';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Branch, BranchesApi } from '../../../company/branches/data-access/branches.api';
import { InviteUserForm } from '../../components/invite-user-form/invite-user-form';
import { SettingsApi } from '../../data-access/settings.api';
import { CreateUser, InviteUser, Role } from '../../data-access/settings.models';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';

/** /app/settings/users/invite — invite a user on its own page (no drawers). */
@Component({
  selector: 'app-user-invite-page',
  imports: [HlmSpinnerImports, HlmButtonImports, PageHeader, InviteUserForm],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-invite.html',
})
export class UserInvitePage implements OnInit {
  private readonly api = inject(SettingsApi);
  private readonly branchesApi = inject(BranchesApi);
  private readonly router = inject(Router);

  protected readonly roles = signal<Role[]>([]);
  protected readonly branches = signal<Branch[]>([]);
  protected readonly pending = signal(false);
  protected readonly inviteMode = signal<'invite' | 'password'>('invite');
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    void firstValueFrom(this.api.roles()).then((r) => this.roles.set(r), (e) => this.error.set(problemMessage(e)));
    // Optional: without Branches.View the new user simply joins the head office.
    void firstValueFrom(this.branchesApi.branches()).then((b) => this.branches.set(b.filter((x) => x.isActive)), () => undefined);
  }

  protected invite(body: InviteUser): Promise<void> {
    return this.run(this.api.invite(body), `Invitation sent to ${body.email}`);
  }

  protected create(body: CreateUser): Promise<void> {
    return this.run(this.api.createUser(body), `${body.fullName} can sign in now and will be asked to change the password`);
  }

  private async run(request: Observable<unknown>, success: string): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      await firstValueFrom(request);
      toast.success(success);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/settings/users']);
  }
}
