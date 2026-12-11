import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { HlmCollapsibleImports } from '@spartan-ng/helm/collapsible';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';
import { filter, map } from 'rxjs';
import { MENU_ICONS } from '../../menu-icons';
import { activeMenuRoute, MenuGroup, MenuItem } from '../../menu.config';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

/**
 * Sidebar content (spartan docs: groups → menu → items, collapsible sub-menus for parents).
 * Exactly one item is active: the menu route the URL sits under most closely (activeMenuRoute).
 */
@Component({
  selector: 'app-sidebar-nav',
  imports: [AnimateIcon, RouterLink, NgIcon, HlmCollapsibleImports, HlmSidebarImports],
  providers: [provideIcons(MENU_ICONS)],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-nav.html',
})
export class SidebarNav {
  private readonly router = inject(Router);

  readonly groups = input.required<MenuGroup[]>();
  readonly action = output<NonNullable<MenuItem['action']>>();

  private readonly url = toSignal(
    this.router.events.pipe(filter((e) => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );

  protected readonly active = computed(() => activeMenuRoute(this.groups(), this.url()));

  protected isActive(item: MenuItem): boolean {
    return !!item.route && item.route === this.active();
  }

  /** A parent starts expanded when one of its children is the current page. */
  protected hasActiveChild(item: MenuItem): boolean {
    return (item.children ?? []).some((c) => this.isActive(c));
  }
}
