import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../../core/http/problem';
import { liveRefresh, touches } from '../../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../../core/live/live.models';
import { FormErrorAlert } from '../../../../../shared/components/form-error-alert/form-error-alert';
import { Branch, BranchesApi, UserBranches } from '../../data-access/branches.api';
import { BranchChecklist } from '../branch-checklist/branch-checklist';

/** Card on the user page: which branches this person works in. Saves on its own; live changes reload it unless edited. */
@Component({
  selector: 'app-user-branches-card',
  imports: [HlmButtonImports, HlmCardImports, HlmSkeletonImports, HlmSpinnerImports, BranchChecklist, FormErrorAlert],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard>
      <div hlmCardHeader>
        <h2 hlmCardTitle>Branches</h2>
        <p hlmCardDescription>Only records of these branches are visible to this person.</p>
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" title="Could not save branches" />
        @if (state(); as s) {
          @if (s.allBranches) {
            <p class="text-muted-foreground text-sm">This person may work in every branch. Tick branches to choose where they start.</p>
          }
          <app-branch-checklist [branches]="branches()" [selected]="selected()" [defaultId]="defaultId()"
            (selectedChange)="selected.set($event)" (defaultIdChange)="defaultId.set($event)" />
          <div>
            <button hlmBtn variant="outline" type="button" [disabled]="pending() || !dirty()" (click)="save()">
              @if (pending()) {
                <hlm-spinner />
              }
              Save branches
            </button>
          </div>
        } @else {
          <div hlmSkeleton class="h-24 w-full" aria-busy="true"></div>
        }
      </div>
    </section>
  `,
})
export class UserBranchesCard {
  private readonly api = inject(BranchesApi);

  readonly userId = input.required<string>();

  protected readonly branches = signal<Branch[]>([]);
  protected readonly state = signal<UserBranches | null>(null);
  protected readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly defaultId = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly dirty = computed(() => {
    const s = this.state();
    if (!s) return false;
    const now = this.selected();
    return now.size !== s.branchIds.length || s.branchIds.some((id) => !now.has(id)) || (now.size > 0 && this.defaultId() !== s.defaultBranchId);
  });

  constructor() {
    effect(() => void this.load(this.userId()));
    liveRefresh([LiveTopics.users, LiveTopics.branches], () => (this.dirty() ? undefined : this.load(this.userId())), {
      when: (e) => e.topic === LiveTopics.branches || touches(this.userId)(e),
    });
  }

  protected async save(): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      this.apply(await firstValueFrom(this.api.setUserBranches(this.userId(), [...this.selected()], this.defaultId())));
      toast.success('Branches saved');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  private async load(userId: string): Promise<void> {
    try {
      const [branches, mine] = await Promise.all([firstValueFrom(this.api.branches()), firstValueFrom(this.api.userBranches(userId))]);
      this.branches.set(branches);
      this.apply(mine);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private apply(state: UserBranches): void {
    this.state.set(state);
    this.selected.set(new Set(state.branchIds));
    this.defaultId.set(state.defaultBranchId);
  }
}
