import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { downloadCsv, printTable } from '../../../../shared/util/export';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountControl, AccountRole, AuditCheck, ChangeHistoryItem, ChartNode, StructureSummary } from '../../data-access/accounts.models';
import { chartPaths, formatSide, NEXT_ROLE, ROLE_LABELS, typeLabel, visibleRows } from '../../util/accounts.util';

type Tab = 'structure' | 'hierarchy' | 'history' | 'postings';

/**
 * /app/accounts/control/designer?tab=…&node=… — the Account Structure Designer: the tree by level with a detail pane
 * and "add the next level here", the hierarchy and posting account audits, and the change history of the chart.
 */
@Component({
  selector: 'app-structure-designer-page',
  imports: [DatePipe, RouterLink, HlmButtonImports, HlmCardImports, HlmInputImports, HlmSkeletonImports, HlmTableImports, FormErrorAlert, PageHeader, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './structure-designer.html',
})
export class StructureDesignerPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly tab = input<string | undefined>(undefined);
  readonly node = input<string | undefined>(undefined);

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly roleLabels = ROLE_LABELS;
  protected readonly typeLabel = typeLabel;
  protected readonly formatSide = formatSide;
  protected readonly tabs: { id: Tab; label: string }[] = [
    { id: 'structure', label: 'Structure' },
    { id: 'hierarchy', label: 'Hierarchy audit' },
    { id: 'history', label: 'Change history' },
    { id: 'postings', label: 'Posting account audit' },
  ];
  protected readonly current = computed<Tab>(() => (this.tabs.some((t) => t.id === this.tab()) ? (this.tab() as Tab) : 'structure'));

  protected readonly control = signal<AccountControl | null>(null);
  protected readonly summary = signal<StructureSummary | null>(null);
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly hierarchy = signal<AuditCheck[] | null>(null);
  protected readonly postings = signal<AuditCheck[] | null>(null);
  protected readonly history = signal<ChangeHistoryItem[] | null>(null);
  protected readonly error = signal<string | null>(null);

  // Structure tab
  protected readonly search = signal('');
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());
  protected readonly selectedId = signal<string | null>(null);
  private readonly paths = computed(() => chartPaths(this.nodes() ?? []));
  /** Accounts below each group, for the counts in the tree. */
  private readonly accountCounts = computed(() => {
    const nodes = this.nodes() ?? [];
    const byId = new Map(nodes.map((n) => [n.id, n]));
    const counts = new Map<string, number>();
    for (const n of nodes.filter((x) => x.isPostable))
      for (let p = n.parentId; p; p = byId.get(p)?.parentId ?? null) counts.set(p, (counts.get(p) ?? 0) + 1);
    return counts;
  });
  /** The tree shows groups; accounts are counted (and listed in the detail pane). */
  protected readonly rows = computed(() => {
    const groups = (this.nodes() ?? []).filter((n) => !n.isPostable);
    return visibleRows(groups, this.expanded(), this.search(), true);
  });
  protected readonly selected = computed(() => (this.nodes() ?? []).find((n) => n.id === this.selectedId()) ?? null);
  protected readonly selectedPath = computed(() => {
    const s = this.selected();
    return s ? [this.paths().get(s.id), s.name].filter(Boolean).join(' › ') : '';
  });
  protected readonly children = computed(() => (this.nodes() ?? []).filter((n) => n.parentId === this.selectedId()));
  protected readonly linkedAccounts = computed(() => {
    const id = this.selectedId();
    return id ? this.accountCounts().get(id) ?? 0 : 0;
  });
  /** What can be added under the selected node, by level and Account Control. */
  protected readonly nextRoles = computed<AccountRole[]>(() => {
    const s = this.selected();
    const c = this.control();
    if (!s || !c) return [];
    return NEXT_ROLE[s.role].filter((r) => (r !== 'MainGroup' || c.useMainGroup) && (r !== 'Group' || c.useGroup || !c.isActive) && (r !== 'Account' || s.level >= 3));
  });

  protected readonly issues = computed(() => (this.summary()?.hierarchyIssues ?? 0) + (this.summary()?.postingIssues ?? 0));

  constructor() {
    void this.load();
    effect(() => {
      const id = this.node();
      if (id) untracked(() => this.select(id));
    });
    effect(() => {
      const tab = this.current();
      untracked(() => void this.loadTab(tab));
    });
  }

  protected go(tab: Tab, node?: string): void {
    void this.router.navigate([], { queryParams: { tab, node: node ?? null }, replaceUrl: true });
  }

  protected accounts(id: string): number {
    return this.accountCounts().get(id) ?? 0;
  }

  protected toggle(id: string): void {
    this.expanded.update((set) => {
      const next = new Set(set);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  }

  protected expandAll(open: boolean): void {
    this.expanded.set(open ? new Set((this.nodes() ?? []).filter((n) => !n.isPostable).map((n) => n.id)) : new Set());
  }

  /** Selects a node and opens the branches above it. */
  protected select(id: string): void {
    this.selectedId.set(id);
    const byId = new Map((this.nodes() ?? []).map((n) => [n.id, n]));
    this.expanded.update((set) => {
      const next = new Set(set);
      for (let p = byId.get(id)?.parentId; p; p = byId.get(p)?.parentId) next.add(p);
      return next;
    });
  }

  protected addLink(role: AccountRole): { path: string[]; query: Record<string, string> } {
    const parent = this.selectedId()!;
    return role === 'Account'
      ? { path: ['/app/accounts/sub-accounts/new'], query: { head: parent } }
      : { path: ['/app/accounts/control/levels/new'], query: { role, parent } };
  }

  protected editLink(n: ChartNode): string[] {
    return n.isPostable ? ['/app/accounts/chart', n.id] : ['/app/accounts/control/levels', n.id];
  }

  protected entityName(id: string | null): string {
    return (this.nodes() ?? []).find((n) => n.id === id)?.name ?? (id ? 'Removed account' : '—');
  }

  protected changes(json: string | null): string {
    if (!json) return '';
    try {
      return JSON.stringify(JSON.parse(json), null, 2);
    } catch {
      return json;
    }
  }

  protected exportCsv(): void {
    const { headers, rows, title } = this.exportData();
    downloadCsv(`${title.toLowerCase().replace(/\s+/g, '-')}.csv`, headers, rows);
  }

  protected print(): void {
    const { headers, rows, title } = this.exportData();
    printTable(title, `${rows.length} rows`, headers, rows);
  }

  private exportData() {
    const tab = this.current();
    if (tab === 'history') {
      return {
        title: 'Chart change history', headers: ['When (UTC)', 'User', 'Action', 'Account', 'Changes'],
        rows: (this.history() ?? []).map((h) => [new Date(h.at).toISOString(), h.user ?? '', h.action, this.entityName(h.entityId), h.changesJson ?? '']),
      };
    }
    if (tab === 'hierarchy' || tab === 'postings') {
      const checks = (tab === 'hierarchy' ? this.hierarchy() : this.postings()) ?? [];
      return {
        title: tab === 'hierarchy' ? 'Hierarchy audit' : 'Posting account audit', headers: ['Check', 'Code', 'Name', 'Level', 'Path', 'Issue'],
        rows: checks.flatMap((c) => c.rows.map((r) => [c.title, r.code, r.name, ROLE_LABELS[r.role], r.path, r.message])),
      };
    }
    const nodes = this.nodes() ?? [];
    return {
      title: 'Account structure', headers: ['Code', 'Name', 'Level', 'Kind', 'Path', 'Accounts', 'Balance'],
      rows: nodes.filter((n) => !n.isPostable).map((n) => [n.code, n.name, ROLE_LABELS[n.role], typeLabel(n.type), this.paths().get(n.id) ?? '', this.accounts(n.id), formatSide(n.balance)]),
    };
  }

  private async loadTab(tab: Tab): Promise<void> {
    try {
      if (tab === 'hierarchy') this.hierarchy.set(await firstValueFrom(this.api.hierarchyAudit()));
      if (tab === 'postings') this.postings.set(await firstValueFrom(this.api.postingAudit()));
      if (tab === 'history') this.history.set(await firstValueFrom(this.api.structureHistory()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async load(): Promise<void> {
    try {
      const [control, summary, nodes] = await Promise.all([
        firstValueFrom(this.api.control()), firstValueFrom(this.api.structureSummary()), firstValueFrom(this.api.chart()),
      ]);
      this.control.set(control);
      this.summary.set(summary);
      this.nodes.set(nodes);
      // Start with the categories open, so the controls show.
      if (!this.expanded().size) this.expanded.set(new Set(nodes.filter((n) => n.role === 'Category').map((n) => n.id)));
      const wanted = this.node();
      if (wanted) this.select(wanted);
      else if (!this.selectedId()) this.selectedId.set(nodes.find((n) => !n.parentId)?.id ?? null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

