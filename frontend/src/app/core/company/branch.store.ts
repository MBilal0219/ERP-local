import { computed, inject, Injectable, signal } from '@angular/core';
import { AuthStore } from '../auth/data-access/auth.store';

const KEY = 'eas_branch';
const ALL = 'all';

/**
 * The branch picked in the top bar ("All branches" = null). Sent as X-Branch-Id on every API call, where it can only
 * narrow what the user may already see. Remembered per user and organization on this device.
 */
@Injectable({ providedIn: 'root' })
export class BranchStore {
  private readonly store = inject(AuthStore);
  private readonly picked = signal<Record<string, string>>(read());

  private readonly key = computed(() => {
    const me = this.store.me();
    return me?.session.tenant ? `${me.user.id}:${me.session.tenant.id}` : null;
  });

  readonly branches = computed(() => this.store.me()?.branches ?? []);
  readonly defaultBranch = computed(() => this.branches().find((b) => b.isDefault) ?? this.branches()[0] ?? null);
  readonly selected = computed(() => {
    const key = this.key();
    const id = key ? this.picked()[key] : null;
    // A branch taken away falls back to everything that is left.
    return this.branches().find((b) => b.id === id) ?? null;
  });
  /** Branch new records start on. */
  readonly forNewRecords = computed(() => this.selected() ?? this.defaultBranch());

  select(branchId: string | null): void {
    const key = this.key();
    if (!key) return;
    this.picked.update((p) => ({ ...p, [key]: branchId ?? ALL }));
    try {
      localStorage.setItem(KEY, JSON.stringify(this.picked()));
    } catch {
      // private mode: the choice lasts for this page load only
    }
  }
}

function read(): Record<string, string> {
  try {
    const value: unknown = JSON.parse(localStorage.getItem(KEY) ?? '{}');
    return value && typeof value === 'object' ? (value as Record<string, string>) : {};
  } catch {
    return {};
  }
}
