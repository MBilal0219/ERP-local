import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideRadio, lucideRefreshCw, lucideWifiOff } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { LiveState } from '../../live/live.models';

interface View {
  text: string;
  icon: string;
  classes: string;
  title: string;
}

// Semantic tokens only; state = icon + text + colour, never colour alone.
const VIEWS: Record<Exclude<LiveState, 'idle'>, View> = {
  live: { text: 'Live', icon: 'lucideRadio', classes: 'bg-success-soft text-success border-success/20', title: 'Changes by others appear instantly.' },
  connecting: { text: 'Connecting', icon: 'lucideRefreshCw', classes: 'bg-warning-soft text-warning-text border-warning/20', title: 'Connecting to live updates…' },
  reconnecting: { text: 'Reconnecting', icon: 'lucideRefreshCw', classes: 'bg-warning-soft text-warning-text border-warning/20', title: 'Connection lost — reconnecting. Data refreshes when it is back.' },
  offline: { text: 'Offline', icon: 'lucideWifiOff', classes: 'bg-muted text-muted-foreground border-border', title: 'Live updates are off — still retrying. Reload a page to see the latest data.' },
};

/** Top-bar live connection badge (ERP module 01 §3). Presentational. Hidden when there is no tenant session. */
@Component({
  selector: 'app-live-status',
  imports: [NgIcon, HlmBadgeImports],
  providers: [provideIcons({ lucideRadio, lucideRefreshCw, lucideWifiOff })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './live-status.html',
})
export class LiveStatus {
  readonly state = input.required<LiveState>();

  protected readonly view = computed(() => {
    const state = this.state();
    return state === 'idle' ? null : VIEWS[state];
  });
  protected readonly spinning = computed(() => this.state() === 'connecting' || this.state() === 'reconnecting');
}
