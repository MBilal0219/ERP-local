import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBookOpenCheck, lucideBoxes, lucideLandmark, lucideRadio, lucideShieldCheck, lucideShoppingCart } from '@ng-icons/lucide';
import { AppLogo } from '../../../shared/components/app-logo/app-logo';
import { ThemeToggle } from '../../theme/theme-toggle/theme-toggle';

/** The daily problems EAS ERP answers, shown on the sign-in brand panel. */
const POINTS = [
  { icon: 'lucideShoppingCart', title: 'Buy and sell in any unit', text: 'By piece, by packet of 12, 144 or 500, or by kg — converted for you.' },
  { icon: 'lucideBoxes', title: 'Stock you can trust', text: 'Every batch tracked from purchase to sale, costed first-in first-out.' },
  { icon: 'lucideLandmark', title: 'Cash, bank and cheques', text: 'Receipts, payments and cheque status in one place, matched to each party.' },
  { icon: 'lucideBookOpenCheck', title: 'Books that always balance', text: 'Customer and vendor ledgers, trial balance and reports without re-typing.' },
  { icon: 'lucideRadio', title: 'Live for the whole team', text: 'A sale on one screen shows on every dashboard the same second.' },
];

/** M00 AuthLayout: brand panel (large screens) + centered form area. Direction-agnostic (logical classes). */
@Component({
  selector: 'app-auth-layout',
  imports: [RouterOutlet, NgIcon, AppLogo, ThemeToggle],
  providers: [provideIcons({ lucideShoppingCart, lucideBoxes, lucideLandmark, lucideBookOpenCheck, lucideRadio, lucideShieldCheck })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './auth-layout.html',
})
export class AuthLayout {
  protected readonly year = new Date().getFullYear();
  protected readonly points = POINTS;
}
