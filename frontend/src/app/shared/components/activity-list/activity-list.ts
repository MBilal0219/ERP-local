import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { AppDatePipe } from '../../pipes/app-date.pipe';
import { TableSkeleton } from '../table-skeleton/table-skeleton';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

export interface ActivityRow {
  id: string;
  at: string;
  action: string;
  who: string;
  context?: string | null;
}

/** "Recent activity" card for dashboards: latest audit entries in a compact spartan table. */
@Component({
  selector: 'app-activity-list',
  imports: [NgScrollbar, HlmScrollAreaImports, RouterLink, HlmCardImports, HlmTableImports, AppDatePipe, TableSkeleton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './activity-list.html',
})
export class ActivityList {
  readonly title = input('Recent activity');
  readonly rows = input<ActivityRow[] | null>(null);
  readonly contextLabel = input<string | null>(null);
  readonly link = input<string | null>(null);
  protected readonly headers = computed(() => ['When', 'Action', 'By', ...(this.contextLabel() ? [this.contextLabel()!] : [])]);
}
