import { DestroyRef, inject, Signal, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { debounceTime } from 'rxjs';
import { LiveService } from './live.service';

/**
 * For pages: re-run `reload` when a matching live event arrives (bursts are coalesced) and return the time of the
 * last live refresh, for the "updated" pulse. Call in an injection context (a field initializer):
 * `protected readonly updatedAt = liveRefresh([LiveTopics.users], () => this.users.refresh(this.api.users()));`
 */
export function liveRefresh(topics: readonly string[], reload: () => unknown, debounceMs = 300): Signal<number> {
  const updatedAt = signal(0);
  inject(LiveService)
    .on(topics)
    .pipe(debounceTime(debounceMs), takeUntilDestroyed(inject(DestroyRef)))
    .subscribe(async () => {
      await reload();
      updatedAt.set(Date.now());
    });
  return updatedAt.asReadonly();
}
