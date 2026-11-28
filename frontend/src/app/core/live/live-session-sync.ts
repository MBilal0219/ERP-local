import { inject, Injectable } from '@angular/core';
import { Router } from '@angular/router';
import { debounceTime } from 'rxjs';
import { AuthStore } from '../auth/data-access/auth.store';
import { requiredPermissions } from '../permissions/permission.guard';
import { PermissionService } from '../permissions/permission.service';
import { LiveTopics } from './live.models';
import { LiveService } from './live.service';

/** Wait a moment before re-reading /me: the server clears its permission/membership caches right after the commit. */
const SETTLE_MS = 300;

/**
 * Keeps the signed-in session itself live: when the user's account, roles, a role's permissions, the tenant or one
 * of the user's sessions changes, re-read /me. The menu, buttons and guards follow the new permissions at once;
 * a page whose permission was just taken away goes back to the dashboard; a deactivated user, suspended tenant or
 * revoked session gets 401/403 and the auth interceptor signs them out.
 */
@Injectable({ providedIn: 'root' })
export class LiveSessionSync {
  private readonly store = inject(AuthStore);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);

  constructor() {
    inject(LiveService)
      .on([LiveTopics.me, LiveTopics.permissions, LiveTopics.tenant, LiveTopics.sessions])
      .pipe(debounceTime(SETTLE_MS))
      .subscribe(() => void this.resync());
  }

  private async resync(): Promise<void> {
    if (!this.store.isAuthenticated()) return;
    try {
      await this.store.loadMe();
    } catch {
      return;   // the auth interceptor already handled a lost session
    }
    const denied = requiredPermissions(this.router.routerState.snapshot.root).some((code) => !this.permissions.has(code));
    if (denied) await this.router.navigate(['/app']);
  }
}
