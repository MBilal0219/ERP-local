import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ResourceState } from '../../../../shared/util/resource-state';
import { PlatformApi } from '../../data-access/platform.api';
import { ModuleSwitch } from '../../data-access/platform.models';

/** Modules of one tenant with their switches (ERP module 02 §1). The tenant's open screens follow at once. */
@Component({
  selector: 'app-tenant-modules',
  imports: [HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, FormErrorAlert, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h2 hlmCardTitle>Modules</h2>
        <p hlmCardDescription>Switching on adds what the module needs. Switching off hides it; its data is kept.</p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <div class="border-border bg-muted/40 flex flex-wrap items-center gap-3 rounded-lg border p-4">
          <div class="flex min-w-48 flex-1 flex-col gap-1">
            <span class="flex flex-wrap items-center gap-2 text-sm font-medium">
              Receives new modules
              @if (receives()) {
                <app-status-badge variant="success" text="On" />
              } @else {
                <app-status-badge variant="neutral" text="Off" />
              }
            </span>
            <span class="text-muted-foreground text-xs">
              For EAS's own testing company: every module is switched on, and each new module arrives here first.
              Client companies get a module only when you switch it on for them.
            </span>
          </div>
          <button hlmBtn size="sm" type="button" [variant]="receives() ? 'outline' : 'default'" [disabled]="busy() !== null"
            (click)="toggleReceives()">
            @if (busy() === receivesKey) {
              <hlm-spinner />
            }
            {{ receives() ? 'Stop' : 'Turn on' }}
          </button>
        </div>
        @if (modules.error(); as message) {
          <app-form-error-alert title="Could not load modules" [message]="message" />
        } @else if (modules.data(); as list) {
          <ul class="divide-border border-border divide-y rounded-lg border">
            @for (m of list; track m.code) {
              <li class="flex flex-wrap items-center gap-3 p-4">
                <div class="flex min-w-48 flex-1 flex-col gap-1">
                  <span class="flex flex-wrap items-center gap-2 text-sm font-medium">
                    {{ m.name }}
                    @if (m.isEnabled) {
                      <app-status-badge variant="success" text="On" />
                    } @else if (m.isAvailable) {
                      <app-status-badge variant="neutral" text="Off" />
                    } @else {
                      <app-status-badge variant="neutral" text="Coming soon" />
                    }
                  </span>
                  <span class="text-muted-foreground text-xs">{{ m.description }}{{ needs(m, list) }}</span>
                </div>
                @if (m.isAvailable) {
                  <button hlmBtn size="sm" type="button" [variant]="m.isEnabled ? 'outline' : 'default'" [disabled]="busy() !== null"
                    [attr.aria-label]="(m.isEnabled ? 'Switch off ' : 'Switch on ') + m.name" (click)="toggle(m)">
                    @if (busy() === m.code) {
                      <hlm-spinner />
                    }
                    {{ m.isEnabled ? 'Switch off' : 'Switch on' }}
                  </button>
                }
              </li>
            }
          </ul>
        } @else {
          <div hlmSkeleton class="h-48 w-full" aria-busy="true"></div>
        }
      </div>
    </section>
  `,
})
export class TenantModules {
  private readonly api = inject(PlatformApi);
  private readonly confirm = inject(ConfirmService);

  readonly tenantId = input.required<string>();
  readonly receivesNewModules = input(false);

  protected readonly modules = new ResourceState<ModuleSwitch[]>();
  protected readonly busy = signal<string | null>(null);
  protected readonly receives = signal(false);
  protected readonly receivesKey = '__receives_new_modules__';

  constructor() {
    effect(() => this.receives.set(this.receivesNewModules()));
    effect(() => void this.modules.load(this.api.modules(this.tenantId())));
    liveRefresh([LiveTopics.tenants], () => this.modules.refresh(this.api.modules(this.tenantId())), { when: touches(() => this.tenantId()) });
  }

  protected needs(m: ModuleSwitch, list: ModuleSwitch[]): string {
    const names = m.dependsOn.map((c) => list.find((x) => x.code === c)?.name ?? c);
    return names.length ? ` · needs ${names.join(', ')}` : '';
  }

  protected async toggleReceives(): Promise<void> {
    const next = !this.receives();
    if (next) {
      const ok = await this.confirm.ask({
        title: 'Give this tenant every module?',
        description: 'Every available module is switched on now, and each new module is switched on here automatically. Use this only for EAS’s own testing company.',
        confirmLabel: 'Turn on',
      });
      if (!ok) return;
    }
    this.busy.set(this.receivesKey);
    try {
      this.modules.data.set(await firstValueFrom(this.api.setReceivesNewModules(this.tenantId(), next)));
      this.receives.set(next);
      toast.success(next ? 'This tenant now receives every module' : 'New modules will no longer be switched on here');
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(null);
    }
  }

  protected async toggle(m: ModuleSwitch): Promise<void> {
    if (m.isEnabled) {
      const ok = await this.confirm.ask({
        title: `Switch off ${m.name}?`,
        description: 'Its menu and screens disappear for everyone in this tenant. No data is deleted.',
        confirmLabel: 'Switch off',
        destructive: true,
      });
      if (!ok) return;
    }
    this.busy.set(m.code);
    try {
      this.modules.data.set(await firstValueFrom(this.api.setModule(this.tenantId(), m.code, !m.isEnabled)));
      toast.success(`${m.name} switched ${m.isEnabled ? 'off' : 'on'}`);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(null);
    }
  }
}
