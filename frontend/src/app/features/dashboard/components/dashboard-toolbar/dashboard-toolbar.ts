import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { SelectImports } from '../../../../shared/components/select/select';
import { BranchSwitcher } from '../../../../core/layout/branch-switcher/branch-switcher';
import { today } from '../../../accounts/util/accounts.util';
import { DashboardStore } from '../../data-access/dashboard.store';
import { PERIOD_PRESETS, PeriodPreset, presetPeriod } from '../../util/dashboard.util';

/**
 * The dashboard's filters, each shown only when it can change something for this user:
 * period (always) · branch (the top-bar switcher, only with several branches) · store (stock users with several stores).
 */
@Component({
  selector: 'app-dashboard-toolbar',
  imports: [HlmButtonImports, AppDatePicker, BranchSwitcher, SelectImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-wrap items-center gap-2' },
  template: `
    <!-- Same height as the select beside it (h-9): the pills fill the bar. -->
    <div class="bg-card flex h-9 items-center gap-1 rounded-full border p-[3px]" role="group" aria-label="Period">
      @for (p of presets; track p.value) {
        <button hlmBtn size="sm" type="button" class="h-full" [variant]="store.period().preset === p.value ? 'default' : 'ghost'"
          [attr.aria-pressed]="store.period().preset === p.value" (click)="pick(p.value)">{{ p.label }}</button>
      }
      <button hlmBtn size="sm" type="button" class="h-full" [variant]="store.period().preset === 'custom' ? 'default' : 'ghost'"
        [attr.aria-pressed]="store.period().preset === 'custom'" (click)="pick('custom')">Dates</button>
    </div>
    @if (store.period().preset === 'custom') {
      <app-date-picker inputId="dash-from" class="w-36" [value]="store.period().from" [max]="store.period().to" aria-label="From"
        (valueChange)="store.setPeriod({ preset: 'custom', from: $event, to: store.period().to })" />
      <app-date-picker inputId="dash-to" class="w-36" [value]="store.period().to" [min]="store.period().from" aria-label="To"
        (valueChange)="store.setPeriod({ preset: 'custom', from: store.period().from, to: $event })" />
    }
    <app-branch-switcher />
    @if (showStores()) {
      <app-select class="w-48" selectId="dash-store" [value]="store.storeId() ?? ''" (valueChange)="store.storeId.set($event || null)">
        <app-option value="">All stores</app-option>
        @for (s of store.stores(); track s.id) {
          <app-option [value]="s.id">{{ multiBranch() ? s.name + ' · ' + s.branchName : s.name }}</app-option>
        }
      </app-select>
    }
  `,
})
export class DashboardToolbar {
  protected readonly store = inject(DashboardStore);
  protected readonly presets = PERIOD_PRESETS;
  protected readonly showStores = computed(() => this.store.canStock() && this.store.stores().length > 1);
  protected readonly multiBranch = computed(() => new Set(this.store.stores().map((s) => s.branchId)).size > 1);

  protected pick(preset: PeriodPreset): void {
    if (preset === 'custom') {
      this.store.period.update((p) => ({ ...p, preset: 'custom' }));
      return;
    }
    this.store.setPeriod(presetPeriod(preset, today()));
  }
}
