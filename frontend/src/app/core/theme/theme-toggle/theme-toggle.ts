import { afterNextRender, ChangeDetectionStrategy, Component, computed, Directive, inject, input } from '@angular/core';
import { CdkMenu, CdkMenuItem } from '@angular/cdk/menu';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideMonitor, lucideMoon, lucideSun } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { ThemeMode, ThemeService } from '../theme.service';
import { AnimateIcon } from '../../../shared/components/animated-icon/animate-icon';

/**
 * The CDK menu under spartan's dropdown focuses its first item on open, so "Light" looked chosen while the tick was on
 * "Dark". The ticked item takes the focus instead, and the arrow keys go on from there.
 */
@Directive({ selector: '[appFocusIfChecked]' })
export class FocusIfChecked {
  readonly checked = input(false, { alias: 'appFocusIfChecked' });

  constructor() {
    const item = inject(CdkMenuItem);
    const menu = inject(CdkMenu);
    afterNextRender(() => {
      if (this.checked()) menu.setActiveMenuItem(item);
    });
  }
}

/** Light / Dark / System menu. A UI utility, so it may inject ThemeService. */
@Component({
  selector: 'app-theme-toggle',
  imports: [AnimateIcon, NgIcon, HlmButtonImports, HlmDropdownMenuImports, FocusIfChecked],
  providers: [provideIcons({ lucideSun, lucideMoon, lucideMonitor })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './theme-toggle.html',
})
export class ThemeToggle {
  protected readonly theme = inject(ThemeService);
  protected readonly options: { mode: ThemeMode; label: string; icon: string }[] = [
    { mode: 'light', label: 'Light', icon: 'lucideSun' },
    { mode: 'dark', label: 'Dark', icon: 'lucideMoon' },
    { mode: 'system', label: 'System', icon: 'lucideMonitor' },
  ];
  protected readonly currentIcon = computed(() => (this.theme.isDark() ? 'lucideMoon' : 'lucideSun'));
}
