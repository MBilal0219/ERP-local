import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountRole, AccountType, ChartNode, DashboardBalanceType, HEAD_TYPES } from '../../data-access/accounts.models';
import { chartPaths, ROLE_LABELS, typeLabel } from '../../util/accounts.util';
import { LEVEL_ROLES } from '../levels-list/levels-list';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const RECEIVABLE: AccountType[] = ['Customer', 'ScrapBuyer', 'OtherParty', 'EmployeeAdvance'];
const PAYABLE: AccountType[] = ['Vendor', 'Contractor', 'EmployeePayable'];
const balanceTypeOf = (t: AccountType): DashboardBalanceType => (RECEIVABLE.includes(t) ? 'Receivable' : PAYABLE.includes(t) ? 'Payable' : 'None');

/**
 * /app/accounts/setup/levels/new?role=…&parent=… and /levels/:id — a category, control, main group or group, as in
 * eas-accounts' hierarchy forms: pick the place step by step (Category › Control › Main group › Parent group), then
 * title, Urdu title and status; a control also takes its kind and dashboard balance, a group whether it is printed.
 */
const ROLE_HINTS: Partial<Record<AccountRole, string>> = {
  Category: 'A grouping of controls inside a category, e.g. "Regional receivables". It holds no accounts itself.',
  Control: 'A head accounts are filed under, e.g. Customers or Local vendors.',
  MainGroup: 'The first grouping under a control, e.g. Lahore customers.',
  Group: 'A group (or subgroup) under a main group.',
};

@Component({
  selector: 'app-level-form-page',
  imports: [ShortcutKey, PageHeader, FormSection, 
    HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSkeletonImports,
    HlmSpinnerImports, EntitySelect, FormErrorAlert,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './level-form.html',
})
export class LevelFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly id = input<string | undefined>(undefined);
  readonly roleParam = input<string | undefined>(undefined, { alias: 'role' });
  readonly parent = input<string | undefined>(undefined);

  protected readonly roleLabels = ROLE_LABELS;
  protected readonly roleHint = computed(() => ROLE_HINTS[this.role()] ?? ROLE_HINTS['Group'] ?? null);
  protected readonly typeLabel = typeLabel;
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly node = computed(() => (this.nodes() ?? []).find((n) => n.id === this.id()) ?? null);
  protected readonly role = computed<AccountRole>(() => {
    const n = this.node();
    if (n) return n.role;
    return LEVEL_ROLES.includes(this.roleParam() as AccountRole) ? (this.roleParam() as AccountRole) : 'Control';
  });

  // The place, step by step.
  protected readonly categoryId = signal<string | null>(null);
  protected readonly controlId = signal<string | null>(null);
  protected readonly mainId = signal<string | null>(null);
  protected readonly groupId = signal<string | null>(null);

  protected readonly name = signal('');
  protected readonly nameUr = signal('');
  protected readonly isActive = signal(true);
  protected readonly kind = signal<AccountType>('General');
  protected readonly balanceType = signal<DashboardBalanceType>('None');
  protected readonly isCoaItem = signal(true);
  protected readonly touched = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  private readonly paths = computed(() => chartPaths(this.nodes() ?? []));
  private readonly byId = computed(() => new Map((this.nodes() ?? []).map((n) => [n.id, n])));
  /** The node being edited and everything below it can't be its own parent. */
  private readonly own = computed(() => {
    const id = this.id();
    const set = new Set<string>();
    if (!id) return set;
    for (const n of this.nodes() ?? []) if (this.isUnder(n.id, id) || n.id === id) set.add(n.id);
    return set;
  });

  private option = (n: ChartNode): EntityOption => ({ id: n.id, label: n.name, hint: `${n.code} · ${this.paths().get(n.id) ?? ''}` });
  private candidates = (role: AccountRole, under: string | null) =>
    (this.nodes() ?? []).filter((n) => n.role === role && (n.isActive || n.id === this.node()?.parentId) && !this.own().has(n.id) && (!under || this.isUnder(n.id, under)));

  protected readonly categoryOptions = computed(() =>
    this.candidates('Category', null).filter((n) => n.level >= 2 && n.level < 7).map(this.option));
  protected readonly controlOptions = computed(() => this.candidates('Control', this.categoryId()).map(this.option));
  protected readonly mainOptions = computed(() => this.candidates('MainGroup', this.controlId()).map(this.option));
  protected readonly groupOptions = computed(() => this.candidates('Group', this.mainId()).map(this.option));

  /** Which steps this level needs: a control sits in a category, a main group in a control, a group in a main group (or a deeper group). */
  protected readonly steps = computed(() => {
    const r = this.role();
    return { control: r === 'MainGroup' || r === 'Group', main: r === 'Group', group: r === 'Group' };
  });

  protected readonly parentId = computed(() => {
    const s = this.steps();
    return (s.group && this.groupId()) || (s.main && this.mainId()) || (s.control && this.controlId()) || this.categoryId();
  });
  protected readonly parentNode = computed(() => this.byId().get(this.parentId() ?? '') ?? null);
  protected readonly parentMissing = computed(() => {
    const s = this.steps();
    return !this.categoryId() || (s.control && !this.controlId()) || (s.main && !this.mainId());
  });

  /** A control under a General category chooses its kind; otherwise it takes its parent's. */
  protected readonly kinds = computed<AccountType[] | null>(() => {
    const p = this.parentNode();
    return this.role() === 'Control' && p && p.type === 'General' ? HEAD_TYPES[p.nature] : null;
  });
  protected readonly kindLocked = computed(() => !!this.node() && (this.nodes() ?? []).some((n) => n.parentId === this.node()!.id));

  protected pickCategory(id: string | null): void {
    this.categoryId.set(id);
    this.controlId.set(null);
    this.mainId.set(null);
    this.groupId.set(null);
  }

  protected pickControl(id: string | null): void {
    this.controlId.set(id);
    this.mainId.set(null);
    this.groupId.set(null);
  }

  protected pickMain(id: string | null): void {
    this.mainId.set(id);
    this.groupId.set(null);
  }

  protected pickKind(kind: AccountType): void {
    this.kind.set(kind);
    if (!this.node()) this.balanceType.set(balanceTypeOf(kind));
  }

  constructor() {
    void this.load();
  }

  protected async save(): Promise<void> {
    this.touched.set(true);
    const parentId = this.parentId();
    const name = this.name().trim();
    if (!name || !parentId || this.parentMissing()) return;
    const role = this.role();
    const control = role === 'Control';
    this.pending.set(true);
    this.error.set(null);
    try {
      const node = this.node();
      const common = { name, nameUr: this.nameUr().trim() || null, balanceType: control ? this.balanceType() : null, isCoaItem: control ? null : this.isCoaItem() };
      if (node) {
        if (node.parentId !== parentId) await firstValueFrom(this.api.moveAccount(node.id, parentId));
        const type = this.kinds() && !this.kindLocked() && this.kind() !== node.type ? this.kind() : null;
        await firstValueFrom(this.api.updateAccount(node.id, { ...common, description: node.description, isActive: this.isActive(), isFrozen: false, type }));
      } else {
        await firstValueFrom(this.api.createAccount({
          ...common, parentId, description: null, isPostable: false, type: this.kinds() ? this.kind() : null,
          isControl: control ? true : role === 'Category' ? false : null, isCoaItem: control ? true : this.isCoaItem(),
        }));
      }
      toast.success(`${name} saved`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/accounts/setup/levels'], { queryParams: { role: this.role() } });
  }

  private isUnder(id: string, ancestor: string): boolean {
    const byId = this.byId();
    for (let p = byId.get(id)?.parentId; p; p = byId.get(p)?.parentId) if (p === ancestor) return true;
    return false;
  }

  /** Fills the steps from a parent: the category, control, main group and group above (and including) it. */
  private place(parentId: string | null | undefined): void {
    const byId = this.byId();
    const chain: ChartNode[] = [];
    for (let p = parentId ? byId.get(parentId) : undefined; p; p = p.parentId ? byId.get(p.parentId) : undefined) chain.unshift(p);
    const last = (role: AccountRole) => [...chain].reverse().find((n) => n.role === role)?.id ?? null;
    this.categoryId.set(last('Category'));
    this.controlId.set(last('Control'));
    this.mainId.set(last('MainGroup'));
    this.groupId.set(last('Group'));
  }

  private async load(): Promise<void> {
    try {
      this.nodes.set(await firstValueFrom(this.api.chart()));
      const n = this.node();
      if (n) {
        this.place(n.parentId);
        this.name.set(n.name);
        this.nameUr.set(n.nameUr ?? '');
        this.isActive.set(n.isActive);
        this.kind.set(n.type);
        this.balanceType.set(n.balanceType);
        this.isCoaItem.set(n.isCoaItem);
      } else {
        this.place(this.parent());
        const p = this.parentNode();
        if (p && p.type !== 'General') this.pickKind(p.type);
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
