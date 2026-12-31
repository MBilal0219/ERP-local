import { signal, untracked } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { catchError, defer, firstValueFrom, Observable, Subscription, throwError } from 'rxjs';
import { allowStale } from '../../core/http/http-cache';
import { problemMessage } from '../../core/http/problem';

/**
 * Minimal loading / data / error holder for list pages (every list needs the three states).
 * `const users = new ResourceState<UserRow[]>(); await users.load(api.users().pipe(map(r => r.items)));`
 */
export class ResourceState<T> {
  readonly data = signal<T | null>(null);
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  /** Ends the load still running, if any: a newer load wins (a filter changed while the last one ran). */
  private stopRunning: (() => void) | null = null;

  /**
   * Shows the cached answer of the same read at once when there is one (no skeleton), then the real answer
   * when it differs. Resolves on the real answer. A failure after a cached answer keeps it on screen.
   * shortcut: an edit form filled from the cache refills when a changed answer lands, so typing in that moment is lost; hold the second answer back on forms if users hit it.
   */
  load(source: Observable<T>): Promise<void> {
    this.stopRunning?.();
    this.loading.set(true);
    this.error.set(null);
    return new Promise<void>((resolve) => {
      let shown = false;
      let cached = true;   // values that arrive while subscribing are the cache's
      let done = false;
      let sub: Subscription | undefined;
      const end = () => {
        done = true;
        sub?.unsubscribe();
        if (this.stopRunning === end) this.stopRunning = null;
        resolve();
      };
      const finish = () => {
        this.loading.set(false);
        end();
      };
      sub = allowStale(() => source.subscribe({
        next: (value) => {
          shown = true;
          this.data.set(value);
          this.loading.set(false);
          if (!cached) finish();
        },
        error: (error) => {
          // Offline or a server hiccup keeps the cached answer; "not found" / "no access" means it is gone.
          const gone = error instanceof HttpErrorResponse && error.status >= 400 && error.status < 500;
          if (!shown || gone) {
            if (gone) this.data.set(null);
            this.error.set(problemMessage(error));
          }
          finish();
        },
        complete: finish,
      }));
      cached = false;
      if (done) sub.unsubscribe();
      else this.stopRunning = end;
    });
  }

  /**
   * Silent re-fetch for live updates: keeps the current rows on screen (no skeleton, no jump) and only swaps them
   * when the new data arrives. A failed refresh keeps the old rows; it shows the error only when there is nothing to show.
   */
  async refresh(source: Observable<T>): Promise<void> {
    // untracked: pages call this inside effects; reading data there would re-run the effect on every answer
    if (untracked(this.data) === null) return this.load(source);
    try {
      this.data.set(await firstValueFrom(source));
      this.error.set(null);
    } catch {
      // keep the rows we have; the next event or a manual reload tries again
    }
  }

  /**
   * A live change to a few rows (like a patch instead of a re-fetch): `source` reads only those ids with the
   * list's own filters. A row that came back replaces its old copy (or goes on top, if new); one that did not come
   * back is gone (deleted, or no longer matches the filters).
   */
  async patchRows<R>(this: ResourceState<R[]>, ids: readonly string[], source: Observable<R[]>, idOf: (row: R) => string): Promise<void> {
    if (untracked(this.data) === null) return;
    let fresh: R[];
    try {
      fresh = await firstValueFrom(source);
    } catch {
      return;   // keep the rows we have; the next event tries again
    }
    const byId = new Map(fresh.map((r) => [idOf(r), r]));
    const rows = untracked(this.data) ?? [];
    const kept = rows.flatMap((r) => (ids.includes(idOf(r)) ? (byId.has(idOf(r)) ? [byId.get(idOf(r))!] : []) : [r]));
    const known = new Set(rows.map(idOf));
    this.data.set([...fresh.filter((r) => !known.has(idOf(r))), ...kept]);
  }

  /**
   * Optimistic change (like React's useOptimistic): the screen changes at once, the request runs, and a failure
   * puts the old data back and rethrows (the error toast comes from the interceptor). Only for changes the server
   * does not compute; posting a document waits for the server.
   */
  optimistic<R>(change: (data: T) => T, request: Observable<R>): Observable<R> {
    return defer(() => {
      const before = untracked(this.data);
      if (before !== null) this.data.set(change(before));
      return request.pipe(catchError((error) => {
        this.data.set(before);
        return throwError(() => error);
      }));
    });
  }
}
