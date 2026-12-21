import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { TaxRate, TaxSettings } from '../../data-access/accounts.models';
import { today } from '../../util/accounts.util';

/** /app/accounts/setup/tax — sales tax on or off, and its rate by date. A rate is never edited; a change is a new rate from a date. */
@Component({
  selector: 'app-tax-page',
  imports: [AppDatePicker, AppDatePipe, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmItemImports, HlmSkeletonImports,
    HlmSwitchImports, HlmTableImports, FormErrorAlert, LivePulse, PageHeader, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Sales tax" description="Each sale and purchase keeps the rate of its own date, so old bills never change.">
      <app-live-pulse [at]="updatedAt()" />
    </app-page-header>
    <app-form-error-alert [message]="tax.error()" title="Could not load sales tax" />
    @if (tax.data(); as t) {
      <section hlmCard>
        <div hlmCardContent>
          <div hlmItem variant="outline">
            <div hlmItemContent>
              <div hlmItemTitle id="tax-on">Charge sales tax</div>
              <p hlmItemDescription>
                @if (t.enabled) {
                  Today's rate: {{ t.currentPercent ?? 0 }}%. A product's own Tax % wins over it; 0 there means exempt.
                } @else {
                  Off: new sales and purchases carry no tax.
                }
              </p>
            </div>
            <div hlmItemActions>
              <hlm-switch aria-labelledby="tax-on" [checked]="t.enabled" [disabled]="!canManage() || busy()" (checkedChange)="setEnabled($event)" />
            </div>
          </div>
        </div>
      </section>

      @if (canManage()) {
        <section hlmCard>
          <div hlmCardHeader>
            <h2 hlmCardTitle>New rate</h2>
            <p hlmCardDescription>Starts on its date; bills dated before it keep the older rate.</p>
          </div>
          <form hlmCardContent class="grid items-end gap-4 md:grid-cols-[10rem_12rem_1fr_auto]" (submit)="$event.preventDefault(); add()">
            <div hlmField [attr.data-invalid]="(tried() && !validPercent()) || null">
              <label hlmFieldLabel for="tax-percent">Rate %</label>
              <input hlmInput id="tax-percent" type="number" min="0" max="100" step="0.01" inputmode="decimal" [value]="percent()"
                (input)="percent.set($any($event.target).value)" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="tax-from">Starts on</label>
              <app-date-picker inputId="tax-from" [value]="from()" (valueChange)="from.set($event)" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="tax-notes">Notes</label>
              <input hlmInput id="tax-notes" maxlength="300" autocomplete="off" placeholder="e.g. Finance Act 2026" [value]="notes()"
                (input)="notes.set($any($event.target).value)" />
            </div>
            <button hlmBtn type="submit" [disabled]="busy()">Add rate</button>
          </form>
        </section>
      }

      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>Rate history</h2></div>
        <div hlmCardContent>
          <div hlmTableContainer>
            <table hlmTable>
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh>Starts on</th>
                  <th hlmTh class="text-right">Rate</th>
                  <th hlmTh>Notes</th>
                  <th hlmTh>Added</th>
                  @if (canManage()) { <th hlmTh><span class="sr-only">Actions</span></th> }
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (r of t.rates; track r.id) {
                  <tr hlmTr>
                    <td hlmTd>
                      {{ r.effectiveFrom | appDate }}
                      @if (t.enabled && r === current(t)) {
                        <app-status-badge variant="success" text="Current" />
                      }
                    </td>
                    <td hlmTd class="text-right tabular-nums">{{ r.percent }}%</td>
                    <td hlmTd>{{ r.notes ?? '—' }}</td>
                    <td hlmTd>{{ r.createdAt | appDate }}</td>
                    @if (canManage()) {
                      <td hlmTd class="text-right">
                        <button hlmBtn variant="ghost" size="sm" type="button" [disabled]="busy()" (click)="remove(r)">Delete</button>
                      </td>
                    }
                  </tr>
                } @empty {
                  <tr hlmTr><td hlmTd colspan="5" class="text-muted-foreground">No rate yet.</td></tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      </section>
    } @else if (!tax.error()) {
      <div hlmSkeleton class="h-64 w-full" aria-busy="true"></div>
    }
  `,
})
export class TaxPage implements OnInit {
  private readonly api = inject(AccountsApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly tax = new ResourceState<TaxSettings>();
  protected readonly busy = signal(false);
  protected readonly tried = signal(false);
  protected readonly percent = signal('');
  protected readonly from = signal(today());
  protected readonly notes = signal('');
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts], () => this.tax.refresh(this.api.tax()));

  ngOnInit(): void {
    void this.tax.load(this.api.tax());
  }

  /** The rate in force today: the newest one that has started. */
  protected current(t: TaxSettings): TaxRate | undefined {
    const now = today();
    return t.rates.find((r) => r.effectiveFrom <= now);
  }

  protected validPercent(): boolean {
    const v = this.percent();
    return v !== '' && +v >= 0 && +v <= 100;
  }

  protected setEnabled(enabled: boolean): Promise<boolean> {
    return this.run(this.api.setTaxEnabled(enabled), enabled ? 'Sales tax turned on' : 'Sales tax turned off');
  }

  protected async add(): Promise<void> {
    this.tried.set(true);
    if (!this.validPercent() || !this.from()) return;
    const ok = await this.run(
      this.api.addTaxRate({ percent: +this.percent(), effectiveFrom: this.from(), notes: this.notes().trim() || null }),
      `${+this.percent()}% rate added`,
    );
    if (ok) {
      this.tried.set(false);
      this.percent.set('');
      this.notes.set('');
    }
  }

  protected async remove(r: TaxRate): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Delete the ${r.percent}% rate?`,
      description: 'Bills already saved keep the rate they copied; only new bills use the rate list.',
      confirmLabel: 'Delete',
      destructive: true,
    });
    if (ok) await this.run(this.api.deleteTaxRate(r.id), `${r.percent}% rate deleted`);
  }

  private async run(request: Observable<TaxSettings>, success: string): Promise<boolean> {
    this.busy.set(true);
    try {
      this.tax.data.set(await firstValueFrom(request));
      toast.success(success);
      return true;
    } catch (error) {
      toastError(error);
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
