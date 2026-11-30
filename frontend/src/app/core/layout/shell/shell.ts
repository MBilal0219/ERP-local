import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePanelLeft } from '@ng-icons/lucide';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';
import { LiveState } from '../../live/live.models';
import { ThemeToggle } from '../../theme/theme-toggle/theme-toggle';
import { SidebarNav } from '../app-sidebar/sidebar-nav/sidebar-nav';
import { SidebarOrg } from '../app-sidebar/sidebar-org/sidebar-org';
import { SidebarUser } from '../app-sidebar/sidebar-user/sidebar-user';
import { BranchSwitcher } from '../branch-switcher/branch-switcher';
import { Breadcrumbs } from '../breadcrumbs/breadcrumbs';
import { LiveStatus } from '../live-status/live-status';
import { MenuGroup, MenuItem, TenantChoice } from '../menu.config';

/**
 * M00 §7 application shell on spartan's sidebar pattern (https://spartan.ng/components/sidebar):
 * `hlmSidebarWrapper` › `hlm-sidebar` (inset, collapsible to icons, rail; header = organization switcher,
 * content = permission-filtered groups, footer = user menu) + `main hlmSidebarInset` (trigger · breadcrumbs · theme)
 * (+ live connection badge, ERP module 01 §3) and the page content (projected router-outlet). `hlm-sidebar` must stay a direct sibling of `main` — the inset
 * styling uses a CSS `peer` selector. Presentational.
 */
@Component({
  selector: 'app-shell',
  imports: [NgIcon, HlmSeparatorImports, HlmSidebarImports, SidebarNav, SidebarOrg, SidebarUser, BranchSwitcher, Breadcrumbs, LiveStatus, ThemeToggle],
  providers: [provideIcons({ lucidePanelLeft })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
})
export class Shell {
  readonly groups = input.required<MenuGroup[]>();
  readonly side = input<'left' | 'right'>('left');
  readonly platform = input(false);
  readonly userName = input.required<string>();
  readonly userEmail = input.required<string>();
  readonly tenant = input<TenantChoice | null>(null);
  readonly tenants = input<TenantChoice[]>([]);
  /** Live-updates connection; 'idle' hides the badge (platform shell). */
  readonly liveState = input<LiveState>('idle');

  readonly signOut = output<boolean>();
  readonly switchTenant = output<string>();
  readonly menuAction = output<NonNullable<MenuItem['action']>>();
}
