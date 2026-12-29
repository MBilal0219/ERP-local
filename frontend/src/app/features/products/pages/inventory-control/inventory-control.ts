import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AccountsApi } from '../../../accounts/data-access/accounts.api';
import { BarcodesApi } from '../../data-access/barcodes.api';
import { InventorySettings, InventorySettingsApi } from '../../data-access/inventory-settings.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
type Flag = Exclude<keyof InventorySettings, 'nearExpiryDays'>;

interface SwitchRow {
  key: Flag;
  label: string;
  what: string;
}

const ITEM_MASTER: SwitchRow[] = [
  { key: 'variantsEnabled', label: 'Colours & sizes', what: 'Variants on the item form, each with its own barcode and stock. Off: the form hides them; items that have variants keep them.' },
  { key: 'itemImageEnabled', label: 'Item picture', what: 'A picture on the item form, its profile print and labels.' },
  { key: 'alternateBarcodeEnabled', label: 'Alternate barcodes', what: 'Manufacturer or supplier barcodes beside the item’s own. Off: the item form hides its Barcodes card.' },
];

const BATCH: SwitchRow[] = [
  { key: 'batchExpiryEnabled', label: 'Batch expiry', what: 'An expiry and manufacturing date on new batches (opening stock and purchases).' },
  { key: 'expiryRequired', label: 'Expiry required', what: 'A new batch of a batch-tracked item cannot be saved without its expiry. Other items stay optional.' },
  { key: 'autoSelectNearestExpiry', label: 'Nearest expiry first (FEFO)', what: 'Sales, production and issues take the batch that expires first, then batches without expiry. Off: oldest received first.' },
  { key: 'blockExpiredBatches', label: 'Stop expired batches', what: 'An expired batch is never issued. Off: it is issued last.' },
];

/** Switches that mean nothing while batch expiry is off. */
const NEEDS_EXPIRY: Flag[] = ['expiryRequired', 'autoSelectNearestExpiry', 'blockExpiredBatches'];

/**
 * /app/products/settings — Inventory control (eas-accounts' Inventory Company Control, our parts only): which parts the
 * item master shows and whether a new batch needs its expiry. Sales tax and auto barcodes have their own pages; their state
 * is shown here with a link. Every products user reads the switches; changing them needs Settings.Manage.
 */
@Component({
  selector: 'app-inventory-control-page',
  imports: [ShortcutKey, 
    NgTemplateOutlet, RouterLink, HlmBadgeImports, HlmButtonImports, HlmSkeletonImports, HlmSpinnerImports, HlmSwitchImports, HlmFieldImports, HlmInputImports, FormErrorAlert, FormSection, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Inventory control" description="Which parts the item form shows, and the rules for new batches. Off only hides a part: saved data stays.">
      @if (canManage()) {
        <button appShortcut="mod+s" hlmBtn type="button" [disabled]="saving() || !value()" (click)="save()" data-testid="inventory-settings-save">
          @if (saving()) {
            <hlm-spinner />
          }
          Save
        </button>
      }
    </app-page-header>
    <app-form-error-alert [message]="error()" title="Could not save inventory control" />
    @if (value(); as v) {
      <div class="grid gap-4 lg:grid-cols-2">
        <app-form-section title="Item master" description="Parts of the item form." [cols]="1">
          @for (row of itemMaster; track row.key) {
            <ng-container [ngTemplateOutlet]="switchRow" [ngTemplateOutletContext]="{ row, v, disabled: false }" />
          }
        </app-form-section>
        <div class="flex flex-col gap-4">
          <app-form-section title="Batch & expiry" description="Expiry on new batches, and the order stock goes out in." [cols]="1">
            @for (row of batch; track row.key) {
              <ng-container [ngTemplateOutlet]="switchRow" [ngTemplateOutletContext]="{ row, v, disabled: needsExpiry(row.key) && !v.batchExpiryEnabled }" />
            }
            <div hlmField>
              <label hlmFieldLabel for="inv-near-days">Near expiry (days)</label>
              <div class="max-w-28">
                <input hlmInput id="inv-near-days" type="number" min="1" max="365" class="tabular-nums" [value]="v.nearExpiryDays"
                  [readOnly]="!canManage()" (input)="setNearDays($event)" data-testid="inv-near-days" />
              </div>
              <p hlmFieldDescription>A batch expiring within these days shows as near expiry in <a routerLink="/app/stock/expiry" class="underline">Batch expiry</a>.</p>
            </div>
          </app-form-section>
          <app-form-section title="Set on their own pages" description="Shown here so the whole picture is in one place." [cols]="1">
            <div class="flex items-center justify-between gap-3">
              <div class="min-w-0">
                <div class="text-sm font-medium">Sales tax</div>
                <p class="text-muted-foreground text-sm">The Taxable switch and tax % on the item form.</p>
              </div>
              <div class="flex shrink-0 items-center gap-2">
                <span hlmBadge [variant]="taxOn() ? 'default' : 'secondary'">{{ taxOn() === null ? '—' : taxOn() ? 'On' : 'Off' }}</span>
                <a hlmBtn variant="outline" size="sm" routerLink="/app/accounts/setup/tax">Change</a>
              </div>
            </div>
            <div class="flex items-center justify-between gap-3">
              <div class="min-w-0">
                <div class="text-sm font-medium">Barcode on new items</div>
                <p class="text-muted-foreground text-sm">A new item gets its barcode by the company’s number rule.</p>
              </div>
              <div class="flex shrink-0 items-center gap-2">
                <span hlmBadge [variant]="autoBarcode() ? 'default' : 'secondary'">{{ autoBarcode() === null ? '—' : autoBarcode() ? 'On' : 'Off' }}</span>
                <a hlmBtn variant="outline" size="sm" routerLink="/app/products/barcodes">Change</a>
              </div>
            </div>
          </app-form-section>
        </div>
      </div>
    } @else {
      <hlm-skeleton class="h-64 w-full" />
    }

    <ng-template #switchRow let-row="row" let-v="v" let-disabled="disabled">
      <div class="flex items-start justify-between gap-3">
        <div class="min-w-0">
          <label class="text-sm font-medium" [for]="'inv-' + row.key">{{ row.label }}</label>
          <p class="text-muted-foreground text-sm">{{ row.what }}</p>
        </div>
        <hlm-switch class="mt-0.5 shrink-0" [inputId]="'inv-' + row.key" [checked]="v[row.key]" [disabled]="!canManage() || disabled"
          (checkedChange)="set(row.key, $event)" [attr.data-testid]="'inv-' + row.key" />
      </div>
    </ng-template>
  `,
})
export class InventoryControlPage {
  private readonly api = inject(InventorySettingsApi);
  private readonly accounts = inject(AccountsApi);
  private readonly barcodes = inject(BarcodesApi);
  private readonly permissions = inject(PermissionService);

  protected readonly canManage = this.permissions.can(Permissions.Settings.Manage);
  protected readonly itemMaster = ITEM_MASTER;
  protected readonly batch = BATCH;
  protected readonly value = signal<InventorySettings | null>(null);
  /** null = not known (no right to read it). */
  protected readonly taxOn = signal<boolean | null>(null);
  protected readonly autoBarcode = signal<boolean | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  constructor() {
    liveRefresh([LiveTopics.products, LiveTopics.accounts, LiveTopics.barcodes], () => this.load());
    void this.load();
  }

  protected set(key: Flag, on: boolean): void {
    this.value.update((v) => (v ? { ...v, [key]: on, ...(key === 'batchExpiryEnabled' && !on ? { expiryRequired: false } : {}) } : v));
  }

  protected needsExpiry(key: Flag): boolean {
    return NEEDS_EXPIRY.includes(key);
  }

  protected setNearDays(event: Event): void {
    const days = (event.target as HTMLInputElement).valueAsNumber;
    if (Number.isInteger(days)) this.value.update((v) => (v ? { ...v, nearExpiryDays: days } : v));
  }

  protected async save(): Promise<void> {
    const body = this.value();
    if (!body || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      this.value.set(await firstValueFrom(this.api.save(body)));
      toast.success('Inventory control saved');
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save inventory control', { description: problemMessage(error) });
    } finally {
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    try {
      this.value.set(await firstValueFrom(this.api.get()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
    // Shown only to who may read them.
    if (this.permissions.can(Permissions.Accounts.View)()) {
      firstValueFrom(this.accounts.tax()).then((t) => this.taxOn.set(t.enabled), () => undefined);
    }
    if (this.permissions.can(Permissions.Barcodes.View)()) {
      firstValueFrom(this.barcodes.settings()).then((s) => this.autoBarcode.set(s.autoOnCreate), () => undefined);
    }
  }
}
