import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideActivity, lucideArrowRight, lucideBanknote, lucideBuilding2, lucideCalendarClock, lucideCircleSlash, lucideKeyRound,
  lucideMailPlus, lucideShieldCheck, lucideStore, lucideUsers,
} from '@ng-icons/lucide';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

/** Dashboard KPI card (spartan dashboard "section cards" style): label, big number, hint, optional link. */
@Component({
  selector: 'app-stat-card',
  imports: [RouterLink, NgIcon, HlmCardImports, HlmSkeletonImports],
  providers: [
    provideIcons({
      lucideUsers, lucideMailPlus, lucideShieldCheck, lucideActivity, lucideBuilding2, lucideCircleSlash,
      lucideCalendarClock, lucideArrowRight, lucideBanknote, lucideKeyRound, lucideStore,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './stat-card.html',
})
export class StatCard {
  readonly label = input.required<string>();
  readonly value = input<number | string | null>(null);
  readonly icon = input('lucideActivity');
  readonly hint = input<string | null>(null);
  readonly link = input<string | null>(null);
  readonly loading = input(false);
}
