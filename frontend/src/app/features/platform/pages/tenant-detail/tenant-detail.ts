import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, Observable } from 'rxjs';
import { TenantSidebarCard } from '../../../menu-design/components/tenant-sidebar-card/tenant-sidebar-card';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ResourceState } from '../../../../shared/util/resource-state';
import { SuspendDialog } from '../../components/suspend-dialog/suspend-dialog';
import { TenantFacts } from '../../components/tenant-facts/tenant-facts';
import { TenantModules } from '../../components/tenant-modules/tenant-modules';
import { PlatformApi } from '../../data-access/platform.api';
import { TenantDetails } from '../../data-access/platform.models';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { toastError } from '../../../../core/http/error-toast.interceptor';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/** Tenant detail (counts only) + edit / delete / suspend / reactivate / owner invite / owner access reset (M01 §6). */
@Component({
  selector: 'app-tenant-detail-page',
  imports: [ShortcutKey, LivePulse, RouterLink, HlmButtonImports, HlmSkeletonImports, EmptyState, PageHeader, SuspendDialog, TenantFacts, TenantModules, TenantSidebarCard],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-detail.html',
})
export class TenantDetailPage {
  private readonly api = inject(PlatformApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);

  readonly id = input.required<string>();

  protected readonly tenant = new ResourceState<TenantDetails>();
  protected readonly updatedAt = liveRefresh([LiveTopics.tenants], () => this.tenant.refresh(this.api.tenant(this.id())));
  protected readonly suspendOpen = signal(false);
  protected readonly busy = signal(false);

  constructor() {
    effect(() => void this.reload());
  }

  protected reload(): Promise<void> {
    return this.tenant.load(this.api.tenant(this.id()));
  }

  protected async suspend(reason: string): Promise<void> {
    if (await this.run(this.api.suspend(this.id(), reason), 'Tenant suspended')) this.suspendOpen.set(false);
  }

  protected async reactivate(): Promise<void> {
    if (await this.confirm.ask({ title: 'Reactivate tenant?', description: 'Members can sign in again immediately.', confirmLabel: 'Reactivate' }))
      await this.run(this.api.reactivate(this.id()), 'Tenant reactivated');
  }

  protected async resendInvite(): Promise<void> {
    await this.run(this.api.resendOwnerInvite(this.id()), 'Invitation sent to the owner');
  }

  protected async resetAccess(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Reset owner access?',
      description: 'The owner is signed out on all devices and receives an email to choose a new password.',
      confirmLabel: 'Reset access',
      destructive: true,
    });
    if (ok) await this.run(this.api.resetOwnerAccess(this.id()), 'Owner signed out — reset email sent');
  }

  protected async remove(tenant: TenantDetails): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `tenant "${tenant.name}"`,
      description: 'Every member loses access immediately and the tenant leaves all lists. Its code can be used again.',
      request: () => this.api.deleteTenant(tenant.id),
      success: `${tenant.name} deleted`,
    });
    if (deleted) await this.router.navigate(['/platform/tenants']);
  }

  private async run(request: Observable<unknown>, success: string): Promise<boolean> {
    this.busy.set(true);
    try {
      await firstValueFrom(request);
      toast.success(success);
      await this.reload();
      return true;
    } catch (error) {
      toastError(error);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
