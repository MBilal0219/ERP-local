import { effect, inject, Injectable, signal } from '@angular/core';
import { AuthStore } from '../../../core/auth/data-access/auth.store';
import { SearchHit, SearchKind } from './search.api';

export interface RecentRecord {
  link: string;
  title: string;
  subtitle: string | null;
  kind: SearchKind;
}

const MAX = 8;

/** The records last opened from search, newest first: per user and company, in this browser. */
@Injectable({ providedIn: 'root' })
export class RecentRecords {
  private readonly auth = inject(AuthStore);
  private key: string | null = null;
  readonly items = signal<RecentRecord[]>([]);

  constructor() {
    effect(() => {
      const me = this.auth.me();
      this.key = me?.session.tenant ? `recent-records:${me.user.id}:${me.session.tenant.id}` : null;
      this.items.set(this.key ? this.read(this.key) : []);
    });
  }

  add(hit: SearchHit, kind: SearchKind): void {
    const next = [{ link: hit.link, title: hit.title, subtitle: hit.subtitle, kind }, ...this.items().filter((r) => r.link !== hit.link)].slice(0, MAX);
    this.items.set(next);
    if (this.key) localStorage.setItem(this.key, JSON.stringify(next));
  }

  private read(key: string): RecentRecord[] {
    try {
      const value = JSON.parse(localStorage.getItem(key) ?? '[]');
      return Array.isArray(value) ? value.slice(0, MAX) : [];
    } catch {
      return [];
    }
  }
}
