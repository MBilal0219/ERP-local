import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleCheck, lucideCircleX, lucideInfo, lucideTriangleAlert } from '@ng-icons/lucide';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { timeAgo } from '../../../../shared/pipes/time-ago';
import { NotificationItem, NotificationKind } from '../../data-access/notifications.api';

const KIND: Record<NotificationKind, { icon: string; classes: string; label: string }> = {
  Info: { icon: 'lucideInfo', classes: 'bg-info-soft text-info', label: 'Update' },
  Success: { icon: 'lucideCircleCheck', classes: 'bg-success-soft text-success', label: 'Done' },
  Warning: { icon: 'lucideTriangleAlert', classes: 'bg-warning-soft text-warning-text', label: 'Warning' },
  Error: { icon: 'lucideCircleX', classes: 'bg-destructive-soft text-destructive', label: 'Failed' },
};

/**
 * One notification line, the same in the bell and on the Notifications page: kind icon (icon + hidden text, never
 * colour alone), title, detail, time; unread lines carry a dot and bold title. Clicking opens the record.
 */
@Component({
  selector: 'app-notification-row',
  imports: [NgIcon, HlmItemImports],
  providers: [provideIcons({ lucideCircleCheck, lucideCircleX, lucideInfo, lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button hlmItem type="button" size="sm" class="hover:bg-muted/60 w-full text-start" [class.cursor-default]="!item().link && !!item().readAt"
      (click)="pick.emit(item())">
      <div hlmItemMedia variant="icon" [class]="kind().classes">
        <ng-icon [name]="kind().icon" aria-hidden="true" />
        <span class="sr-only">{{ kind().label }}</span>
      </div>
      <div hlmItemContent class="min-w-0">
        <div hlmItemTitle class="w-full" [class.font-semibold]="unread()" [class.font-normal]="!unread()">
          <span class="line-clamp-2">{{ item().title }}</span>
        </div>
        <p hlmItemDescription class="flex flex-wrap gap-x-2">
          @if (item().body; as body) {
            <span>{{ body }}</span>
            <span aria-hidden="true">·</span>
          }
          <time class="tabular-nums" [attr.datetime]="item().createdAt">{{ when() }}</time>
        </p>
      </div>
      @if (unread()) {
        <span class="bg-primary size-2 shrink-0 self-center rounded-full" aria-label="Unread"></span>
      }
    </button>
  `,
})
export class NotificationRow {
  readonly item = input.required<NotificationItem>();
  /** Shared clock, so every row of a list says "5 minutes ago" from the same moment. */
  readonly now = input(Date.now());
  readonly pick = output<NotificationItem>();

  protected readonly kind = computed(() => KIND[this.item().kind] ?? KIND.Info);
  protected readonly unread = computed(() => !this.item().readAt);
  protected readonly when = computed(() => timeAgo(this.item().createdAt, this.now()));
}
