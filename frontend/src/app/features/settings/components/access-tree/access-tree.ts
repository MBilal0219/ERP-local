import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideSearch } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';
import { HlmInputGroupImports } from '@spartan-ng/helm/input-group';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { NgScrollbar } from 'ngx-scrollbar';
import { MENU_ICONS } from '../../../../core/layout/menu-icons';
import { AccessModule, AccessPage, AccessPermission } from '../../data-access/settings.models';

export type AccessChoice = 'role' | 'allow' | 'block';
export interface AccessOverrides {
  grant: ReadonlySet<string>;
  deny: ReadonlySet<string>;
}

/** What the action word means on a page, in the admin's words. */
const ACTION_LABEL: Record<string, string> = { View: 'Open', Manage: 'Manage', Create: 'Create', Post: 'Post', Reverse: 'Reverse' };

/**
 * The access list (ERP module 02b) drawn as module → page → operations, so a tick reads as "this page" or "this button".
 * Mode `role`: a checkbox per permission. Mode `user`: each permission follows the roles, or is allowed / blocked for
 * this one person; the result column shows what they get.
 */
@Component({
  selector: 'app-access-tree',
  imports: [
    NgIcon, NgScrollbar, HlmBadgeImports, HlmCheckboxImports, HlmEmptyImports, HlmInputGroupImports, HlmScrollAreaImports,
    HlmSwitchImports, HlmTableImports, HlmToggleGroupImports,
  ],
  providers: [provideIcons({ ...MENU_ICONS, lucideSearch })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './access-tree.html',
})
export class AccessTree {
  readonly modules = input.required<AccessModule[]>();
  readonly mode = input<'role' | 'user'>('role');
  readonly readonly = input(false);

  /** Role mode. */
  readonly selected = input<ReadonlySet<string>>(new Set());
  readonly selectedChange = output<ReadonlySet<string>>();

  /** User mode. */
  readonly fromRoles = input<ReadonlySet<string>>(new Set());
  readonly grant = input<ReadonlySet<string>>(new Set());
  readonly deny = input<ReadonlySet<string>>(new Set());
  readonly overridesChange = output<AccessOverrides>();

  protected readonly search = signal('');
  protected readonly onlyChanges = signal(false);

  protected readonly visible = computed<AccessModule[]>(() => {
    const term = this.search().trim().toLowerCase();
    const changesOnly = this.mode() === 'user' && this.onlyChanges();
    const keep = (page: AccessPage, p: AccessPermission) =>
      (!changesOnly || this.choice(p.code) !== 'role') &&
      (!term || page.label.toLowerCase().includes(term) || p.description.toLowerCase().includes(term) || p.code.toLowerCase().includes(term));
    return this.modules()
      .map((m) => ({
        ...m,
        pages: m.pages
          .map((page) => ({ ...page, permissions: page.permissions.filter((p) => keep(page, p) || (!changesOnly && term && m.name.toLowerCase().includes(term))) }))
          .filter((page) => page.permissions.length > 0),
      }))
      .filter((m) => m.pages.length > 0);
  });

  protected readonly changedCount = computed(() => this.grant().size + this.deny().size);

  protected actionLabel(action: string): string {
    return ACTION_LABEL[action] ?? action;
  }

  protected choice(code: string): AccessChoice {
    return this.deny().has(code) ? 'block' : this.grant().has(code) ? 'allow' : 'role';
  }

  protected allowed(code: string): boolean {
    if (this.mode() === 'role') return this.selected().has(code);
    const choice = this.choice(code);
    return choice === 'allow' || (choice === 'role' && this.fromRoles().has(code));
  }

  protected moduleCount(module: AccessModule): { on: number; all: number } {
    const codes = this.codesOf(module);
    return { on: codes.filter((c) => this.allowed(c)).length, all: codes.length };
  }

  protected toggle(code: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(code);
    else next.delete(code);
    this.selectedChange.emit(next);
  }

  protected toggleModule(module: AccessModule, checked: boolean): void {
    const next = new Set(this.selected());
    for (const code of this.codesOf(module)) {
      if (checked) next.add(code);
      else next.delete(code);
    }
    this.selectedChange.emit(next);
  }

  protected setChoice(code: string, value: string | string[] | null | undefined): void {
    if (typeof value !== 'string') return;   // clicking the pressed item again: keep it
    const grant = new Set(this.grant());
    const deny = new Set(this.deny());
    grant.delete(code);
    deny.delete(code);
    if (value === 'allow') grant.add(code);
    if (value === 'block') deny.add(code);
    this.overridesChange.emit({ grant, deny });
  }

  private codesOf(module: AccessModule): string[] {
    return module.pages.flatMap((p) => p.permissions.map((x) => x.code));
  }
}
