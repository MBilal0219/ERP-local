import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronsUpDown, lucideLogOut, lucideMonitorSmartphone } from '@ng-icons/lucide';
import { HlmAvatarImports } from '@spartan-ng/helm/avatar';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';

/** Sidebar footer (spartan "nav user" pattern): avatar, name, email; dropdown with sign out. */
@Component({
  selector: 'app-sidebar-user',
  imports: [NgIcon, HlmAvatarImports, HlmDropdownMenuImports, HlmSidebarImports],
  providers: [provideIcons({ lucideChevronsUpDown, lucideLogOut, lucideMonitorSmartphone })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-user.html',
})
export class SidebarUser {
  readonly name = input.required<string>();
  readonly email = input.required<string>();
  readonly side = input<'left' | 'right'>('left');
  readonly signOut = output<boolean>();

  protected readonly menuSide = computed(() => (this.side() === 'left' ? 'right' : 'left'));
  protected readonly initials = computed(() =>
    this.name().split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('') || '?');
}
