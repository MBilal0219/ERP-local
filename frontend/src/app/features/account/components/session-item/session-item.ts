import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBuilding2, lucideMapPin, lucideMonitor, lucideMonitorSmartphone, lucideSmartphone, lucideTablet } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { timeAgo } from '../../../../shared/pipes/time-ago';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountSession, deviceTitle } from '../../data-access/account.api';

const ICONS = { desktop: 'lucideMonitor', mobile: 'lucideSmartphone', tablet: 'lucideTablet', unknown: 'lucideMonitorSmartphone' } as const;

/** One signed-in device: what, where, when — and signing it out (not for the current device). */
@Component({
  selector: 'app-session-item',
  imports: [NgIcon, HlmButtonImports, HlmSpinnerImports, StatusBadge],
  providers: [provideIcons({ lucideMonitor, lucideSmartphone, lucideTablet, lucideMonitorSmartphone, lucideMapPin, lucideBuilding2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-wrap items-start gap-4 p-4 sm:flex-nowrap' },
  template: `
    <span class="bg-muted text-foreground flex size-10 shrink-0 items-center justify-center rounded-md">
      <ng-icon [name]="icon()" class="text-[length:--spacing(5)]" aria-hidden="true" />
      <span class="sr-only">{{ session().kind }}</span>
    </span>
    <div class="flex min-w-0 flex-1 flex-col gap-1">
      <p class="flex flex-wrap items-center gap-2">
        <span class="font-medium">{{ title() }}</span>
        @if (session().current) {
          <app-status-badge variant="success" text="This device" />
        }
      </p>
      <p class="text-muted-foreground flex flex-wrap items-center gap-x-3 gap-y-1 text-sm">
        <span class="inline-flex items-center gap-1"><ng-icon name="lucideBuilding2" />{{ session().workspace }}</span>
        <span class="inline-flex items-center gap-1">
          <ng-icon name="lucideMapPin" />
          {{ session().local ? 'Local network' : 'Internet' }}
          @if (session().ip; as ip) {
            <bdi dir="ltr" class="tabular-nums">· {{ ip }}</bdi>
          }
        </span>
      </p>
      <p class="text-muted-foreground flex flex-wrap gap-x-3 text-sm">
        <span>Signed in {{ signedIn() }}</span>
        <span>{{ session().current ? 'Active now' : 'Last active ' + lastActive() }}</span>
      </p>
    </div>
    @if (!session().current) {
      <button hlmBtn variant="outline" size="sm" type="button" [disabled]="busy()" (click)="revoke.emit()"
        [attr.aria-label]="'Sign out ' + title()">
        @if (busy()) { <hlm-spinner class="size-4" /> }
        Sign out
      </button>
    }
  `,
})
export class SessionItem {
  readonly session = input.required<AccountSession>();
  /** One clock for the whole list, so every row agrees. */
  readonly now = input(Date.now());
  readonly busy = input(false);
  readonly revoke = output<void>();

  protected readonly icon = computed(() => ICONS[this.session().kind] ?? ICONS.unknown);
  protected readonly title = computed(() => deviceTitle(this.session()));
  protected readonly signedIn = computed(() => formatAppDate(this.session().createdAt, true));
  protected readonly lastActive = computed(() => timeAgo(this.session().lastSeenAt, this.now()));
}
