import { ChangeDetectionStrategy, Component, computed, inject, OnInit, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountMapping, ChartNode } from '../../data-access/accounts.models';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/** /app/accounts/setup/mappings — which account every automatic posting uses. Each choice saves at once. */
@Component({
  selector: 'app-mappings-page',
  imports: [HlmCardImports, HlmFieldImports, HlmSkeletonImports, EntitySelect, FormErrorAlert, LivePulse, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Account mappings" description="Where sales, purchases, wages and other documents post automatically.">
      <app-live-pulse [at]="updatedAt()" />
    </app-page-header>
    <app-form-error-alert [message]="error()" title="Could not load mappings" />
    @for (group of groups(); track group.name) {
      <section hlmCard>
        <div hlmCardHeader><h2 hlmCardTitle>{{ group.name }}</h2></div>
        <div hlmCardContent class="grid gap-x-4 gap-y-3 md:grid-cols-2">
          @for (m of group.items; track m.key) {
            <div hlmField>
              <label hlmFieldLabel [for]="'map-' + m.key">{{ m.label }}</label>
              @if (canManage()) {
                <app-entity-select [inputId]="'map-' + m.key" [noun]="m.isHead ? 'group' : 'account'" [options]="m.isHead ? heads() : accounts()"
                  [value]="m.accountId" (valueChange)="save(m, $event)" />
              } @else {
                <p class="text-sm">{{ m.accountName ?? '—' }}</p>
              }
            </div>
          }
        </div>
      </section>
    } @empty {
      <div hlmSkeleton class="h-64 w-full" aria-busy="true"></div>
    }
  `,
})
export class MappingsPage implements OnInit {
  private readonly api = inject(AccountsApi);

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly error = signal<string | null>(null);
  private readonly mappings = signal<AccountMapping[]>([]);
  private readonly nodes = signal<ChartNode[]>([]);
  protected readonly groups = computed(() => {
    const names = [...new Set(this.mappings().map((m) => m.group))];
    return names.map((name) => ({ name, items: this.mappings().filter((m) => m.group === name) }));
  });
  protected readonly heads = computed(() => this.nodes().filter((n) => !n.isPostable && n.isActive && n.level >= 3).map(option));
  protected readonly accounts = computed(() => this.nodes().filter((n) => n.isPostable && n.isActive && !n.partyId).map(option));
  protected readonly updatedAt = liveRefresh([LiveTopics.accounts], () => this.load());

  ngOnInit(): void {
    void this.load();
  }

  protected async save(mapping: AccountMapping, accountId: string | null): Promise<void> {
    if (!accountId || accountId === mapping.accountId) return;
    try {
      this.mappings.set(await firstValueFrom(this.api.setMapping(mapping.key, accountId)));
      toast.success(`${mapping.label} saved`);
    } catch (error) {
      toastError(error);
      this.mappings.update((list) => list.map((m) => ({ ...m })));   // put the old choice back
      void this.load();
    }
  }

  private async load(): Promise<void> {
    try {
      const [mappings, nodes] = await Promise.all([firstValueFrom(this.api.mappings()), firstValueFrom(this.api.chart())]);
      this.mappings.set(mappings);
      this.nodes.set(nodes);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

const option = (n: ChartNode): EntityOption => ({ id: n.id, label: n.name, hint: n.code });
