import { DestroyRef, inject, Signal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime, filter } from 'rxjs';
import { LiveEvent, LiveTopics } from './live.models';
import { LiveService } from './live.service';

export interface LiveRefreshOptions {
  /** Coalesce bursts (one action can commit several times). */
  debounceMs?: number;
  /** Only events this page cares about, e.g. ids that include the record on screen. Reconnects always pass. */
  when?: (event: LiveEvent) => boolean;
}

/**
 * For pages: re-run `reload` when a matching live event arrives (bursts are coalesced) and return the time of the
 * last live refresh, for the "updated" pulse. Call in an injection context (a field initializer):
 * `protected readonly updatedAt = liveRefresh([LiveTopics.users], () => this.users.refresh(this.api.users()));`
 */
export function liveRefresh(topics: readonly string[], reload: () => unknown, options: LiveRefreshOptions = {}): Signal<number> {
  const updatedAt = signal(0);
  const when = options.when ?? (() => true);
  inject(LiveService)
    .on(topics)
    .pipe(
      filter((e) => e.topic === LiveTopics.reconnected || when(e)),
      debounceTime(options.debounceMs ?? 300),
      takeUntilDestroyed(inject(DestroyRef)),
    )
    .subscribe(async () => {
      await reload();
      updatedAt.set(Date.now());
    });
  return updatedAt.asReadonly();
}

/** `when` helper: the event names this id, or names no ids at all (a list-wide change). */
export const touches = (id: () => string) => (event: LiveEvent) => event.ids.length === 0 || event.ids.includes(id());
