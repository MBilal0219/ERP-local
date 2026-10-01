import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { StatusBadge, StatusVariant } from '../../../../shared/components/status-badge/status-badge';
import { TenantDetails } from '../../data-access/platform.models';

/** Tenant detail cards: status, owner, limits and COUNTS only (no business records — M01 §8.6). */
@Component({
  selector: 'app-tenant-facts',
  imports: [RouterLink, HlmCardImports, AppDatePipe, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  templateUrl: './tenant-facts.html',
})
export class TenantFacts {
  readonly tenant = input.required<TenantDetails>();

  protected readonly statusVariant = computed<StatusVariant>(() =>
    this.tenant().status === 'Active' ? 'success' : this.tenant().status === 'Suspended' ? 'danger' : 'neutral');
  protected readonly ownerVariant = computed<StatusVariant>(() =>
    this.tenant().owner?.status === 'Active' ? 'success' : this.tenant().owner?.status === 'Invited' ? 'info' : 'neutral');
  protected readonly counts = computed(() => [
    { label: 'Active users', value: this.tenant().activeUsers },
    { label: 'Invited', value: this.tenant().invitedUsers },
    { label: 'Deactivated', value: this.tenant().deactivatedUsers },
    { label: 'Roles', value: this.tenant().roles },
    { label: 'Plazas', value: this.tenant().plazas ?? '—' },
    { label: 'Units', value: this.tenant().units ?? '—' },
  ]);
}
