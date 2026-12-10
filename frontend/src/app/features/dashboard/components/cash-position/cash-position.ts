import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideWallet } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { formatMoney, formatWhole } from '../../../../shared/pipes/money.pipe';
import { AccountsSummary } from '../../../accounts/data-access/accounts.models';

interface Cover {
  word: string;
  /** text and arc colour */
  tone: string;
  arc: string;
  /** 0–100 of the half circle; full at twice the payables */
  fill: number;
  ratio: string;
}

/**
 * Cash position: cash and bank against what you owe. The gauge fills to twice the payables; the word says it
 * plainly (Good from 1.5×, Fair from 1×, Low below). Cash, bank and cheques in hand below it.
 */
@Component({
  selector: 'app-cash-position',
  imports: [RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmTooltipImports],
  providers: [provideIcons({ lucideArrowUpRight, lucideWallet })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideWallet" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Cash position</h3>
        <div hlmCardAction>
          <a hlmBtn variant="ghost" size="icon-sm" routerLink="/app/accounts/reports/balance-sheet" aria-label="Balance sheet">
            <ng-icon name="lucideArrowUpRight" />
          </a>
        </div>
      </div>
      <div hlmCardContent class="flex flex-1 flex-col gap-4">
        <div class="relative mx-auto w-full max-w-48" [hlmTooltip]="tip()" tabindex="0">
          <svg viewBox="0 0 200 110" class="w-full" aria-hidden="true">
            <path d="M 16 100 A 84 84 0 0 1 184 100" fill="none" class="stroke-muted" stroke-width="18" stroke-linecap="round" />
            @if (cover().fill > 0) {
              <path d="M 16 100 A 84 84 0 0 1 184 100" fill="none" [class]="cover().arc" stroke-width="18" stroke-linecap="round"
                pathLength="100" [attr.stroke-dasharray]="cover().fill + ' 100'" />
            }
          </svg>
          <div class="absolute inset-x-0 bottom-0 flex flex-col items-center">
            <span class="text-lg font-bold tracking-wide uppercase" [class]="cover().tone">{{ cover().word }}</span>
            <span class="text-muted-foreground text-xs tabular-nums">{{ cover().ratio }}</span>
          </div>
        </div>
        <dl class="flex flex-col gap-2 text-sm">
          @for (r of rows(); track r.label) {
            <div class="flex items-baseline gap-2">
              <dt>{{ r.label }}</dt>
              <span class="border-border flex-1 border-b border-dashed" aria-hidden="true"></span>
              <dd class="font-medium tabular-nums" [attr.title]="r.exact">{{ r.value }}</dd>
            </div>
          }
        </dl>
      </div>
    </section>
  `,
})
export class CashPosition {
  readonly summary = input.required<AccountsSummary>();

  private readonly liquid = computed(() => this.summary().cash + this.summary().bank);

  protected readonly cover = computed<Cover>(() => {
    const payable = this.summary().payable;
    const liquid = this.liquid();
    if (payable <= 0) {
      return liquid > 0
        ? { word: 'No dues', tone: 'text-success', arc: 'stroke-success', fill: 100, ratio: 'Nothing to pay' }
        : { word: '—', tone: 'text-muted-foreground', arc: 'stroke-muted', fill: 0, ratio: 'No cash, no dues' };
    }
    const r = Math.max(0, liquid / payable);
    const ratio = `Covers payables ${Math.trunc(r * 10) / 10}×`;
    const fill = Math.min(100, (r / 2) * 100);
    if (r >= 1.5) return { word: 'Good', tone: 'text-success', arc: 'stroke-success', fill, ratio };
    if (r >= 1) return { word: 'Fair', tone: 'text-warning', arc: 'stroke-warning', fill, ratio };
    return { word: 'Low', tone: 'text-destructive', arc: 'stroke-destructive', fill, ratio };
  });

  protected readonly tip = computed(
    () => `Cash & bank ${formatWhole(this.liquid())} · Payables ${formatWhole(this.summary().payable)}`,
  );

  protected readonly rows = computed(() => {
    const s = this.summary();
    return [
      { label: 'Cash', value: formatWhole(s.cash, '').trim(), exact: formatMoney(s.cash) },
      { label: 'Bank', value: formatWhole(s.bank, '').trim(), exact: formatMoney(s.bank) },
      { label: 'Cheques in hand', value: formatWhole(s.chequesInHand, '').trim(), exact: formatMoney(s.chequesInHand) },
    ];
  });
}
