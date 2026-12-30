import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { debounceTime, firstValueFrom } from 'rxjs';
import { AuthStore } from '../../../core/auth/data-access/auth.store';
import { LiveTopics } from '../../../core/live/live.models';
import { LiveService } from '../../../core/live/live.service';
import { NotificationItem, NotificationsApi } from './notifications.api';

const LATEST = 8;

/**
 * The bell (ERP notifications): the unread count and the latest lines for the current company session, kept fresh
 * by the live topic notifications.changed. Something new pops up as a toast with "Open", and, while this tab is in the
 * background and the browser allows it, as a desktop notification.
 */
@Injectable({ providedIn: 'root' })
export class NotificationsStore {
  private readonly api = inject(NotificationsApi);
  private readonly auth = inject(AuthStore);
  private readonly router = inject(Router);

  readonly latest = signal<NotificationItem[] | null>(null);
  readonly unread = signal(0);
  readonly error = signal(false);
  readonly badge = computed(() => (this.unread() > 99 ? '99+' : String(this.unread())));
  /** Desktop notifications: asked for only from the bell's "Turn on" button, never on load. */
  readonly desktop = signal<NotificationPermission | 'unsupported'>(typeof Notification === 'undefined' ? 'unsupported' : Notification.permission);

  /** Ids already seen in this session, so a refresh does not toast the same line twice. */
  private seen = new Set<string>();
  private session: string | null = null;

  constructor() {
    effect(() => {
      const me = this.auth.me();
      const key = me?.session.tenant ? `${me.user.id}:${me.session.tenant.id}` : null;
      untracked(() => this.switchTo(key));
    });
    inject(LiveService)
      .on([LiveTopics.notifications])
      .pipe(debounceTime(250))
      .subscribe(() => void this.refresh(true));
  }

  async refresh(announce = false): Promise<void> {
    if (!this.session) return;
    const session = this.session;
    try {
      const page = await firstValueFrom(this.api.list({ pageSize: LATEST }));
      if (session !== this.session) return;
      if (announce) this.announce(page.items);
      for (const n of page.items) this.seen.add(n.id);
      this.latest.set(page.items);
      this.unread.set(page.unread);
      this.error.set(false);
    } catch {
      if (session === this.session) this.error.set(true);
    }
  }

  async markRead(item: NotificationItem): Promise<void> {
    if (item.readAt) return;
    this.patch(item.id);
    this.unread.update((n) => Math.max(0, n - 1));
    await firstValueFrom(this.api.read(item.id)).catch(() => undefined);
  }

  async markAllRead(): Promise<void> {
    const { count } = await firstValueFrom(this.api.readAll());
    const now = new Date().toISOString();
    this.latest.update((list) => list?.map((n) => (n.readAt ? n : { ...n, readAt: now })) ?? list);
    this.unread.set(0);
    toast.success(count === 1 ? '1 notification marked as read' : `${count} notifications marked as read`);
  }

  async enableDesktop(): Promise<void> {
    if (typeof Notification === 'undefined') return;
    const answer = await Notification.requestPermission();
    this.desktop.set(answer);
    if (answer === 'granted') toast.success('Desktop alerts are on', { description: 'New notifications show on your computer while this tab is in the background.' });
    else toast.info('Desktop alerts stay off', { description: 'You can allow them later in the browser’s site settings.' });
  }

  /** Opens the record and marks the line read. */
  async open(item: NotificationItem): Promise<void> {
    void this.markRead(item);
    if (item.link) await this.router.navigateByUrl(item.link);
  }

  private switchTo(key: string | null): void {
    if (key === this.session) return;
    this.session = key;
    this.seen = new Set();
    this.latest.set(null);
    this.unread.set(0);
    if (key) void this.refresh(false);
  }

  /** New and unread → a toast, and a desktop notification while the tab is hidden (the server never tells me about my own actions). */
  private announce(items: NotificationItem[]): void {
    const me = this.auth.me()?.user.id;
    const fresh = items.filter((n) => !this.seen.has(n.id) && !n.readAt && n.actorUserId !== me).slice(0, 3);
    for (const n of fresh.reverse()) {
      const options = {
        description: n.body ?? undefined,
        action: n.link ? { label: 'Open', onClick: () => void this.open(n) } : undefined,
      };
      if (n.kind === 'Warning') toast.warning(n.title, options);
      else if (n.kind === 'Error') toast.error(n.title, options);
      else toast.info(n.title, options);
      if (document.hidden && this.desktop() === 'granted') {
        const shown = new Notification(n.title, { body: n.body ?? undefined, tag: n.id, icon: '/favicon.svg' });
        shown.onclick = () => {
          window.focus();
          void this.open(n);
          shown.close();
        };
      }
    }
  }

  private patch(id: string): void {
    const now = new Date().toISOString();
    this.latest.update((list) => list?.map((n) => (n.id === id ? { ...n, readAt: now } : n)) ?? list);
  }
}
