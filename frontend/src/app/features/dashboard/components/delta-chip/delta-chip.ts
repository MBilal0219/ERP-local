import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDown, lucideArrowUp, lucideMinus } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { StatDelta } from '../../../../shared/components/stat-card/stat-card';

const TONE: Record<StatDelta['tone'], string> = {
  good: 'bg-success-soft text-success',
  bad: 'bg-destructive-soft text-destructive',
  neutral: 'bg-foreground text-background',
};

/** Small pill beside a headline number: arrow + change, coloured by meaning; the baseline is in the tooltip. */
@Component({
  selector: 'app-delta-chip',
  imports: [NgIcon, HlmBadgeImports, HlmTooltipImports],
  providers: [provideIcons({ lucideArrowUp, lucideArrowDown, lucideMinus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (delta(); as d) {
      <span hlmBadge [class]="tone()" class="tabular-nums" [hlmTooltip]="d.baseline ?? ''" tabindex="0">
        <ng-icon [name]="icon()" />{{ d.text }}
      </span>
    }
  `,
})
export class DeltaChip {
  readonly delta = input<StatDelta | null>(null);

  protected readonly tone = computed(() => TONE[this.delta()?.tone ?? 'neutral']);
  protected readonly icon = computed(() => {
    const d = this.delta()?.direction;
    return d === 'up' ? 'lucideArrowUp' : d === 'down' ? 'lucideArrowDown' : 'lucideMinus';
  });
}
