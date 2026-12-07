import { HlmItemImports } from '@spartan-ng/helm/item';
import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { AccountsApi } from '../../data-access/accounts.api';
import { FiscalPeriod, FiscalYear } from '../../data-access/accounts.models';

/** /app/accounts/fiscal-years — financial years, month locks, closing a year. */
@Component({
  selector: 'app-fiscal-years-page',
  imports: [HlmItemImports, HlmButtonImports, HlmCardImports, HlmSkeletonImports, AppDatePipe, FormErrorAlert, LivePulse, PageHeader, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Financial years" description="Lock a month when its books are checked; close a year when its accounts are final.">
      <app-live-pulse [at]="updatedAt()" />
      @if (canManage()) {
        <button hlmBtn variant="outline" type="button" [disabled]="busy()" (click)="add(true)">Add earlier year</button>
        <button hlmBtn type="button" [disabled]="busy()" (click)="add(false)">Add next year</button>
      }
    </app-page-header>
    <app-form-error-alert [message]="years.error()" title="Could not load financial years" />
    @for (y of years.data() ?? []; track y.id) {
      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle class="flex flex-wrap items-center gap-2">
            {{ y.name }}
            <app-status-badge [variant]="y.status === 'Open' ? 'success' : 'neutral'" [text]="y.status" />
          </h2>
          <p hlmCardDescription>{{ y.startDate | appDate }} – {{ y.endDate | appDate }} · {{ y.vouchers }} vouchers</p>
        </div>
        <div hlmCardContent class="flex flex-col gap-4">
          <ul class="grid gap-2 sm:grid-cols-2 lg:grid-cols-4 xl:grid-cols-6">
            @for (p of y.periods; track p.id) {
              <li hlmItem variant="outline" size="sm">
                <div hlmItemContent>
                  <div hlmItemTitle>
                    {{ monthName(p) }}
                    @if (p.status === 'Locked') {
                      <app-status-badge variant="warning" text="Locked" />
                    }
                  </div>
                </div>
                @if (canManage() && y.status === 'Open') {
                  <div hlmItemActions>
                    <button hlmBtn variant="outline" size="sm" type="button" [disabled]="busy()" (click)="lock(p)">
                      {{ p.status === 'Locked' ? 'Unlock' : 'Lock' }}
                    </button>
                  </div>
                }
              </li>
            }
          </ul>
          @if (canManage()) {
            <div>
              <button hlmBtn [variant]="y.status === 'Open' ? 'destructive' : 'outline'" size="sm" type="button" [disabled]="busy()" (click)="close(y)">
                {{ y.status === 'Open' ? 'Close year' : 'Reopen year' }}
              </button>
            </div>
          }
        </div>
      </section>
    } @empty {
      <div hlmSkeleton class="h-64 w-full" aria-busy="true"></div>
    }
  `,
})
export class FiscalYearsPage implements OnInit {
  private readonly api = inject(AccountsApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly canManage = inject(PermissionService).can(Permissions.Periods.Manage);
  protected readonly years = new ResourceState<FiscalYear[]>();
  protected readonly busy = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.fiscal], () => this.years.refresh(this.api.fiscalYears()));

  ngOnInit(): void {
    void this.years.load(this.api.fiscalYears());
  }

  protected monthName(p: FiscalPeriod): string {
    return new Intl.DateTimeFormat('en-GB', { month: 'short', year: 'numeric', timeZone: 'UTC' }).format(new Date(`${p.startDate}T00:00:00Z`));
  }

  protected add(previous: boolean): Promise<void> {
    return this.run(this.api.addFiscalYear(previous), 'Financial year added');
  }

  protected lock(p: FiscalPeriod): Promise<void> {
    const locked = p.status !== 'Locked';
    return this.run(this.api.setPeriodLocked(p.id, locked), `${this.monthName(p)} ${locked ? 'locked' : 'unlocked'}`);
  }

  protected async close(y: FiscalYear): Promise<void> {
    const closing = y.status === 'Open';
    const ok = await this.confirm.ask({
      title: closing ? `Close ${y.name}?` : `Reopen ${y.name}?`,
      description: closing ? 'Nobody can post into it until it is reopened. Profit is carried forward automatically.' : 'Its months stay locked until you unlock them.',
      confirmLabel: closing ? 'Close year' : 'Reopen',
      destructive: closing,
    });
    if (ok) await this.run(this.api.setYearClosed(y.id, closing), `${y.name} ${closing ? 'closed' : 'reopened'}`);
  }

  private async run(request: Observable<FiscalYear[]>, success: string): Promise<void> {
    this.busy.set(true);
    try {
      this.years.data.set(await firstValueFrom(request));
      toast.success(success);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
