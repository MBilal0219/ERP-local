import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { ReportPicker } from '../../../company/reports/report-picker';
import { PRICE_LISTS, PriceList, SaleRuleMode, SalesApi, SalesSettings } from '../../data-access/sales.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * /app/sales/settings — the sales rules (eas-accounts' Sales Control, without the fabric parts): what happens when an
 * invoice takes a customer over the credit limit or sells below cost, and which price list a new invoice starts on.
 * Every sales user sees them; changing them needs Settings.Manage.
 */
@Component({
  selector: 'app-sales-settings-page',
  imports: [ShortcutKey, 
    HlmButtonImports, HlmFieldImports, HlmSkeletonImports, HlmSpinnerImports, HlmToggleGroupImports, FormErrorAlert, FormSection, PageHeader, ReportPicker,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Sales rules" description="How invoices treat the credit limit and selling below cost, and the prices a new invoice starts on.">
      @if (canManage()) {
        <button appShortcut="mod+s" hlmBtn type="button" [disabled]="saving() || !value()" (click)="save()" data-testid="sales-settings-save">
          @if (saving()) {
            <hlm-spinner />
          }
          Save
        </button>
      }
    </app-page-header>
    <app-form-error-alert [message]="error()" title="Could not save the rules" />
    @if (value(); as v) {
      <app-form-section title="Rules" [cols]="1">
        <div hlmField>
          <span hlmFieldLabel id="rule-credit">Over the credit limit</span>
          <hlm-toggle-group type="single" variant="outline" aria-labelledby="rule-credit" [disabled]="!canManage()" [value]="v.creditLimit"
            (valueChange)="setMode('creditLimit', $event)">
            <button hlmToggleGroupItem type="button" value="Warn">Warn</button>
            <button hlmToggleGroupItem type="button" value="Block">Stop</button>
          </hlm-toggle-group>
          <p hlmFieldDescription>When an invoice takes the customer's balance over their credit limit.</p>
        </div>
        <div hlmField>
          <span hlmFieldLabel id="rule-cost">Below cost</span>
          <hlm-toggle-group type="single" variant="outline" aria-labelledby="rule-cost" [disabled]="!canManage()" [value]="v.belowCost"
            (valueChange)="setMode('belowCost', $event)">
            <button hlmToggleGroupItem type="button" value="Warn">Warn</button>
            <button hlmToggleGroupItem type="button" value="Block">Stop</button>
          </hlm-toggle-group>
          <p hlmFieldDescription>When a line sells for less than the stock it takes cost.</p>
        </div>
        <div hlmField>
          <span hlmFieldLabel id="rule-prices">New invoices start on</span>
          <hlm-toggle-group type="single" variant="outline" aria-labelledby="rule-prices" [disabled]="!canManage()" [value]="v.defaultPriceList"
            (valueChange)="setList($event)">
            @for (p of priceLists; track p.value) {
              <button hlmToggleGroupItem type="button" [value]="p.value">{{ p.label }}</button>
            }
          </hlm-toggle-group>
          <p hlmFieldDescription>Each invoice can still switch its price list.</p>
        </div>
        <div hlmField>
          <span hlmFieldLabel id="rule-policy">Price policy rates</span>
          <hlm-toggle-group type="single" variant="outline" aria-labelledby="rule-policy" [disabled]="!canManage()" [value]="v.policyAllowManualRate ? 'open' : 'fixed'"
            (valueChange)="setPolicy($event)">
            <button hlmToggleGroupItem type="button" value="open">Can change</button>
            <button hlmToggleGroupItem type="button" value="fixed">Fixed</button>
          </hlm-toggle-group>
          <p hlmFieldDescription>Fixed: an item in the customer's price policy sells at the policy rate only.</p>
        </div>
        <div hlmField>
          <span hlmFieldLabel id="rule-return">Returns without an invoice</span>
          <hlm-toggle-group type="single" variant="outline" aria-labelledby="rule-return" [disabled]="!canManage()" [value]="v.returnWithoutInvoice ? 'allow' : 'block'"
            (valueChange)="setReturn($event)" data-testid="rule-return">
            <button hlmToggleGroupItem type="button" value="allow">Allow</button>
            <button hlmToggleGroupItem type="button" value="block">Invoice needed</button>
          </hlm-toggle-group>
          <p hlmFieldDescription>Allow: goods can come back with no invoice, into the latest batch at its cost.</p>
        </div>
      </app-form-section>
      @if (canManage()) {
        <app-form-section title="Printing" description="The invoice report: A4, A5, B5 and 80 / 58 mm receipt, designed in Reports & print." [cols]="1">
          <app-report-picker kind="SaleInvoice" label="Invoices print with" />
        </app-form-section>
      }
    } @else {
      <hlm-skeleton class="h-64 w-full" />
    }
  `,
})
export class SalesSettingsPage {
  private readonly api = inject(SalesApi);

  protected readonly canManage = inject(PermissionService).can(Permissions.Settings.Manage);
  protected readonly priceLists = PRICE_LISTS;
  protected readonly value = signal<SalesSettings | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    liveRefresh([LiveTopics.sales], () => this.load());
    void this.load();
  }

  protected setMode(key: 'creditLimit' | 'belowCost', mode: unknown): void {
    if (mode !== 'Warn' && mode !== 'Block') return;
    this.value.update((v) => (v ? { ...v, [key]: mode as SaleRuleMode } : v));
  }

  protected setList(list: unknown): void {
    const found = PRICE_LISTS.find((p) => p.value === list)?.value as PriceList | undefined;
    if (found) this.value.update((v) => (v ? { ...v, defaultPriceList: found } : v));
  }

  protected setReturn(mode: unknown): void {
    if (mode !== 'allow' && mode !== 'block') return;
    this.value.update((v) => (v ? { ...v, returnWithoutInvoice: mode === 'allow' } : v));
  }

  protected setPolicy(mode: unknown): void {
    if (mode !== 'open' && mode !== 'fixed') return;
    this.value.update((v) => (v ? { ...v, policyAllowManualRate: mode === 'open' } : v));
  }

  protected async save(): Promise<void> {
    const body = this.value();
    if (!body || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      this.value.set(await firstValueFrom(this.api.saveSettings(body)));
      toast.success('Sales rules saved');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    try {
      this.value.set(await firstValueFrom(this.api.settings()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
