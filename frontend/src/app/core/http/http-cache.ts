import { HttpEvent, HttpInterceptorFn, HttpRequest, HttpResponse } from '@angular/common/http';
import { computed, effect, inject, Injectable } from '@angular/core';
import { concat, filter, finalize, Observable, of, share, tap } from 'rxjs';
import { AuthStore } from '../auth/data-access/auth.store';
import { BranchStore } from '../company/branch.store';

const MAX_ENTRIES = 200;
/** An answer this young is used as is, without asking again (Next.js's staleTime): a prefetch then the click. */
const FRESH_MS = 5_000;

interface Entry { url: string; response: HttpResponse<unknown>; json: string; at: number }

/**
 * The last answer of every API read, in memory, per user, company and branch (like Next.js's client cache).
 * A page that opens again shows it at once while the real request runs; the answer replaces it only when it differs.
 * Nothing is written to disk; signing out or switching company empties it.
 */
@Injectable({ providedIn: 'root' })
export class HttpCache {
  private readonly auth = inject(AuthStore);
  private readonly branch = inject(BranchStore);
  private readonly entries = new Map<string, Entry>();
  /** Reads already on the way: a second caller of the same URL shares the first request. */
  readonly inflight = new Map<string, Observable<HttpEvent<unknown>>>();

  private readonly session = computed(() => {
    const me = this.auth.me();
    return me ? `${me.user.id}:${me.session.tenant?.id ?? ''}` : null;
  });

  constructor() {
    effect(() => {
      this.session();
      this.entries.clear();
    });
  }

  key(req: HttpRequest<unknown>): string {
    const me = this.auth.me();
    return `${me?.user.id}:${me?.session.tenant?.id ?? ''}:${this.branch.selected()?.id ?? ''} ${req.urlWithParams}`;
  }

  get(key: string): Entry | undefined {
    return this.entries.get(key);
  }

  forget(key: string): void {
    this.entries.delete(key);
  }

  put(key: string, url: string, response: HttpResponse<unknown>): void {
    this.entries.delete(key);   // re-insert at the end: the Map's order is the age order
    this.entries.set(key, { url, response, json: JSON.stringify(response.body), at: Date.now() });
    if (this.entries.size > MAX_ENTRIES) this.entries.delete(this.entries.keys().next().value!);
  }

  /**
   * A save in a module (/api/sales/...) makes that module's reads stale, like Next.js's revalidatePath.
   * shortcut: any POST counts, previews too (the sale form's live totals), so that module's lists reload after a form; skip read-only POSTs if that shows.
   */
  dropModule(url: string): void {
    const module = moduleOf(url);
    for (const [key, entry] of this.entries) if (moduleOf(entry.url) === module) this.entries.delete(key);
  }
}

/** "/api/sales/invoices/1" → "/api/sales". */
export function moduleOf(url: string): string {
  return url.split('?')[0].split('/').slice(0, 3).join('/');
}

let staleAllowed = false;

/**
 * Runs `subscribe` with the cached answer allowed: a read that has one emits it first (synchronously), then the
 * real answer if it differs. Only `ResourceState.load` asks for this; every other caller gets one fresh answer.
 */
export function allowStale<T>(subscribe: () => T): T {
  staleAllowed = true;
  try {
    return subscribe();
  } finally {
    staleAllowed = false;
  }
}

const cacheable = (req: HttpRequest<unknown>) =>
  req.method === 'GET' && req.responseType === 'json' && req.url.startsWith('/api/') && !req.url.startsWith('/api/auth/');

export const httpCacheInterceptor: HttpInterceptorFn = (req, next) => {
  const cache = inject(HttpCache);
  if (!cacheable(req)) {
    if (req.method === 'GET') return next(req);
    return next(req).pipe(tap((e) => e instanceof HttpResponse && e.ok && cache.dropModule(req.url)));
  }
  const key = cache.key(req);
  const hit = staleAllowed ? cache.get(key) : undefined;
  // A parsed copy: a page that changes its rows in place must not change the cache.
  const copy = () => hit!.response.clone({ body: JSON.parse(hit!.json) });
  if (hit && Date.now() - hit.at < FRESH_MS) return of(copy());
  let fresh = cache.inflight.get(key);
  if (!fresh) {
    fresh = next(req).pipe(
      // A failed read (deleted record, access removed) must not show its old answer next time.
      tap({ next: (e) => e instanceof HttpResponse && e.ok && cache.put(key, req.url, e), error: () => cache.forget(key) }),
      finalize(() => cache.inflight.delete(key)),
      share(),
    );
    cache.inflight.set(key, fresh);
  }
  if (!hit) return fresh;
  return concat(of(copy()), fresh.pipe(filter((e) => !(e instanceof HttpResponse) || JSON.stringify(e.body) !== hit.json)));
};
