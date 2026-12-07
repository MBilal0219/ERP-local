import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { IsActiveMatchOptions, Router, RouterLink, RouterLinkActive } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBriefcase, lucideBuilding2, lucideChartLine, lucideChevronRight, lucideContact, lucideLayoutDashboard, lucideListTree, lucideFolderTree, lucideFileText, lucideReceiptText, lucideNetwork, lucideLayers, lucideTags,
  lucideScrollText, lucideServerCog, lucideSettings, lucideShieldCheck, lucideSlidersHorizontal, lucideUsers,
} from '@ng-icons/lucide';
import { HlmCollapsibleImports } from '@spartan-ng/helm/collapsible';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';
import { MenuGroup, MenuItem } from '../../menu.config';

const EXACT: IsActiveMatchOptions = { paths: 'exact', queryParams: 'ignored', fragment: 'ignored', matrixParams: 'ignored' };
const SUBSET: IsActiveMatchOptions = { paths: 'subset', queryParams: 'ignored', fragment: 'ignored', matrixParams: 'ignored' };

/** Sidebar content (spartan docs: groups → menu → items, collapsible sub-menus for parents). */
@Component({
  selector: 'app-sidebar-nav',
  imports: [RouterLink, RouterLinkActive, NgIcon, HlmCollapsibleImports, HlmSidebarImports],
  providers: [
    provideIcons({
      lucideLayoutDashboard, lucideSettings, lucideUsers, lucideShieldCheck, lucideScrollText, lucideBuilding2, lucideBriefcase,
      lucideServerCog, lucideChevronRight, lucideListTree, lucideFolderTree, lucideFileText, lucideNetwork, lucideLayers, lucideTags, lucideContact, lucideReceiptText, lucideChartLine, lucideSlidersHorizontal,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-nav.html',
})
export class SidebarNav {
  private readonly router = inject(Router);

  readonly groups = input.required<MenuGroup[]>();
  readonly action = output<NonNullable<MenuItem['action']>>();

  protected readonly exact = EXACT;
  protected readonly subset = SUBSET;

  /** A parent starts expanded when one of its children is the current page. */
  protected hasActiveChild(item: MenuItem): boolean {
    return (item.children ?? []).some((c) => !!c.route && this.router.isActive(c.route, SUBSET));
  }
}
