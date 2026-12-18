import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { AuthStore } from '../../auth/data-access/auth.store';
import { problemMessage } from '../../http/problem';
import { LiveService } from '../../live/live.service';
import { DirectionService } from '../../theme/direction.service';
import { MenuGroup } from '../menu.config';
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
  /** Filtered on the server and re-read with /me whenever access changes (live), so it is right on the first paint. */
  protected readonly groups = computed<MenuGroup[]>(() => (this.switching() ? [] : this.me()?.menu ?? []));
  /** Switching organization: the old menu would be wrong, so the sidebar shows placeholders until the new /me arrives. */
  protected readonly switching = signal(false);

  protected async switchTenant(tenantId: string): Promise<void> {
    this.switching.set(true);
    try {
      await this.store.switchTenant(tenantId);
      toast.success(`Switched to ${this.store.session()?.tenant?.name}`);
      await this.router.navigate(['/app']);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.switching.set(false);
    }
  }

  protected async signOut(everywhere: boolean): Promise<void> {
    await this.store.logout(everywhere).catch(() => undefined);
    await this.router.navigate(['/login']);
  }
}
