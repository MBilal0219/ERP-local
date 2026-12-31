import { afterNextRender, ChangeDetectionStrategy, Component, computed, DestroyRef, ElementRef, inject, input, output, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, NavigationStart, Router } from '@angular/router';
import { trackBackNavigation } from '../back-navigation';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePanelLeft } from '@ng-icons/lucide';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSidebarImports, HlmSidebarService } from '@spartan-ng/helm/sidebar';
import { LiveState } from '../../live/live.models';
import { AppSearch } from '../app-search/app-search';
import { ShortcutHelp } from '../../shortcuts/shortcut-help';
import { ThemeToggle } from '../../theme/theme-toggle/theme-toggle';
import { SidebarNav } from '../app-sidebar/sidebar-nav/sidebar-nav';
import { SidebarOrg } from '../app-sidebar/sidebar-org/sidebar-org';
import { SidebarUser } from '../app-sidebar/sidebar-user/sidebar-user';
import { BranchSwitcher } from '../branch-switcher/branch-switcher';
import { Breadcrumbs } from '../breadcrumbs/breadcrumbs';
import { LiveStatus } from '../live-status/live-status';
import { NotificationBell } from '../../../features/notifications/components/notification-bell/notification-bell';
import { MenuGroup, MenuItem, TenantChoice } from '../menu.config';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../shared/components/animated-icon/animate-icon';
import { applyDateSettings } from '../../../shared/pipes/app-date.pipe';
import { GeneralSettingsApi } from '../../company/general-settings.api';

/**
 * M00 §7 application shell on spartan's sidebar pattern (https://spartan.ng/components/sidebar):
 * `hlmSidebarWrapper` › `hlm-sidebar` (inset, collapsible to icons, rail; header = organization switcher,
 * content = permission-filtered groups, footer = user menu) + `main hlmSidebarInset`: a bar that stays at the top (trigger · branch · search · live · theme, nexa-bee's page bar)
 * and the page below it, the only part that scrolls, with the breadcrumbs at its top
 * (+ live connection badge, ERP module 01 §3) and the page content (projected router-outlet). `hlm-sidebar` must stay a direct sibling of `main` — the inset
 * styling uses a CSS `peer` selector. Presentational.
 */
@Component({
  selector: 'app-shell',
  imports: [AnimateIcon, HlmButtonImports, NgScrollbar, HlmScrollAreaImports, NgIcon, HlmSeparatorImports, HlmSidebarImports, AppSearch, ShortcutHelp, SidebarNav, SidebarOrg, SidebarUser, BranchSwitcher, Breadcrumbs, LiveStatus, NotificationBell, ThemeToggle],
  providers: [provideIcons({ lucidePanelLeft })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.html',
})
export class Shell {
  protected readonly sidebar = inject(HlmSidebarService);
  readonly groups = input.required<MenuGroup[]>();
  readonly menuLoading = input(false);
  /** Pages hidden from the sidebar that search still finds. */
  readonly hiddenPages = input<MenuItem[]>([]);
  protected readonly searchGroups = computed<MenuGroup[]>(() =>
    this.hiddenPages().length ? [...this.groups(), { label: 'Not in the sidebar', items: this.hiddenPages() }] : this.groups());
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

  private readonly scroller = viewChild.required(NgScrollbar);
  private readonly navContent = viewChild.required<ElementRef<HTMLElement>>('navContent');
  /** The menu has scrolled under the logo. */
  protected readonly navScrolled = signal(false);
  /** More menu below, under the profile. */
  protected readonly navMore = signal(false);

  protected measureNav(): void {
    const el = this.navContent().nativeElement;
    this.navScrolled.set(el.scrollTop > 0);
    this.navMore.set(el.scrollTop + el.clientHeight < el.scrollHeight - 1);
  }

  constructor() {
    const destroyRef = inject(DestroyRef);
    // Dates show from this device's saved copy at once; the company's current settings replace it for what renders next.
    inject(GeneralSettingsApi).get().pipe(takeUntilDestroyed(destroyRef)).subscribe({ next: applyDateSettings, error: () => undefined });
    // The menu grows (loaded, a folder opened) and the window resizes without a scroll event.
    afterNextRender(() => {
      const el = this.navContent().nativeElement;
      const observer = new ResizeObserver(() => this.measureNav());
      observer.observe(el);
      for (const child of Array.from(el.children)) observer.observe(child);
      destroyRef.onDestroy(() => observer.disconnect());
    });
    // The page scrolls inside the shell, not the window: a new page starts at its top, and back / forward
    // returns to where that page was left (its rows come from the cache, so the height is there at once).
    const router = inject(Router);
    trackBackNavigation(router);
    const positions = new Map<string, number>();
    let target = 0;
    router.events.pipe(takeUntilDestroyed(destroyRef)).subscribe((e) => {
      if (e instanceof NavigationStart) {
        positions.set(router.url, this.scroller().adapter.scrollTop);
        target = e.navigationTrigger === 'popstate' ? (positions.get(e.url) ?? 0) : 0;
      } else if (e instanceof NavigationEnd) {
        this.scrollWhenTall(target);
      }
    });
  }

  /** The page may still be drawing: try for a moment until it is tall enough to reach the old place. */
  private scrollWhenTall(top: number, tries = 20): void {
    const viewport = this.scroller().adapter;
    void this.scroller().scrollTo({ top, duration: 0 });
    if (top > 0 && tries > 0 && Math.abs(viewport.scrollTop - top) > 1) setTimeout(() => this.scrollWhenTall(top, tries - 1), 50);
  }
}
