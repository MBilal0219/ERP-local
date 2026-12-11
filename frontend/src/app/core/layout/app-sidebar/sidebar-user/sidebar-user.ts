import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronsUpDown, lucideLogOut, lucideMonitorSmartphone, lucideUserCog } from '@ng-icons/lucide';
import { HlmAvatarImports } from '@spartan-ng/helm/avatar';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmSidebarImports } from '@spartan-ng/helm/sidebar';
import { AuthStore } from '../../../auth/data-access/auth.store';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

/** Sidebar footer (spartan "nav user" pattern): avatar, name, email; dropdown with My account and sign out. */
@Component({
  selector: 'app-sidebar-user',
  imports: [AnimateIcon, NgIcon, HlmAvatarImports, HlmDropdownMenuImports, HlmSidebarImports],
  providers: [provideIcons({ lucideChevronsUpDown, lucideLogOut, lucideMonitorSmartphone, lucideUserCog })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sidebar-user.html',
})
export class SidebarUser {
  readonly name = input.required<string>();
  readonly email = input.required<string>();
  readonly side = input<'left' | 'right'>('left');
  readonly signOut = output<boolean>();

  private readonly router = inject(Router);
  private readonly isPlatform = inject(AuthStore).isPlatform;

  protected readonly menuSide = computed(() => (this.side() === 'left' ? 'right' : 'left'));
  protected readonly initials = computed(() =>
    this.name().split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('') || '?');

  protected openSessions(): void {
    void this.router.navigate([this.isPlatform() ? '/platform/account/sessions' : '/app/account/sessions']);
  }
}
