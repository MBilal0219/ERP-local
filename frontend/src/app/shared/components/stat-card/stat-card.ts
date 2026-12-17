import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideActivity, lucideArrowRight, lucideBanknote, lucideBuilding2, lucideCalendarClock, lucideCircleSlash, lucideKeyRound,
  lucideMailPlus, lucideMinus, lucideShieldCheck, lucideStore, lucideTrendingDown, lucideTrendingUp, lucideUsers,
  lucideArrowDownToLine, lucideArrowUpFromLine, lucideBoxes, lucideFileClock, lucideHandCoins, lucideShoppingCart, lucideTriangleAlert,
  lucideLandmark, lucidePiggyBank, lucideReceipt,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { AnimateIcon } from '../animated-icon/animate-icon';

/** Change against a baseline. `tone` is the meaning (a cost going up is bad), `direction` only the arrow. */
export interface StatDelta {
  text: string;
  direction: 'up' | 'down' | 'flat';
  tone: 'good' | 'bad' | 'neutral';
  /** Tooltip: what it is compared with, e.g. "1–7 Nov: PKR 120,000". */
  baseline?: string;
}

/** Dashboard KPI card (spartan dashboard "section cards" style): label, big number, delta vs a baseline, hint, optional link. */
@Component({
  selector: 'app-stat-card',
  imports: [AnimateIcon, RouterLink, NgIcon, HlmBadgeImports, HlmCardImports, HlmSkeletonImports, HlmTooltipImports],
  providers: [
    provideIcons({
      lucideUsers, lucideMailPlus, lucideShieldCheck, lucideActivity, lucideBuilding2, lucideCircleSlash,
      lucideCalendarClock, lucideArrowRight, lucideBanknote, lucideKeyRound, lucideStore, lucideTrendingUp, lucideTrendingDown,
      lucideMinus, lucideArrowDownToLine, lucideArrowUpFromLine, lucideBoxes, lucideFileClock, lucideHandCoins, lucideShoppingCart,
      lucideTriangleAlert, lucideLandmark, lucidePiggyBank, lucideReceipt,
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
  /** Exact value, shown in a tooltip when the card shows a rounded one. */
  readonly exact = input<string | null>(null);
  readonly delta = input<StatDelta | null>(null);
  /** Warm accent: the number needs attention. */
  readonly alert = input(false);

  protected readonly arrows = { up: 'lucideTrendingUp', down: 'lucideTrendingDown', flat: 'lucideMinus' } as const;
  protected readonly tones = { good: 'text-success', bad: 'text-destructive', neutral: 'text-muted-foreground' } as const;
}
