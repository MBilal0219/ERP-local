import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { AuthStore } from '../../auth/data-access/auth.store';
import { problemMessage } from '../../http/problem';
import { LiveService } from '../../live/live.service';
import { PermissionService } from '../../permissions/permission.service';
import { DirectionService } from '../../theme/direction.service';
import { filterMenu, MenuGroup, TENANT_MENU } from '../menu.config';
import { Shell } from '../shell/shell';

/** Tenant shell (M00 AppLayout): permission-filtered sidebar, tenant switcher, sign out. */
@Component({
  selector: 'app-app-layout',
  imports: [RouterOutlet, Shell],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app-layout.html',
})
export class AppLayout {
  private readonly store = inject(AuthStore);
  private readonly permissions = inject(PermissionService);
  private readonly router = inject(Router);
  private readonly direction = inject(DirectionService);

  protected readonly me = this.store.me;
  protected readonly liveState = inject(LiveService).state;
  protected readonly side = computed(() => (this.direction.dir() === 'rtl' ? 'right' : 'left'));
  protected readonly tenant = computed(() => {
    const t = this.store.session()?.tenant;
    return t ? { tenantId: t.id, name: t.name } : null;
  });
  protected readonly tenants = computed(() => this.me()?.memberships ?? []);
  protected readonly groups = computed<MenuGroup[]>(() => {
    this.store.permissions();   // re-filter when permissions change
    return filterMenu(TENANT_MENU, (p) => this.permissions.has(p));
  });

  protected async switchTenant(tenantId: string): Promise<void> {
    try {
      await this.store.switchTenant(tenantId);
      toast.success(`Switched to ${this.store.session()?.tenant?.name}`);
      await this.router.navigate(['/app']);
    } catch (error) {
      toast.error(problemMessage(error));
    }
  }

  protected async signOut(everywhere: boolean): Promise<void> {
    await this.store.logout(everywhere).catch(() => undefined);
    await this.router.navigate(['/login']);
  }
}
