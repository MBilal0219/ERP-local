import { computed, inject, Injectable } from '@angular/core';
import { AuthStore } from '../auth/data-access/auth.store';
import { PermissionCode } from './permissions';

/**
 * Reads the permissions of the current session from /api/auth/me (owners get the whole catalog there).
 * Used to hide menu items and buttons — purely UX (M03 §5.2); every request is re-checked by the API.
 */
@Injectable({ providedIn: 'root' })
export class PermissionService {
  private readonly store = inject(AuthStore);
  private readonly granted = computed(() => new Set(this.store.permissions()));

  has(code: PermissionCode | null | undefined): boolean {
    return !code || this.granted().has(code);
  }

  hasAny(codes: readonly PermissionCode[]): boolean {
    return codes.length === 0 || codes.some((c) => this.granted().has(c));
  }

  /** Reactive variant for templates/computed signals. */
  can(code: PermissionCode) {
    return computed(() => this.granted().has(code));
  }
}
