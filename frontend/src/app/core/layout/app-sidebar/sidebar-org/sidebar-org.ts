import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBriefcase, lucideCheck, lucideChevronsUpDown } from '@ng-icons/lucide';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';
import { AppLogo } from '../../../../shared/components/app-logo/app-logo';
import { TenantChoice } from '../../menu.config';

/**
 * Sidebar header (spartan "workspace switcher" pattern): the current organization with a dropdown to switch
 * when the user belongs to several; the EAS Platform brand for super admins.
 */
@Component({
  selector: 'app-sidebar-org',
  imports: [NgTemplateOutlet, RouterLink, NgIcon, AppLogo, HlmDropdownMenuImports, HlmSidebarImports],
  providers: [provideIcons({ lucideBriefcase, lucideChevronsUpDown, lucideCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-org.html',
})
export class SidebarOrg {
  readonly platform = input(false);
  readonly current = input<TenantChoice | null>(null);
  readonly options = input<TenantChoice[]>([]);
  readonly side = input<'left' | 'right'>('left');
  readonly switchTo = output<string>();

  protected readonly canSwitch = computed(() => !this.platform() && this.options().length > 1);
  protected readonly menuSide = computed(() => (this.side() === 'left' ? 'right' : 'left'));
}
