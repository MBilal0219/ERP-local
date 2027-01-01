import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DOCUMENT, inject } from '@angular/core';
import { Router, RouterOutlet } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { AuthStore } from '../../auth/data-access/auth.store';
import { DirectionService } from '../../theme/direction.service';
import { MenuItem, PLATFORM_MENU } from '../menu.config';
import { Shell } from '../shell/shell';
import { BackupProgressWindow } from '../../../features/platform/components/backup-progress/backup-progress';
import { toastError } from '../../http/error-toast.interceptor';

/** EAS super-admin shell (M00 PlatformLayout): same shell, "EAS Platform" badge, platform menu. */
@Component({
  selector: 'app-platform-layout',
  imports: [RouterOutlet, Shell, BackupProgressWindow],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './platform-layout.html',
})
export class PlatformLayout {
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly direction = inject(DirectionService);

  protected readonly me = this.store.me;
  protected readonly groups = PLATFORM_MENU;
  protected readonly side = computed(() => (this.direction.dir() === 'rtl' ? 'right' : 'left'));

  protected async onAction(action: NonNullable<MenuItem['action']>): Promise<void> {
    if (action !== 'open-jobs') return;
    // A navigation cannot carry the Bearer token: get a short-lived /jobs cookie first, then open the dashboard.
    const tab = this.document.defaultView?.open('about:blank', '_blank');
    try {
      await firstValueFrom(this.http.post('/api/platform/jobs-session', {}));
      if (tab) tab.location.href = '/jobs';
    } catch (error) {
      tab?.close();
      toastError(error);
    }
  }

  protected async signOut(everywhere: boolean): Promise<void> {
    await this.store.logout(everywhere).catch(() => undefined);
    await this.router.navigate(['/login']);
  }
}
