import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUpRight, lucideChevronDown, lucideChevronRight, lucidePencil, lucidePlus, lucidePrinter, lucideRefreshCw, lucideSearch, lucideTriangleAlert } from '@ng-icons/lucide';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { downloadCsv, printTable } from '../../../../shared/util/export';
import { AccountsApi } from '../../data-access/accounts.api';
import {
  AccountControl, AccountRole, AccountType, AuditCheck, ChangeHistoryItem, ChartNode, DashboardBalanceType, HEAD_TYPES, StructureSummary,
} from '../../data-access/accounts.models';
import { chartPaths, formatSide, NEXT_ROLE, ROLE_LABELS, typeLabel, visibleRows } from '../../util/accounts.util';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';

type Tab = 'structure' | 'hierarchy' | 'history' | 'postings';

/** Level number shown on the badges: Category 1 … Account 5. */
export const LEVEL_NUMBER: Record<AccountRole, number> = { Category: 1, Control: 2, MainGroup: 3, Group: 4, Account: 5 };

const RECEIVABLE: AccountType[] = ['Customer', 'ScrapBuyer', 'OtherParty', 'EmployeeAdvance'];
const PAYABLE: AccountType[] = ['Vendor', 'Contractor', 'EmployeePayable'];

/** The inline editor of the detail pane: a new node under a parent, or an existing one. */
interface Draft {
  id: string | null;
  role: AccountRole;
  parent: ChartNode;
  name: string;
  nameUr: string;
  kind: AccountType;
  balanceType: DashboardBalanceType;
  isCoaItem: boolean;
  isActive: boolean;
}

/** One finding of an audit, flattened for the table. */
interface Finding {
  check: string;
  id: string;
  code: string;
  name: string;
  role: AccountRole;
  path: string;
  message: string;
}

/**
 * /app/accounts/setup/designer?tab=…&node=… — the Account Structure Designer, laid out as in eas-accounts: level
 * metrics, then the tree on the left and the selected node on the right, where its next level is added or it is
 * edited in place; plus the hierarchy audit, change history and posting account audit.
 */
@Component({
  selector: 'app-structure-designer-page',
  imports: [AnimateIcon, NgScrollbar, HlmScrollAreaImports, 
    DatePipe, RouterLink, NgIcon, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSkeletonImports,
    HlmSpinnerImports, HlmTableImports, FormErrorAlert, PageHeader, StatusBadge, HlmBadgeImports, HlmItemImports, HlmSwitchImports, HlmTabsImports,
  ],
  providers: [provideIcons({ lucideArrowUpRight, lucideChevronDown, lucideChevronRight, lucidePencil, lucidePlus, lucidePrinter, lucideRefreshCw, lucideSearch, lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './structure-designer.html',
})
export class StructureDesignerPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly tab = input<string | undefined>(undefined);
  readonly node = input<string | undefined>(undefined);

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  private readonly auth = inject(AuthStore);
  protected readonly company = computed(() => this.auth.session()?.tenant?.name ?? '');
  protected readonly roleLabels = ROLE_LABELS;
  protected readonly levelNumber = LEVEL_NUMBER;
  protected readonly typeLabel = typeLabel;
  protected readonly formatSide = formatSide;
  protected readonly current = computed<Tab>(() => (['structure', 'hierarchy', 'history', 'postings'].includes(this.tab() ?? '') ? (this.tab() as Tab) : 'structure'));

  protected readonly control = signal<AccountControl | null>(null);
  protected readonly summary = signal<StructureSummary | null>(null);
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly hierarchy = signal<AuditCheck[] | null>(null);
  protected readonly postings = signal<AuditCheck[] | null>(null);
  protected readonly history = signal<ChangeHistoryItem[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly tabs = computed(() => [
    { id: 'structure' as Tab, label: 'Structure', count: null },
    { id: 'hierarchy' as Tab, label: 'Hierarchy audit', count: this.summary()?.hierarchyIssues ?? null },
    { id: 'history' as Tab, label: 'Change history', count: null },
    { id: 'postings' as Tab, label: 'Posting account audit', count: this.summary()?.postingIssues ?? null },
  ]);
  protected readonly issues = computed(() => (this.summary()?.hierarchyIssues ?? 0) + (this.summary()?.postingIssues ?? 0));
  /** "Category → Control → Main group → Group → Account", with the enabled levels only. */
  protected readonly chain = computed(() => {
    const c = this.control();
    return ['Category', 'Control', ...(c?.useMainGroup ? ['Main group'] : []), ...(c?.useGroup ? ['Group / subgroup'] : []), 'Account'].join(' → ');
  });

  // Tree
  protected readonly search = signal('');
  protected readonly expanded = signal<ReadonlySet<string>>(new Set());
  protected readonly selectedId = signal<string | null>(null);
  private readonly paths = computed(() => chartPaths(this.nodes() ?? []));
  private readonly byId = computed(() => new Map((this.nodes() ?? []).map((n) => [n.id, n])));
  private readonly accountCounts = computed(() => {
    const byId = this.byId();
    const counts = new Map<string, number>();
    for (const n of (this.nodes() ?? []).filter((x) => x.isPostable))
      for (let p = n.parentId; p; p = byId.get(p)?.parentId ?? null) counts.set(p, (counts.get(p) ?? 0) + 1);
    return counts;
  });
  /** The tree shows the levels (groups); accounts are counted and listed under the selected node. */
  protected readonly rows = computed(() => visibleRows((this.nodes() ?? []).filter((n) => !n.isPostable), this.expanded(), this.search(), true));
  protected readonly selected = computed(() => this.byId().get(this.selectedId() ?? '') ?? null);
  protected readonly selectedPath = computed(() => {
    const s = this.selected();
    return s ? [this.paths().get(s.id), s.name].filter(Boolean).join(' › ') : '';
  });
  protected readonly children = computed(() => (this.nodes() ?? []).filter((n) => n.parentId === this.selectedId()));
  /** What can be added under the selected node (enabled levels only). */
  protected readonly nextRoles = computed<AccountRole[]>(() => {
    const s = this.selected();
    const c = this.control();
    if (!s || !c || s.level >= 7) return [];
    return NEXT_ROLE[s.role].filter((r) =>
      (r !== 'MainGroup' || c.useMainGroup || !c.isActive) && (r !== 'Group' || c.useGroup || !c.isActive) && (r !== 'Category' || s.level >= 2) && (r !== 'Account' || s.level >= 3));
  });

  // Inline editor
  protected readonly draft = signal<Draft | null>(null);
  protected readonly saving = signal(false);
  protected readonly draftKinds = computed<AccountType[] | null>(() => {
    const d = this.draft();
    return d && d.role === 'Control' && d.parent.type === 'General' ? HEAD_TYPES[d.parent.nature] : null;
  });

  // Audits
  protected readonly findings = computed<Finding[]>(() => {
    const checks = (this.current() === 'postings' ? this.postings() : this.hierarchy()) ?? [];
    return checks.flatMap((c) => c.rows.map((r) => ({ check: c.title, ...r })));
  });
  protected readonly auditChecks = computed(() => (this.current() === 'postings' ? this.postings() : this.hierarchy()));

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

  /** The category "+ Category" files under: the selected node's nearest category. */
  protected readonly categoryParent = computed(() => {
    const byId = this.byId();
    let n = this.selected();
    while (n && n.role !== 'Category') n = byId.get(n.parentId ?? '') ?? null;
    return n;
  });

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

  protected select(id: string): void {
    this.draft.set(null);
    this.selectedId.set(id);
    const byId = this.byId();
    this.expanded.update((set) => {
      const next = new Set(set);
      for (let p = byId.get(id)?.parentId; p; p = byId.get(p)?.parentId) next.add(p);
      return next;
    });
  }

  /** "+ Add …": an account opens the sub account form; a level opens the inline editor under the selected node. */
  protected add(role: AccountRole, under?: ChartNode | null): void {
    const parent = under ?? this.selected();
    if (!parent) return;
    if (role === 'Account') {
      void this.router.navigate(['/app/accounts/chart/sub-accounts/new'], { queryParams: { head: parent.id } });
      return;
    }
    const kind = parent.type;
    this.draft.set({
      id: null, role, parent, name: '', nameUr: '', kind, balanceType: this.balanceTypeOf(kind), isCoaItem: true, isActive: true,
    });
  }

  protected edit(): void {
    const n = this.selected();
    const parent = n?.parentId ? this.byId().get(n.parentId) : undefined;
    if (!n || !parent) return;
    if (n.isPostable) {
      void this.router.navigate(['/app/accounts/chart', n.id]);
      return;
    }
    this.draft.set({
      id: n.id, role: n.role, parent, name: n.name, nameUr: n.nameUr ?? '', kind: n.type, balanceType: n.balanceType, isCoaItem: n.isCoaItem, isActive: n.isActive,
    });
  }

  protected openAccount(id: string): void {
    void this.router.navigate(['/app/accounts/chart', id]);
  }

  protected patch(change: Partial<Draft>): void {
    this.draft.update((d) => (d ? { ...d, ...change } : d));
  }

  protected pickKind(kind: AccountType): void {
    this.patch({ kind, ...(this.draft()?.id ? {} : { balanceType: this.balanceTypeOf(kind) }) });
  }

  protected async save(): Promise<void> {
    const d = this.draft();
    if (!d || !d.name.trim()) return;
    const control = d.role === 'Control';
    const common = { name: d.name.trim(), nameUr: d.nameUr.trim() || null, balanceType: control ? d.balanceType : null };
    this.saving.set(true);
    this.error.set(null);
    try {
      let id = d.id;
      if (id) {
        const node = this.byId().get(id)!;
        const kindChanged = this.draftKinds() && d.kind !== node.type;
        await firstValueFrom(this.api.updateAccount(id, {
          ...common, description: node.description, isActive: d.isActive, isFrozen: false, type: kindChanged ? d.kind : null, isCoaItem: control ? null : d.isCoaItem,
        }));
      } else {
        id = (await firstValueFrom(this.api.createAccount({
          ...common, parentId: d.parent.id, description: null, isPostable: false, type: this.draftKinds() ? d.kind : null,
          isControl: control ? true : d.role === 'Category' ? false : null, isCoaItem: control ? true : d.isCoaItem,
        }))).id;
      }
      toast.success(`${common.name} saved`);
      this.draft.set(null);
      await this.load();
      this.select(id);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  protected entityName(id: string | null): string {
    return this.byId().get(id ?? '')?.name ?? (id ? 'Removed' : '—');
  }

  /** Before and after of an audit entry, pretty-printed. */
  protected beforeAfter(json: string | null): { before: string | null; after: string | null } {
    if (!json) return { before: null, after: null };
    try {
      const value = JSON.parse(json);
      if (value && typeof value === 'object' && ('before' in value || 'after' in value))
        return { before: value.before ? JSON.stringify(value.before, null, 2) : null, after: value.after ? JSON.stringify(value.after, null, 2) : null };
      return { before: null, after: JSON.stringify(value, null, 2) };
    } catch {
      return { before: null, after: json };
    }
  }

  protected async refresh(): Promise<void> {
    await this.load();
    await this.loadTab(this.current());
  }

  protected exportCsv(): void {
    const { headers, rows, title } = this.exportData();
    downloadCsv(`${title.toLowerCase().replace(/\s+/g, '-')}.csv`, headers, rows);
  }

  protected print(): void {
    const { headers, rows, title } = this.exportData();
    printTable(title, `${this.company()} · ${rows.length} rows`, headers, rows);
  }

  private balanceTypeOf(t: AccountType): DashboardBalanceType {
    return RECEIVABLE.includes(t) ? 'Receivable' : PAYABLE.includes(t) ? 'Payable' : 'None';
  }

  private exportData() {
    const tab = this.current();
    if (tab === 'history') {
      return {
        title: 'Chart change history', headers: ['When (UTC)', 'User', 'Action', 'Node', 'Changes'],
        rows: (this.history() ?? []).map((h) => [new Date(h.at).toISOString(), h.user ?? '', h.action, this.entityName(h.entityId), h.changesJson ?? '']),
      };
    }
    if (tab !== 'structure') {
      return {
        title: tab === 'hierarchy' ? 'Hierarchy audit' : 'Posting account audit', headers: ['Level', 'Code', 'Title', 'Path', 'Finding', 'Check'],
        rows: this.findings().map((f) => [ROLE_LABELS[f.role], f.code, f.name, f.path, f.message, f.check]),
      };
    }
    return {
      title: 'Account structure', headers: ['Level', 'Code', 'Title', 'Kind', 'Path', 'Accounts', 'Balance'],
      rows: (this.nodes() ?? []).filter((n) => !n.isPostable)
        .map((n) => [`${LEVEL_NUMBER[n.role]} ${ROLE_LABELS[n.role]}`, n.code, n.name, typeLabel(n.type), this.paths().get(n.id) ?? '', this.accounts(n.id), formatSide(n.balance)]),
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
    this.busy.set(true);
    try {
      const [control, summary, nodes] = await Promise.all([
        firstValueFrom(this.api.control()), firstValueFrom(this.api.structureSummary()), firstValueFrom(this.api.chart()),
      ]);
      this.control.set(control);
      this.summary.set(summary);
      this.nodes.set(nodes);
      if (!this.expanded().size) this.expanded.set(new Set(nodes.filter((n) => n.role === 'Category').map((n) => n.id)));
      const wanted = this.node();
      if (wanted && !this.selectedId()) this.select(wanted);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.busy.set(false);
    }
  }
}
