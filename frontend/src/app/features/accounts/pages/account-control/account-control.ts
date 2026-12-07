import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { Pager } from '../../../../shared/components/pager/pager';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { downloadCsv, printTable } from '../../../../shared/util/export';
import { AccountsApi } from '../../data-access/accounts.api';
import {
  AccountControl, ChartNode, MigrationMode, MigrationPreview, MigrationTarget, SaveAccountControl, StructureSummary,
} from '../../data-access/accounts.models';
import { formatSide, ROLE_LABELS } from '../../util/accounts.util';

type Tab = 'levels' | 'chart' | 'migration';
const PAGE_SIZE = 50;

/**
 * /app/accounts/control?tab=levels|chart|migration — Account Control as in eas-accounts' Company Control Panel:
 * which levels the chart uses and their rules, the sub account form options, the chart of accounts in order, and the
 * level migration / flex recode that make an existing chart fit.
 */
@Component({
  selector: 'app-account-control-page',
  imports: [
    DatePipe, RouterLink, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports,
    HlmSpinnerImports, HlmTableImports, FormErrorAlert, PageHeader, Pager, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './account-control.html',
})
export class AccountControlPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  /** ?tab= from the URL. */
  readonly tab = input<string | undefined>(undefined);

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly roleLabels = ROLE_LABELS;
  protected readonly formatSide = formatSide;
  protected readonly tabs: { id: Tab; label: string }[] = [
    { id: 'levels', label: 'Level configuration' },
    { id: 'chart', label: 'Chart of accounts' },
    { id: 'migration', label: 'Migration & recode' },
  ];
  protected readonly current = computed<Tab>(() => (['levels', 'chart', 'migration'].includes(this.tab() ?? '') ? (this.tab() as Tab) : 'levels'));

  protected readonly control = signal<AccountControl | null>(null);
  protected readonly draft = signal<SaveAccountControl | null>(null);
  protected readonly summary = signal<StructureSummary | null>(null);
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly saving = signal(false);

  /** Controls a sale person can come from. */
  protected readonly controls = computed(() => (this.nodes() ?? []).filter((n) => n.role === 'Control' && n.isActive));
  protected readonly dirty = computed(() => {
    const c = this.control();
    const d = this.draft();
    return !!c && !!d && (!c.hasSaved || JSON.stringify(pick(c)) !== JSON.stringify(d));
  });

  // Chart of accounts tab
  protected readonly search = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = PAGE_SIZE;
  private readonly coaRows = computed(() => {
    const term = this.search().trim().toLowerCase();
    return (this.nodes() ?? [])
      .filter((n) => n.isPostable || n.isCoaItem)
      .filter((n) => !term || `${n.code} ${n.name} ${n.nameUr ?? ''}`.toLowerCase().includes(term));
  });
  protected readonly coaTotal = computed(() => this.coaRows().length);
  protected readonly coaPage = computed(() => this.coaRows().slice((this.page() - 1) * PAGE_SIZE, this.page() * PAGE_SIZE));
  protected readonly postingCount = computed(() => (this.nodes() ?? []).filter((n) => n.isPostable).length);
  protected readonly totalBalance = computed(() => (this.nodes() ?? []).filter((n) => n.isPostable).reduce((sum, n) => sum + n.balance, 0));
  protected readonly moving = signal<string | null>(null);

  // Migration tab
  protected readonly target = signal<MigrationTarget>({ mode: 'Levels', useMainGroup: true, useGroup: true, maxGroupDepth: 3 });
  protected readonly preview = signal<MigrationPreview | null>(null);
  protected readonly previewing = signal<MigrationMode | null>(null);
  protected readonly confirmed = signal(false);
  protected readonly applying = signal(false);

  constructor() {
    void this.load();
    effect(() => {
      this.search();
      untracked(() => this.page.set(1));
    });
  }

  protected go(tab: Tab): void {
    void this.router.navigate([], { queryParams: { tab }, replaceUrl: true });
  }

  protected set<K extends keyof SaveAccountControl>(key: K, value: SaveAccountControl[K]): void {
    this.draft.update((d) => (d ? { ...d, [key]: value } : d));
  }

  protected depth(event: Event): number {
    return Math.min(10, Math.max(1, Number((event.target as HTMLInputElement).value) || 1));
  }

  protected toggleSalePersonControl(id: string, on: boolean): void {
    const ids = this.draft()?.salePersonControlIds ?? [];
    this.set('salePersonControlIds', on ? [...ids, id] : ids.filter((x) => x !== id));
  }

  protected async save(): Promise<void> {
    const d = this.draft();
    if (!d) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      this.apply(await firstValueFrom(this.api.saveControl(d)));
      this.summary.set(await firstValueFrom(this.api.structureSummary()));
      toast.success('Account Control saved');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  protected reset(): void {
    const c = this.control();
    if (c) this.draft.set(pick(c));
  }

  // Chart of accounts
  protected levelOf(n: ChartNode): string {
    return `${ROLE_LABELS[n.role]} · L${n.level}`;
  }

  protected statusOf(n: ChartNode): { text: string; variant: 'success' | 'warning' | 'neutral' } {
    return !n.isActive ? { text: 'Inactive', variant: 'neutral' } : n.isFrozen ? { text: 'Blocked', variant: 'warning' } : { text: 'Active', variant: 'success' };
  }

  protected canMove(n: ChartNode, up: boolean): boolean {
    if (!n.parentId) return false;
    const siblings = (this.nodes() ?? []).filter((s) => s.parentId === n.parentId && s.isPostable === n.isPostable);
    const i = siblings.findIndex((s) => s.id === n.id);
    return up ? i > 0 : i >= 0 && i < siblings.length - 1;
  }

  protected async reorder(n: ChartNode, up: boolean): Promise<void> {
    this.moving.set(n.id);
    try {
      await firstValueFrom(this.api.reorderAccount(n.id, up));
      this.nodes.set(await firstValueFrom(this.api.chart()));
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.moving.set(null);
    }
  }

  protected async refresh(): Promise<void> {
    this.nodes.set(null);
    this.nodes.set(await firstValueFrom(this.api.chart()));
  }

  private coaExport() {
    const headers = ['Code', 'Account / group', 'Level', 'Status', 'Balance'];
    const rows = this.coaRows().map((n) => [n.code, `${'  '.repeat(n.level - 1)}${n.name}`, this.levelOf(n), this.statusOf(n).text, formatSide(n.balance)]);
    return { headers, rows };
  }

  protected exportCsv(): void {
    const { headers, rows } = this.coaExport();
    downloadCsv('chart-of-accounts.csv', headers, rows);
  }

  protected print(): void {
    const { headers, rows } = this.coaExport();
    printTable('Chart of accounts', `${this.postingCount()} posting accounts · total ${formatSide(this.totalBalance())}`, headers, rows, [4]);
  }

  // Migration
  protected setTarget(change: Partial<MigrationTarget>): void {
    this.target.update((t) => ({ ...t, ...change }));
    this.discard();
  }

  protected async runPreview(mode: MigrationMode): Promise<void> {
    this.previewing.set(mode);
    this.error.set(null);
    this.confirmed.set(false);
    try {
      this.preview.set(await firstValueFrom(this.api.previewMigration({ ...this.target(), mode })));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.previewing.set(null);
    }
  }

  protected discard(): void {
    this.preview.set(null);
    this.confirmed.set(false);
  }

  protected async applyMigration(): Promise<void> {
    const p = this.preview();
    if (!p || !this.confirmed()) return;
    this.applying.set(true);
    this.error.set(null);
    try {
      const done = await firstValueFrom(this.api.applyMigration(p.target, p.token));
      toast.success(`${done.affected} change${done.affected === 1 ? '' : 's'} applied`);
      this.discard();
      await this.load();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.applying.set(false);
    }
  }

  private apply(c: AccountControl): void {
    this.control.set(c);
    this.draft.set(pick(c));
    this.target.set({ mode: 'Levels', useMainGroup: c.useMainGroup, useGroup: c.useGroup, maxGroupDepth: c.maxGroupDepth });
  }

  private async load(): Promise<void> {
    try {
      const [control, summary, nodes] = await Promise.all([
        firstValueFrom(this.api.control()), firstValueFrom(this.api.structureSummary()), firstValueFrom(this.api.chart()),
      ]);
      this.apply(control);
      this.summary.set(summary);
      this.nodes.set(nodes);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

function pick(c: AccountControl): SaveAccountControl {
  return {
    isActive: c.isActive, useMainGroup: c.useMainGroup, useGroup: c.useGroup, maxGroupDepth: c.maxGroupDepth,
    requireAllEnabledLevels: c.requireAllEnabledLevels, allowDirectAccountUnderControl: c.allowDirectAccountUnderControl,
    useAccountClass: c.useAccountClass, showExtraDetails: c.showExtraDetails, useCountry: c.useCountry, useCurrency: c.useCurrency,
    salePersonLabel: c.salePersonLabel, multiSalePerson: c.multiSalePerson, salePersonControlIds: c.salePersonControlIds,
    dayBookPrintBalance: c.dayBookPrintBalance,
  };
}
