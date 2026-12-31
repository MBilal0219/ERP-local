import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown, lucideHistory, lucideLink } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { firstValueFrom } from 'rxjs';
import { PermissionService } from '../../../core/permissions/permission.service';
import { Permissions } from '../../../core/permissions/permissions';
import { SettingsApi } from '../../../features/settings/data-access/settings.api';
import { AuditRow } from '../../../features/settings/data-access/settings.models';
import { AppDatePipe } from '../../pipes/app-date.pipe';
import { DocFact, DocFacts } from './doc-facts';

const WORDS: Record<string, string> = { saved: 'Saved', posted: 'Posted', cancelled: 'Cancelled', deleted: 'Deleted', unposted: 'Unposted',
  reweighed: 'Re-weighed', closed: 'Closed or reopened', issued: 'Material issued', completed: 'Completed', planned: 'Planned', reversed: 'Reversed' };

/**
 * "Related information" of a document: who made it and when, the last change, its linked documents (projected) and,
 * for users who may read the audit log, its full history. Pass `version` (e.g. the status) so a change re-reads the history.
 */
@Component({
  selector: 'app-doc-related',
  imports: [NgIcon, HlmButtonImports, HlmCardImports, AppDatePipe, DocFacts, DocFact],
  providers: [provideIcons({ lucideLink, lucideHistory, lucideChevronDown })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard data-testid="doc-related">
      <div hlmCardHeader class="flex flex-wrap items-center justify-between gap-2">
        <h2 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideLink" class="text-muted-foreground" aria-hidden="true" />Related information</h2>
        @if (history().length > 1) {
          <button hlmBtn variant="outline" size="sm" type="button" (click)="showHistory.set(!showHistory())" [attr.aria-expanded]="showHistory()"
            data-testid="doc-history-toggle">
            <ng-icon name="lucideHistory" />{{ showHistory() ? 'Hide history' : 'View history' }}
            <ng-icon name="lucideChevronDown" class="transition-transform" [class.rotate-180]="showHistory()" />
          </button>
        }
      </div>
      <div hlmCardContent class="flex flex-col gap-4">
        <dl appFacts>
          <div appFact label="Created on" icon="lucideCalendarClock">{{ (first()?.at ?? createdAt()) | appDate: true }}</div>
          @if (first()?.userName; as who) {
            <div appFact label="Created by" icon="lucideUser">{{ who }}</div>
          }
          @if (last(); as l) {
            <div appFact [label]="word(l.action) + ' on'" icon="lucideCalendarClock">{{ l.at | appDate: true }}</div>
            @if (l.userName) {
              <div appFact [label]="word(l.action) + ' by'" icon="lucideUser">{{ l.userName }}</div>
            }
          }
        </dl>
        <div class="flex flex-wrap gap-x-6 gap-y-2 text-sm empty:hidden"><ng-content /></div>
        @if (showHistory()) {
          <h3 class="text-muted-foreground border-t pt-4 text-xs font-medium uppercase tracking-wide">History</h3>
          <ol class="border-border ms-1 flex flex-col gap-3 border-s ps-4" data-testid="doc-history">
            @for (h of history(); track h.id; let i = $index) {
              <li class="relative flex flex-wrap items-baseline gap-x-3 text-sm">
                <span class="bg-primary absolute -start-[1.3rem] top-1.5 size-2 rounded-full" aria-hidden="true"></span>
                <span class="font-medium">{{ i === 0 && complete() ? 'Created' : word(h.action) }}</span>
                <span class="text-muted-foreground bidi-ltr">{{ h.at | appDate: true }}</span>
                <span class="text-muted-foreground">{{ h.userName ?? h.userEmail ?? 'System' }}</span>
              </li>
            }
          </ol>
        }
      </div>
    </section>
  `,
})
export class DocRelated {
  private readonly api = inject(SettingsApi);
  private readonly canAudit = inject(PermissionService).can(Permissions.Audit.View);

  readonly entityId = input.required<string>();
  readonly createdAt = input.required<string>();
  readonly version = input<unknown>(null);

  /** Oldest first. */
  protected readonly history = signal<AuditRow[]>([]);
  protected readonly showHistory = signal(false);
  /** False when the document has more entries than the 50 loaded: the oldest shown is then not its creation. */
  protected readonly complete = signal(true);
  protected readonly first = computed(() => (this.complete() ? (this.history()[0] ?? null) : null));
  protected readonly last = computed(() => (this.history().length > 1 ? this.history().at(-1)! : null));

  constructor() {
    effect(() => {
      const id = this.entityId();
      this.version();
      if (!this.canAudit()) return;
      untracked(() => void this.load(id));
    });
  }

  protected word(action: string): string {
    const verb = action.split('.').at(-1) ?? action;
    return WORDS[verb] ?? verb.charAt(0).toUpperCase() + verb.slice(1);
  }

  private async load(id: string): Promise<void> {
    // shortcut: AuditLogs has no EntityId index, so this scans the tenant's log; add (TenantId, EntityId) when the log passes ~1M rows.
    const page = await firstValueFrom(this.api.audit({ entityId: id, page: 1, pageSize: 50 })).catch(() => null);
    if (!page || id !== this.entityId()) return;
    this.complete.set(page.total <= page.items.length);
    this.history.set([...page.items].reverse());
  }
}
