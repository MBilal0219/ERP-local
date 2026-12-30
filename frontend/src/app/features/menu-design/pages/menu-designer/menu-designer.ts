import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { CdkDrag, CdkDragDrop, CdkDragHandle, CdkDragMove, CdkDragPlaceholder, CdkDropList, moveItemInArray } from '@angular/cdk/drag-drop';
import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, OnInit, signal, untracked } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowDown, lucideArrowUp, lucideCheck, lucideEllipsis, lucideEye, lucideEyeOff, lucideFolderPlus, lucideGripVertical,
  lucideIndentDecrease, lucideIndentIncrease, lucidePlus, lucideRedo2, lucideRotateCcw, lucideSearch, lucideTriangleAlert, lucideUndo2,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmEmptyImports } from '@spartan-ng/helm/empty';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmInputGroupImports } from '@spartan-ng/helm/input-group';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { firstValueFrom } from 'rxjs';
import { problemMessage } from '../../../../core/http/problem';
import { SidebarNav } from '../../../../core/layout/app-sidebar/sidebar-nav/sidebar-nav';
import { MENU_ICONS } from '../../../../core/layout/menu-icons';
import { MenuGroup } from '../../../../core/layout/menu.config';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ChangedElsewhere } from '../../../../shared/components/changed-elsewhere/changed-elsewhere';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SettingsApi } from '../../../settings/data-access/settings.api';
import { IconPicker } from '../../components/icon-picker/icon-picker';
import { MenuDesignApi, MenuDesignEndpoints, MenuDesignMode } from '../../data-access/menu-design.api';
import { ActivatedRoute } from '@angular/router';
import { MenuCatalogPage, MenuDesignCatalog, MenuLayoutState } from '../../data-access/menu-design.models';
import {
  addFolder, addPage, addSection, allowedDepths, blockRange, indent, insertBlock, MenuRow, moveBlock, moveDown, moveInto, moveUp, outdent,
  pageUid, publishWarnings, removeBlock, targets, toLayout, toRows, TreeResult, update,
} from '../../data-access/menu-tree';
import { toastError } from '../../../../core/http/error-toast.interceptor';

/** Pixels of indent per level, in the editor and for reading the pointer while dragging. */
const INDENT = 24;
const AUTOSAVE_MS = 1000;
const HISTORY = 100;

interface Snapshot {
  rows: MenuRow[];
  hidden: string[];
}

type SaveStatus = 'idle' | 'pending' | 'saving' | 'saved' | 'error' | 'conflict';

/**
 * Administration → Sidebar design (ERP module 02b step 3). Pages on the left, the sidebar in the middle (its real width
 * and look), the selected item on the right. Drag and drop, or use each row's ⋯ menu and keys (Alt+arrows, F2, Delete)
 * for the same moves. The draft autosaves; Publish makes it live for everyone it applies to.
 */
@Component({
  selector: 'app-menu-designer-page',
  imports: [HlmScrollAreaImports, NgScrollbar, 
    CdkDrag, CdkDragHandle, CdkDragPlaceholder, CdkDropList, NgIcon, ChangedElsewhere, HlmAlertImports, HlmBadgeImports, HlmButtonImports, HlmCardImports,
    HlmDropdownMenuImports, HlmEmptyImports, HlmFieldImports, HlmInputImports, HlmInputGroupImports,
    HlmSkeletonImports, HlmSpinnerImports, HlmTooltipImports, EntitySelect, FormErrorAlert, IconPicker, PageHeader, SidebarNav,
  ],
  providers: [provideIcons({
    ...MENU_ICONS, lucideArrowDown, lucideArrowUp, lucideCheck, lucideEllipsis, lucideEye, lucideEyeOff, lucideFolderPlus,
    lucideGripVertical, lucideIndentDecrease, lucideIndentIncrease, lucidePlus, lucideRedo2, lucideRotateCcw, lucideSearch,
    lucideTriangleAlert, lucideUndo2,
  })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './menu-designer.html',
  host: { '(document:keydown)': 'shortcut($event)' },
})
export class MenuDesignerPage implements OnInit {
  private readonly menuApi = inject(MenuDesignApi);
  /** Where the designer is open (route data `menuMode`) and, on the platform, which tenant or template (`:id`). */
  private readonly route = inject(ActivatedRoute);
  protected readonly mode: MenuDesignMode = this.route.snapshot.data['menuMode'] ?? 'tenant';
  private api!: MenuDesignEndpoints;
  private readonly settings = inject(SettingsApi);
  private readonly confirm = inject(ConfirmService);
  private readonly canSeeUsers = inject(PermissionService).can(Permissions.Users.View);

  protected readonly indent = INDENT;
  protected readonly catalog = signal<MenuDesignCatalog | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly scope = signal<string>('company');
  protected readonly state = signal<MenuLayoutState | null>(null);
  protected readonly rows = signal<MenuRow[]>([]);
  protected readonly hidden = signal<string[]>([]);
  protected readonly customizing = signal(false);
  protected readonly selectedUid = signal<string | null>(null);
  protected readonly renamingUid = signal<string | null>(null);
  protected readonly search = signal('');
  protected readonly status = signal<SaveStatus>('idle');
  protected readonly busy = signal(false);
  /** Bumped after each "Move to" so the picker starts empty again. */
  protected readonly moves = signal(0);
  private readonly past = signal<Snapshot[]>([]);
  private readonly future = signal<Snapshot[]>([]);
  private saveTimer: ReturnType<typeof setTimeout> | null = null;
  private saving: Promise<void> | null = null;

  protected readonly previewAs = signal<string | null>(null);
  protected readonly preview = signal<MenuGroup[] | null>(null);
  private readonly users = signal<EntityOption[]>([]);

  /** While dragging a row: where it would land. */
  protected readonly drag = signal<{ depth: number; error: string | null } | null>(null);
  private dragIndex = 0;

  protected readonly pages = computed(() => new Map((this.catalog()?.pages ?? []).map((p) => [p.key, p])));
  protected readonly placed = computed(() => new Set(this.rows().flatMap((r) => (r.key ? [r.key] : []))));
  protected readonly hiddenSet = computed(() => new Set(this.hidden()));
  protected readonly editable = computed(() => this.scope() === 'company' || !!this.state()?.hasOwn || this.customizing());
  protected readonly canUndo = computed(() => this.past().length > 0);
  protected readonly canRedo = computed(() => this.future().length > 0);
  protected readonly selected = computed(() => this.rows().find((r) => r.uid === this.selectedUid()) ?? null);
  protected readonly selectedPage = computed(() => (this.selected()?.key ? this.pages().get(this.selected()!.key!) ?? null : null));
  protected readonly isRole = computed(() => this.scope() !== 'company');

  protected readonly scopeOptions = computed<EntityOption[]>(() => {
    const c = this.catalog();
    if (!c) return [];
    return [
      { id: 'company', label: 'Company sidebar', hint: 'Every role without its own' },
      ...c.roles.map((r) => ({ id: r.id, label: `Role: ${r.name}`, hint: r.hasOwn ? (r.hasDraft ? 'Own sidebar · draft' : 'Own sidebar') : 'Uses the company sidebar' })),
    ];
  });

  protected readonly previewOptions = computed<EntityOption[]>(() => [
    { id: 'everyone', label: 'Someone who may open every page' },
    ...(this.catalog()?.roles ?? []).map((r) => ({ id: `role:${r.id}`, label: `Role: ${r.name}` })),
    ...this.users().map((u) => ({ ...u, id: `user:${u.id}` })),
  ]);

  /** Pages column: grouped by module, filtered by the search. */
  protected readonly paletteGroups = computed(() => {
    const term = this.search().trim().toLowerCase();
    const groups = new Map<string, MenuCatalogPage[]>();
    for (const p of this.catalog()?.pages ?? []) {
      if (this.hiddenSet().has(p.key)) continue;
      if (term && !p.label.toLowerCase().includes(term) && !p.module.toLowerCase().includes(term)) continue;
      groups.set(p.module, [...(groups.get(p.module) ?? []), p]);
    }
    return [...groups.entries()].map(([module, pages]) => ({ module, pages }));
  });

  protected readonly hiddenPages = computed(() => this.hidden().map((k) => this.pages().get(k)).filter((p): p is MenuCatalogPage => !!p));

  protected readonly newCount = computed(() =>
    (this.catalog()?.pages ?? []).filter((p) => !this.placed().has(p.key) && !this.hiddenSet().has(p.key)).length);

  /** Where a row's ⋯ "Move to…" can send it. */
  protected readonly moveTargets = computed(() => {
    const s = this.selected();
    return s ? targets(this.rows(), s.kind).filter((t) => t.uid !== s.uid) : [];
  });

  protected readonly moveOptions = computed<EntityOption[]>(() =>
    this.moveTargets().map((t) => ({ id: t.uid, label: this.labelOf(t), hint: t.kind === 'folder' ? 'Folder' : 'Section' })));

  protected readonly statusText = computed(() => {
    const st = this.state();
    switch (this.status()) {
      case 'pending': case 'saving': return 'Saving draft…';
      case 'saved': return this.mode === 'template' ? `Saved ${time(st?.publishedAt)}` : `Draft saved ${time(st?.draftSavedAt)}`;
      case 'error': return 'Draft not saved';
      case 'conflict': return 'Changed by someone else';
    }
    if (this.mode === 'template') return `Saved ${time(st?.publishedAt)}`;
    if (st?.hasDraft) return `Draft · saved ${time(st.draftSavedAt)}`;
    if (st?.isPublished) return `Live since ${time(st.publishedAt)}`;
    return this.isRole() && !st?.hasOwn ? 'Uses the company sidebar' : 'Default sidebar';
  });

  protected readonly title = computed(() =>
    this.mode === 'template' ? `Sidebar template: ${this.catalog()?.companyState.name ?? ''}` : this.mode === 'platform' ? 'Company sidebar' : 'Sidebar design');

  protected readonly hasDraft = computed(() => !!this.state()?.hasDraft || this.status() === 'pending' || this.status() === 'saving');

  ngOnInit(): void {
    // The tenant or template id sits on this route or its parent (/platform/tenants/:id/sidebar).
    const id = [...this.route.snapshot.pathFromRoot].reverse().map((r) => r.paramMap.get('id')).find((x) => !!x) ?? null;
    this.api = this.menuApi.endpoints(this.mode, id);
    void this.init();
  }

  constructor() {
    // "Preview as": re-ask the server whenever the person or the rows change.
    effect((onCleanup) => {
      const who = this.previewAs();
      const rows = this.rows();
      const hidden = this.hidden();
      if (!who) {
        untracked(() => this.preview.set(null));
        return;
      }
      const timer = setTimeout(() => void this.loadPreview(who, rows, hidden), 250);
      onCleanup(() => clearTimeout(timer));
    });
    liveRefresh([LiveTopics.menu], () => this.remoteChange());
    inject(DestroyRef).onDestroy(() => void this.flush());
  }

  // ── loading ──────────────────────────────────────────────────────────────

  private async init(): Promise<void> {
    try {
      this.catalog.set(await firstValueFrom(this.api.catalog()));
      await this.loadScope('company');
      if (this.mode === 'tenant' && this.canSeeUsers()) {
        const users = await firstValueFrom(this.settings.users());
        this.users.set(users.items.filter((u) => !u.isOwner).map((u) => ({ id: u.id, label: `User: ${u.fullName}`, hint: u.email })));
      }
    } catch (error) {
      this.loadError.set(problemMessage(error));
    }
  }

  private async loadScope(scope: string): Promise<void> {
    const state = await firstValueFrom(this.api.layout(scope));
    this.scope.set(scope);
    this.customizing.set(false);
    this.applyState(state, true);
  }

  private applyState(state: MenuLayoutState, replaceRows: boolean): void {
    this.state.set(state);
    if (replaceRows) {
      this.rows.set(toRows(state.layout));
      this.hidden.set([...state.layout.hidden]);
      this.past.set([]);
      this.future.set([]);
      this.selectedUid.set(null);
      this.status.set('idle');
    }
  }

  protected async changeScope(scope: string | null): Promise<void> {
    if (!scope || scope === this.scope()) return;
    await this.flush();
    try {
      await this.loadScope(scope);
    } catch (error) {
      toastError(error);
    }
  }

  private async remoteChange(): Promise<void> {
    if (this.status() === 'pending' || this.status() === 'saving' || this.busy()) return;   // our own write
    const fresh = await firstValueFrom(this.api.catalog()).catch(() => null);
    if (fresh) this.catalog.set(fresh);
    const st = await firstValueFrom(this.api.layout(this.scope())).catch(() => null);
    if (st && st.version !== this.state()?.version) {
      if (this.past().length) this.status.set('conflict');
      else this.applyState(st, true);
    }
  }

  protected async reload(): Promise<void> {
    await this.loadScope(this.scope());
  }

  // ── editing ──────────────────────────────────────────────────────────────

  private commit(rows: MenuRow[], hidden = this.hidden(), message?: string): void {
    if (!this.editable()) return;
    this.past.update((p) => [...p.slice(-HISTORY + 1), { rows: this.rows(), hidden: this.hidden() }]);
    this.future.set([]);
    this.rows.set(rows);
    this.hidden.set(hidden);
    if (message) toast(message, { action: { label: 'Undo', onClick: () => this.undo() } });
    this.scheduleSave();
  }

  private apply(result: TreeResult, message?: string): boolean {
    if (!result.rows) {
      toast.error(result.error);
      return false;
    }
    this.commit(result.rows, this.hidden(), message);
    return true;
  }

  protected undo(): void {
    const last = this.past().at(-1);
    if (!last) return;
    this.future.update((f) => [...f, { rows: this.rows(), hidden: this.hidden() }]);
    this.past.update((p) => p.slice(0, -1));
    this.rows.set(last.rows);
    this.hidden.set(last.hidden);
    this.scheduleSave();
  }

  protected redo(): void {
    const next = this.future().at(-1);
    if (!next) return;
    this.past.update((p) => [...p, { rows: this.rows(), hidden: this.hidden() }]);
    this.future.update((f) => f.slice(0, -1));
    this.rows.set(next.rows);
    this.hidden.set(next.hidden);
    this.scheduleSave();
  }

  protected labelOf(row: MenuRow): string {
    return row.label ?? (row.key ? this.pages().get(row.key)?.label ?? row.key : '');
  }

  protected iconOf(row: MenuRow): string {
    return row.icon ?? (row.key ? this.pages().get(row.key)?.icon ?? 'lucideFileText' : 'lucideFolder');
  }

  protected index(uid: string): number {
    return this.rows().findIndex((r) => r.uid === uid);
  }

  protected moveUp(uid: string): void {
    this.apply(moveUp(this.rows(), this.index(uid)));
  }

  protected moveDown(uid: string): void {
    this.apply(moveDown(this.rows(), this.index(uid)));
  }

  protected indentRow(uid: string): void {
    this.apply(indent(this.rows(), this.index(uid)));
  }

  protected outdentRow(uid: string): void {
    this.apply(outdent(this.rows(), this.index(uid)));
  }

  protected moveTo(uid: string, parentUid: string | null): void {
    if (!parentUid) return;
    const parent = this.rows().find((r) => r.uid === parentUid);
    this.moves.update((n) => n + 1);
    this.apply(moveInto(this.rows(), this.index(uid), parentUid), `Moved into ${parent ? this.labelOf(parent) : 'place'}`);
  }

  protected addPageTo(key: string, parentUid: string | null): void {
    const parent = parentUid ? this.rows().find((r) => r.uid === parentUid) : null;
    if (this.apply(addPage(this.rows(), key, parentUid ?? this.lastSection()), `Added ${this.pages().get(key)?.label} to ${parent ? this.labelOf(parent) : 'the sidebar'}`))
      this.selectedUid.set(pageUid(key));
  }

  protected addSection(): void {
    const rows = addSection(this.rows(), 'New section');
    this.commit(rows);
    this.startRename(rows.at(-1)!.uid);
  }

  protected addFolder(sectionUid: string): void {
    const result = addFolder(this.rows(), sectionUid, 'New folder');
    if (this.apply(result)) {
      const added = result.rows!.find((r) => !this.past().at(-1)!.rows.some((x) => x.uid === r.uid))!;
      this.startRename(added.uid);
    }
  }

  protected async remove(uid: string): Promise<void> {
    const i = this.index(uid);
    const row = this.rows()[i];
    const [start, end] = blockRange(this.rows(), i);
    const inside = end - start - 1;
    if (inside > 0) {
      const ok = await this.confirm.ask({
        title: `Remove ${row.kind} "${this.labelOf(row)}"?`,
        description: `The ${inside} item(s) in it go back to the list of pages; nothing is deleted.`,
        confirmLabel: 'Remove',
        destructive: true,
      });
      if (!ok) return;
    }
    const result = removeBlock(this.rows(), i);
    this.commit(result.rows, this.hidden(), `Removed ${this.labelOf(row)}`);
    if (this.selectedUid() === uid) this.selectedUid.set(null);
  }

  protected hide(key: string): void {
    const i = this.rows().findIndex((r) => r.key === key);
    const rows = i >= 0 ? removeBlock(this.rows(), i).rows : this.rows();
    this.commit(rows, [...this.hidden().filter((k) => k !== key), key], `Hid ${this.pages().get(key)?.label}`);
  }

  protected showAgain(key: string): void {
    this.commit(this.rows(), this.hidden().filter((k) => k !== key));
  }

  protected rename(uid: string, label: string): void {
    this.renamingUid.set(null);
    const row = this.rows().find((r) => r.uid === uid);
    if (!row) return;
    const max = this.catalog()?.maxLabelLength ?? 40;
    const clean = label.trim().slice(0, max);
    const catalogName = row.key ? this.pages().get(row.key)?.label : null;
    const next = row.kind === 'page' ? (!clean || clean === catalogName ? null : clean) : clean || this.labelOf(row);
    if (next !== row.label) this.commit(update(this.rows(), uid, { label: next }));
  }

  protected setIcon(uid: string, icon: string): void {
    const row = this.rows().find((r) => r.uid === uid);
    if (!row) return;
    const catalogIcon = row.key ? this.pages().get(row.key)?.icon : null;
    this.commit(update(this.rows(), uid, { icon: row.kind === 'page' && icon === catalogIcon ? null : icon }));
  }

  protected resetPage(uid: string): void {
    this.commit(update(this.rows(), uid, { label: null, icon: null }));
  }

  protected startRename(uid: string): void {
    this.selectedUid.set(uid);
    this.renamingUid.set(uid);
    setTimeout(() => (document.getElementById(`rename-${uid}`) as HTMLInputElement | null)?.select());
  }

  protected locate(key: string): void {
    const uid = pageUid(key);
    this.selectedUid.set(uid);
    const el = document.getElementById(`row-${uid}`);
    el?.scrollIntoView({ block: 'center', behavior: matchMedia('(prefers-reduced-motion: reduce)').matches ? 'auto' : 'smooth' });
    el?.focus();
  }

  /** Alt+arrows, F2 and Delete on the focused row; Ctrl+Z / Ctrl+Y anywhere on the page. */
  protected shortcut(event: KeyboardEvent): void {
    const target = event.target as HTMLElement;
    const typing = target.closest('input, textarea, [contenteditable]');
    if ((event.ctrlKey || event.metaKey) && !typing) {
      if (event.key.toLowerCase() === 'z' && !event.shiftKey) { event.preventDefault(); this.undo(); return; }
      if (event.key.toLowerCase() === 'y' || (event.key.toLowerCase() === 'z' && event.shiftKey)) { event.preventDefault(); this.redo(); return; }
    }
    const uid = target.closest<HTMLElement>('[data-row-uid]')?.dataset['rowUid'];
    if (!uid || typing || !this.editable()) return;
    const moves: Record<string, () => void> = {
      ArrowUp: () => this.moveUp(uid), ArrowDown: () => this.moveDown(uid),
      ArrowRight: () => this.indentRow(uid), ArrowLeft: () => this.outdentRow(uid),
    };
    if (event.altKey && moves[event.key]) {
      event.preventDefault();
      moves[event.key]();
      setTimeout(() => document.getElementById(`row-${uid}`)?.focus());
    } else if (event.key === 'F2') {
      event.preventDefault();
      this.startRename(uid);
    } else if (event.key === 'Delete') {
      event.preventDefault();
      void this.remove(uid);
    }
  }

  // ── drag and drop ────────────────────────────────────────────────────────

  protected dragStarted(index: number): void {
    this.dragIndex = index;
    this.drag.set({ depth: this.rows()[index].depth, error: null });
  }

  protected sorted(index: number): void {
    this.dragIndex = index;
  }

  /** Shows where the row would land: the pointer's sideways move picks the level. */
  protected dragMoved(event: CdkDragMove<MenuRow>, from: number): void {
    const row = event.source.data;
    const order = this.rows().slice();
    moveItemInArray(order, from, this.dragIndex);
    const [start, end] = blockRange(this.rows(), from);
    const block = new Set(this.rows().slice(start, end).map((r) => r.uid));
    let p = this.dragIndex - 1;
    while (p >= 0 && block.has(order[p].uid)) p--;
    const depths = allowedDepths(p >= 0 ? order[p] : null, row.kind);
    const want = row.depth + Math.round(event.distance.x / INDENT);
    if (!depths.length) {
      this.drag.set({ depth: Math.max(0, want), error: row.kind === 'section' ? 'Sections stay on the top level' : 'Put it inside a section' });
      return;
    }
    const depth = depths.reduce((best, d) => (Math.abs(d - want) < Math.abs(best - want) ? d : best), depths[0]);
    const error = want > depth && want > 0 ? (row.kind === 'page' ? `Max ${this.catalog()?.maxDepth ?? 2} levels` : 'Folders stay on level 1') : null;
    this.drag.set({ depth, error });
  }

  protected dropOnTree(event: CdkDragDrop<MenuRow[], unknown, MenuRow | MenuCatalogPage>): void {
    this.drag.set(null);
    if (!this.editable()) return;
    if (event.previousContainer === event.container) {
      const row = event.item.data as MenuRow;
      const from = event.previousIndex;
      if (from === event.currentIndex && Math.abs(event.distance.x) < INDENT / 2) return;
      const order = this.rows().slice();
      moveItemInArray(order, from, event.currentIndex);
      const before = order[event.currentIndex + 1]?.uid ?? null;
      const want = row.depth + Math.round(event.distance.x / INDENT);
      this.apply(moveBlock(this.rows(), from, before, want), `Moved ${this.labelOf(row)}`);
      return;
    }
    const page = event.item.data as MenuCatalogPage;
    if (this.placed().has(page.key)) {
      this.locate(page.key);
      return;
    }
    const at = event.currentIndex;
    const prev = at > 0 ? this.rows()[at - 1] : null;
    const depth = allowedDepths(prev, 'page').includes(2) ? 2 : 1;
    const result = insertBlock(this.rows(), at, [{ uid: pageUid(page.key), kind: 'page', depth, key: page.key, label: null, icon: null }], depth);
    if (this.apply(result, `Added ${page.label}`)) this.selectedUid.set(pageUid(page.key));
  }

  /** A row dragged back onto the pages list leaves the sidebar. */
  protected dropOnPages(event: CdkDragDrop<unknown, MenuRow[], MenuRow | MenuCatalogPage>): void {
    this.drag.set(null);
    if (event.previousContainer === event.container) return;
    void this.remove((event.item.data as MenuRow).uid);
  }

  /** The pages list takes sidebar rows (to remove them), never its own items. */
  protected readonly sidebarRowsOnly = (drag: CdkDrag<MenuRow | MenuCatalogPage>) => 'uid' in drag.data;

  // ── saving ───────────────────────────────────────────────────────────────

  private scheduleSave(): void {
    this.status.set('pending');
    if (this.saveTimer) clearTimeout(this.saveTimer);
    this.saveTimer = setTimeout(() => void this.saveNow(), AUTOSAVE_MS);
  }

  /** Saves a pending draft right away (before publish, switching sidebar or leaving the page). */
  private async flush(): Promise<void> {
    if (this.saveTimer) {
      clearTimeout(this.saveTimer);
      this.saveTimer = null;
      await this.saveNow();
    } else if (this.saving) await this.saving;
  }

  private async saveNow(): Promise<void> {
    this.saveTimer = null;
    if (this.saving) await this.saving;
    const st = this.state();
    if (!st) return;
    this.status.set('saving');
    this.saving = (async () => {
      try {
        const saved = await firstValueFrom(this.api.saveDraft(this.scope(), toLayout(this.rows(), this.hidden()), st.version));
        this.state.set(saved);
        this.customizing.set(false);
        this.status.set(this.saveTimer ? 'pending' : 'saved');
        this.patchCatalogRole(saved);
      } catch (error) {
        const conflict = error instanceof HttpErrorResponse && error.status === 409;
        this.status.set(conflict ? 'conflict' : 'error');
        if (!conflict) toastError(error);
      } finally {
        this.saving = null;
      }
    })();
    await this.saving;
  }

  private patchCatalogRole(st: MenuLayoutState): void {
    const c = this.catalog();
    if (!c || !st.roleId) return;
    this.catalog.set({ ...c, roles: c.roles.map((r) => (r.id === st.roleId ? { ...r, hasOwn: st.hasOwn, hasDraft: st.hasDraft } : r)) });
  }

  /** Replaces the draft with the built-in sidebar (Undo brings the old one back). */
  protected startFromDefault(): void {
    const layout = this.catalog()?.defaultLayout;
    if (!layout) return;
    this.selectedUid.set(null);
    this.commit(toRows(layout), [...layout.hidden], 'Started from the default sidebar');
  }

  protected async customize(): Promise<void> {
    this.customizing.set(true);
    this.commit(this.rows().slice());   // first autosave creates the role's own sidebar from what is shown
  }

  protected async useCompany(): Promise<void> {
    const role = this.catalog()?.roles.find((r) => r.id === this.scope());
    if (!role) return;
    const ok = await this.confirm.ask({
      title: `Use the company sidebar for ${role.name}?`,
      description: 'This role\'s own sidebar (live and draft) is removed. Its people get the company sidebar at once.',
      confirmLabel: 'Use company sidebar',
      destructive: true,
    });
    if (!ok) return;
    await this.run(async () => {
      if (this.saveTimer) clearTimeout(this.saveTimer);
      this.saveTimer = null;
      const st = await firstValueFrom(this.api.useCompany(role.id));
      this.applyState(st, true);
      this.patchCatalogRole(st);
      toast.success(`${role.name} uses the company sidebar again`);
    });
  }

  protected async publish(): Promise<void> {
    await this.flush();
    if (this.status() === 'conflict' || this.status() === 'error') return;
    const warnings = publishWarnings(this.rows(), new Set([...this.placed(), ...this.hidden()]), (this.catalog()?.pages ?? []).map((p) => p.key), (r) => this.labelOf(r));
    if (warnings.length) {
      const ok = await this.confirm.ask({
        title: 'Publish with these notes?',
        description: warnings.join(' '),
        confirmLabel: 'Publish anyway',
      });
      if (!ok) return;
    }
    await this.run(async () => {
      const st = await firstValueFrom(this.api.publish(this.scope(), this.state()!.version));
      this.applyState(st, false);
      this.status.set('idle');
      this.patchCatalogRole(st);
      toast.success('Published. Open screens show the new sidebar now.');
    });
  }

  protected async discard(): Promise<void> {
    const ok = await this.confirm.ask({
      title: 'Discard the draft?',
      description: this.state()?.isPublished ? 'The sidebar goes back to what is live now.' : 'The sidebar goes back to what it was before you started.',
      confirmLabel: 'Discard',
      destructive: true,
    });
    if (!ok) return;
    await this.run(async () => {
      if (this.saveTimer) clearTimeout(this.saveTimer);
      this.saveTimer = null;
      if (this.saving) await this.saving;
      const st = await firstValueFrom(this.api.discard(this.scope(), this.state()!.version));
      this.applyState(st, true);
      this.patchCatalogRole(st);
      toast.success('Draft discarded');
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    try {
      await work();
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(false);
    }
  }

  private async loadPreview(who: string, rows: MenuRow[], hidden: string[]): Promise<void> {
    const [kind, id] = who.split(':');
    try {
      this.preview.set(await firstValueFrom(this.api.preview(toLayout(rows, hidden), kind === 'role' ? id : null, kind === 'user' ? id : null)));
    } catch (error) {
      toastError(error);
      this.previewAs.set(null);
    }
  }

  private lastSection(): string | null {
    return this.rows().filter((r) => r.kind === 'section').at(-1)?.uid ?? null;
  }

  protected sectionsAndFolders(): MenuRow[] {
    return this.rows().filter((r) => r.kind !== 'page');
  }
}

function time(iso: string | null | undefined): string {
  if (!iso) return '';
  return new Date(iso).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' });
}
