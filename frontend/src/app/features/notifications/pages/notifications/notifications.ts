import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheckCheck } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { ResourceState } from '../../../../shared/util/resource-state';
import { NotificationRow } from '../../components/notification-row/notification-row';
import { NotificationItem, NotificationPage, NotificationsApi } from '../../data-access/notifications.api';
import { NotificationsStore } from '../../data-access/notifications.store';

const PAGE_SIZE = 20;

/**
 * Notifications: everything my bell has received in this company — what my team did on records I may see, what I
 * did, and saves that failed — newest first, 90 days kept. All / Unread, paged, mark one or all read. Live.
 */
@Component({
  selector: 'app-notifications-page',
  imports: [NgIcon, HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, HlmToggleGroupImports, EmptyState, FormErrorAlert,
    LivePulse, PageHeader, Pager, NotificationRow],
  providers: [provideIcons({ lucideCheckCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notifications.html',
})
export class NotificationsPage implements OnInit {
  private readonly api = inject(NotificationsApi);
  private readonly store = inject(NotificationsStore);

  protected readonly list = new ResourceState<NotificationPage>();
  protected readonly filter = signal<'all' | 'unread'>('all');
  protected readonly page = signal(1);
  protected readonly now = signal(Date.now());
  protected readonly marking = signal(false);
  protected readonly unread = computed(() => this.list.data()?.unread ?? 0);
  protected readonly pageSize = PAGE_SIZE;
  protected readonly updatedAt = liveRefresh([LiveTopics.notifications], () => this.reload(true));

  ngOnInit(): void {
    void this.reload();
  }

  protected async reload(quiet = false): Promise<void> {
    const source = this.api.list({ unread: this.filter() === 'unread', page: this.page(), pageSize: PAGE_SIZE });
    await this.list[quiet ? 'refresh' : 'load'](source);
    this.now.set(Date.now());
  }

  protected setFilter(value: unknown): void {
    const next = (Array.isArray(value) ? value[0] : value) === 'unread' ? 'unread' : 'all';
    if (next === this.filter()) return;
    this.filter.set(next);
    this.page.set(1);
    void this.reload();
  }

  protected goTo(page: number): void {
    this.page.set(page);
    void this.reload();
  }

  protected async pick(item: NotificationItem): Promise<void> {
    await this.store.open(item);
    if (!item.link) void this.reload(true);
  }

  protected async markAll(): Promise<void> {
    this.marking.set(true);
    try {
      await this.store.markAllRead();
      await this.reload(true);
    } catch {
      // the error toast comes from the HTTP layer
    } finally {
      this.marking.set(false);
    }
  }
}
