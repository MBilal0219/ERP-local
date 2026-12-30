import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBell, lucideBellOff, lucideCheckCheck } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmPopoverImports } from '@spartan-ng/helm/popover';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { NotificationItem } from '../../data-access/notifications.api';
import { NotificationsStore } from '../../data-access/notifications.store';
import { NotificationRow } from '../notification-row/notification-row';

/** Top-bar bell: unread badge, the latest lines in a popover, "Mark all read" and a link to every notification. */
@Component({
  selector: 'app-notification-bell',
  imports: [HlmScrollAreaImports, NgScrollbar, AnimateIcon, NgIcon, RouterLink, HlmButtonImports, HlmPopoverImports, HlmSeparatorImports, HlmSkeletonImports, NotificationRow],
  providers: [provideIcons({ lucideBell, lucideBellOff, lucideCheckCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './notification-bell.html',
})
export class NotificationBell {
  protected readonly store = inject(NotificationsStore);
  protected readonly open = signal(false);
  protected readonly now = signal(Date.now());
  protected readonly label = computed(() =>
    this.store.unseen() ? `Notifications, ${this.store.unseen()} new` : 'Notifications');

  protected onState(state: 'open' | 'closed'): void {
    this.open.set(state === 'open');
    if (state === 'open') {
      this.now.set(Date.now());
      void this.store.refresh().then(() => this.store.markSeen());
    }
  }

  protected async pick(item: NotificationItem): Promise<void> {
    if (item.link) this.open.set(false);
    await this.store.open(item);
  }
}
