import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleAlert, lucideCircleCheck, lucideCircleDot, lucideCircleMinus, lucideInfo } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';

export type StatusVariant = 'success' | 'warning' | 'danger' | 'info' | 'neutral';

const ICONS: Record<StatusVariant, string> = {
  success: 'lucideCircleCheck',
  warning: 'lucideCircleDot',
  danger: 'lucideCircleAlert',
  info: 'lucideInfo',
  neutral: 'lucideCircleMinus',
};

// Semantic tokens only (M00 §2): meaning is carried by icon + text + color, never color alone.
const CLASSES: Record<StatusVariant, string> = {
  success: 'bg-success/10 text-success border-success/20',
  warning: 'bg-warning/10 text-warning border-warning/20',
  danger: 'bg-destructive/10 text-destructive border-destructive/20',
  info: 'bg-info/10 text-info border-info/20',
  neutral: 'bg-muted text-muted-foreground border-border',
};

@Component({
  selector: 'app-status-badge',
  imports: [NgIcon, HlmBadgeImports],
  providers: [provideIcons({ lucideCircleCheck, lucideCircleDot, lucideCircleAlert, lucideInfo, lucideCircleMinus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span hlmBadge variant="outline" [class]="classes()"><ng-icon [name]="icon()" />{{ text() }}</span>`,
})
export class StatusBadge {
  readonly variant = input<StatusVariant>('neutral');
  readonly text = input.required<string>();

  protected readonly icon = computed(() => ICONS[this.variant()]);
  protected readonly classes = computed(() => CLASSES[this.variant()]);
}
