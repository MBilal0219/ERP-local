import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { SettingsApi } from '../../data-access/settings.api';
import { AccessModule, UserAccess } from '../../data-access/settings.models';
import { AccessOverrides, AccessTree } from '../access-tree/access-tree';

/**
 * Card on the user page (ERP module 02b): allow or block single pages and actions for this one person on top of their
 * roles. Saves on its own; the person's menu and buttons change at once. Live changes reload it unless edited.
 */
@Component({
  selector: 'app-user-access-card',
  imports: [HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, AccessTree, FormErrorAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h2 hlmCardTitle>Access for this person</h2>
        <p hlmCardDescription>
          Their roles decide most of it. Allow or block a page or an action here when this person needs more or less than
          the role. Block always wins.
        </p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" title="Could not save access" />
        @if (state(); as s) {
          <p class="text-sm" data-testid="access-summary">{{ summary() }}</p>
          <app-access-tree mode="user" [modules]="catalog()" [readonly]="!canManage()"
            [fromRoles]="fromRoles()" [grant]="grant()" [deny]="deny()" (overridesChange)="change($event)" />
          @if (canManage()) {
            <div class="flex flex-wrap gap-2">
              <button hlmBtn type="button" [disabled]="pending() || !dirty()" (click)="save()">
                @if (pending()) {
                  <hlm-spinner />
                }
                Save access
              </button>
              <button hlmBtn variant="outline" type="button" [disabled]="pending() || (grant().size === 0 && deny().size === 0)"
                (click)="change({ grant: empty, deny: empty })">
                Reset to role
              </button>
              @if (dirty()) {
                <button hlmBtn variant="ghost" type="button" (click)="apply(s)">Undo changes</button>
              }
            </div>
          }
        } @else {
          <div hlmSkeleton class="h-40 w-full" aria-busy="true" aria-label="Loading access"></div>
        }
      </div>
    </section>
  `,
})
export class UserAccessCard {
  private readonly api = inject(SettingsApi);

  readonly userId = input.required<string>();

  protected readonly canManage = inject(PermissionService).can(Permissions.Roles.Manage);
  protected readonly empty: ReadonlySet<string> = new Set();
  protected readonly catalog = signal<AccessModule[]>([]);
  protected readonly state = signal<UserAccess | null>(null);
  protected readonly fromRoles = computed(() => new Set(this.state()?.fromRoles ?? []));
  protected readonly grant = signal<ReadonlySet<string>>(new Set());
  protected readonly deny = signal<ReadonlySet<string>>(new Set());
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly dirty = computed(() => {
    const s = this.state();
    return !!s && (!same(this.grant(), s.grant) || !same(this.deny(), s.deny));
  });

  protected readonly summary = computed(() => {
    const g = this.grant().size, d = this.deny().size;
    if (!g && !d) return 'Same as their roles.';
    const parts = [g ? `${g} allowed beyond the role` : '', d ? `${d} blocked` : ''].filter(Boolean);
    return parts.join(' · ') + (this.dirty() ? ' (not saved yet)' : '');
  });

  constructor() {
    effect(() => void this.load(this.userId()));
    liveRefresh([LiveTopics.users, LiveTopics.roles, LiveTopics.permissions], () => (this.dirty() ? undefined : this.load(this.userId())), {
      when: (e) => e.topic !== LiveTopics.users || touches(this.userId)(e),
    });
  }

  protected change(next: AccessOverrides): void {
    this.grant.set(next.grant);
    this.deny.set(next.deny);
  }

  protected async save(): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      this.apply(await firstValueFrom(this.api.setUserAccess(this.userId(), [...this.grant()], [...this.deny()])));
      toast.success('Access saved. It applies at once.');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected apply(state: UserAccess): void {
    this.state.set(state);
    this.grant.set(new Set(state.grant));
    this.deny.set(new Set(state.deny));
  }

  private async load(userId: string): Promise<void> {
    try {
      const [catalog, access] = await Promise.all([firstValueFrom(this.api.accessCatalog()), firstValueFrom(this.api.userAccess(userId))]);
      this.catalog.set(catalog);
      this.apply(access);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

const same = (a: ReadonlySet<string>, b: string[]) => a.size === b.length && b.every((x) => a.has(x));
