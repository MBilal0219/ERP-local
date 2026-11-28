import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBuilding2, lucideShieldCheck } from '@ng-icons/lucide';
import { ThemeToggle } from '../../theme/theme-toggle/theme-toggle';

/** M00 AuthLayout: teal brand panel (large screens) + centered form area. Direction-agnostic (logical classes). */
@Component({
  selector: 'app-auth-layout',
  imports: [RouterOutlet, NgIcon, ThemeToggle],
  providers: [provideIcons({ lucideBuilding2, lucideShieldCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './auth-layout.html',
})
export class AuthLayout {
  protected readonly year = new Date().getFullYear();
}
