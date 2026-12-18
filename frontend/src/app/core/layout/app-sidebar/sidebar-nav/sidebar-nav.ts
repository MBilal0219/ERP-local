import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck } from '@ng-icons/lucide';
import { HlmCollapsibleImports } from '@spartan-ng/helm/collapsible';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmSidebarImports, HlmSidebarService } from '@spartan-ng/helm/sidebar';
import { filter, map } from 'rxjs';
import { MENU_ICONS } from '../../menu-icons';
import { activeMenuRoute, MenuGroup, MenuItem } from '../../menu.config';
import { FlyoutHover, FlyoutHoverTrigger } from './flyout-hover';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

/**
 * Sidebar content (spartan docs: groups → menu → items, collapsible sub-menus for parents).
 * - Exactly one item is active: the menu route the URL sits under most closely (activeMenuRoute).
 * - One sub-menu is open at a time; going to a page opens the sub-menu that holds it.
 * - A closed sub-menu (or any sub-menu while the sidebar shows icons only) lights its parent when it holds the page.
 * - With icons only, a parent opens its sub-menu as a dropdown beside the rail (spartan dropdown-menu), on hover or click; a child that
 *   has children of its own opens the next menu on hover, to any depth.
 */
@Component({
  selector: 'app-sidebar-nav',
  imports: [AnimateIcon, FlyoutHoverTrigger, RouterLink, NgIcon, HlmCollapsibleImports, HlmDropdownMenuImports, HlmSidebarImports],
  providers: [FlyoutHover, provideIcons({ ...MENU_ICONS, lucideCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-nav.html',
})
export class SidebarNav {
  private readonly router = inject(Router);
  private readonly sidebar = inject(HlmSidebarService);
  protected readonly hover = inject(FlyoutHover);

  readonly groups = input.required<MenuGroup[]>();
  /** The menu is on its way (e.g. switching organization): show item-shaped placeholders instead of an empty bar. */
  readonly loading = input(false);
  /** Rows of the placeholder: three sections of four, five and three items. */
  protected readonly skeleton = [[1, 2, 3, 4], [1, 2, 3, 4, 5], [1, 2, 3]];
  readonly action = output<NonNullable<MenuItem['action']>>();

  private readonly url = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );

  protected readonly active = computed(() => activeMenuRoute(this.groups(), this.url()));
  /** The sub-menu that is open, by key; null when all are closed. */
  protected readonly openKey = signal<string | null>(null);
  protected readonly iconsOnly = computed(() => this.sidebar.state() === 'collapsed' && !this.sidebar.isMobile());

  /** Key of the sub-menu holding the current page. */
  private readonly activeParent = computed(() => {
    for (const group of this.groups()) {
      for (const item of group.items) {
        if (this.hasActiveChild(item)) return this.keyOf(group, item);
      }
    }
    return null;
  });

  constructor() {
    effect(() => {
      const parent = this.activeParent();
      if (parent) untracked(() => this.openKey.set(parent));
    });
  }

  protected keyOf(group: MenuGroup, item: MenuItem): string {
    return `${group.label}/${item.label}`;
  }

  protected isActive(item: MenuItem): boolean {
    return !!item.route && item.route === this.active();
  }

  /** True when the current page sits anywhere under the item, at any depth. */
  protected hasActiveChild(item: MenuItem): boolean {
    return (item.children ?? []).some((c) => this.isActive(c) || this.hasActiveChild(c));
  }

  /** The parent shows as current when its page is hidden from view. */
  protected parentActive(group: MenuGroup, item: MenuItem): boolean {
    return this.hasActiveChild(item) && (this.iconsOnly() || this.openKey() !== this.keyOf(group, item));
  }

  protected toggled(key: string, expanded: boolean): void {
    if (expanded) this.openKey.set(key);
    else if (this.openKey() === key) this.openKey.set(null);
  }

}
