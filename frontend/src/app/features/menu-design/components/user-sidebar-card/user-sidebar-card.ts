import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEye, lucideEyeOff, lucidePlus, lucideX } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../../core/http/problem';
import { MENU_ICONS } from '../../../../core/layout/menu-icons';
import { liveRefresh, touches } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { MenuDesignApi } from '../../data-access/menu-design.api';
import { UserMenu, UserMenuAdd } from '../../data-access/menu-design.models';
import { addablePages, OTHER_PAGES, userMenuRows } from '../../data-access/user-menu';

const AUTO = 'auto';
const OTHER = 'other';

/**
 * Card on the user page (ERP module 02b step 4): this person's sidebar. Not a second designer: hide pages of their role's
 * sidebar, add pages they may open, and pick which role's sidebar they get when they have several. Only the differences
 * are saved, so later changes to the role still reach them. Their open screens follow at once.
 */
@Component({
  selector: 'app-user-sidebar-card',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmTooltipImports, EntitySelect, FormErrorAlert,
  ],
  providers: [provideIcons({ ...MENU_ICONS, lucideEye, lucideEyeOff, lucidePlus, lucideX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './user-sidebar-card.html',
})
export class UserSidebarCard {
  private readonly api = inject(MenuDesignApi);

  readonly userId = input.required<string>();

  protected readonly state = signal<UserMenu | null>(null);
  protected readonly menuRoleId = signal<string | null>(null);
  protected readonly hide = signal<string[]>([]);
  protected readonly add = signal<UserMenuAdd[]>([]);
  protected readonly newKey = signal<string | null>(null);
  protected readonly newPlace = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly changes = computed(() => ({ hide: this.hide(), add: this.add() }));

  protected readonly rows = computed(() => {
    const s = this.state();
    return s ? userMenuRows(s.base, this.changes(), s.pages) : [];
  });

  protected readonly roleOptions = computed<EntityOption[]>(() => [
    { id: AUTO, label: 'Automatic', hint: 'The first role with its own sidebar, else the company sidebar' },
    ...(this.state()?.roles ?? []).map((r) => ({ id: r.id, label: r.name, hint: r.hasOwn ? 'Own sidebar' : 'Uses the company sidebar' })),
  ]);

  protected readonly pageOptions = computed<EntityOption[]>(() => {
    const s = this.state();
    return s ? addablePages(s.base, this.changes(), s.pages).map((p) => ({ id: p.key, label: p.label, hint: p.module })) : [];
  });

  protected readonly placeOptions = computed<EntityOption[]>(() => [
    ...this.rows().filter((r) => r.id).map((r) => ({ id: r.id!, label: r.label, hint: r.kind === 'folder' ? 'Folder' : 'Section' })),
    { id: OTHER, label: OTHER_PAGES, hint: 'At the bottom' },
  ]);

  protected readonly dirty = computed(() => {
    const s = this.state();
    return !!s && (s.menuRoleId !== this.menuRoleId()
      || JSON.stringify([s.changes.hide, s.changes.add.map((a) => [a.key, a.under ?? null])])
        !== JSON.stringify([this.hide(), this.add().map((a) => [a.key, a.under ?? null])]));
  });

  protected readonly summary = computed(() => {
    const h = this.hide().length, a = this.add().length;
    const parts = [h ? `${h} page(s) hidden` : '', a ? `${a} added` : '', this.menuRoleId() ? 'sidebar from a chosen role' : '']
      .filter(Boolean);
    return (parts.length ? parts.join(' · ') : 'Same as their role.') + (this.dirty() ? ' (not saved yet)' : '');
  });

  constructor() {
    effect(() => void this.load(this.userId()));
    liveRefresh([LiveTopics.users, LiveTopics.roles, LiveTopics.permissions, LiveTopics.menu], () => (this.dirty() ? undefined : this.load(this.userId())), {
      when: (e) => e.topic !== LiveTopics.users || touches(this.userId)(e),
    });
  }

  protected toggle(key: string): void {
    const added = this.add().some((a) => a.key === key);
    if (added) this.add.update((list) => list.filter((a) => a.key !== key));
    else this.hide.update((list) => (list.includes(key) ? list.filter((k) => k !== key) : [...list, key]));
  }

  protected addPage(): void {
    const key = this.newKey();
    if (!key) return;
    const place = this.newPlace();
    this.add.update((list) => [...list, { key, under: !place || place === OTHER ? null : place }]);
    this.newKey.set(null);
  }

  protected pickRole(id: string | null): void {
    this.menuRoleId.set(!id || id === AUTO ? null : id);
  }

  protected reset(): void {
    this.menuRoleId.set(null);
    this.hide.set([]);
    this.add.set([]);
  }

  protected async save(): Promise<void> {
    this.pending.set(true);
    this.error.set(null);
    try {
      this.apply(await firstValueFrom(this.api.setUserMenu(this.userId(), this.menuRoleId(), this.changes())));
      toast.success('Sidebar saved. It applies at once.');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected apply(state: UserMenu): void {
    this.state.set(state);
    this.menuRoleId.set(state.menuRoleId);
    this.hide.set([...state.changes.hide]);
    this.add.set(state.changes.add.map((a) => ({ ...a })));
  }

  private async load(userId: string): Promise<void> {
    try {
      this.apply(await firstValueFrom(this.api.userMenu(userId)));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
