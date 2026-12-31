import { afterNextRender, ChangeDetectionStrategy, Component, computed, effect, inject, Injector, input, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBanknote, lucideBookOpen, lucideBoxes, lucideCalendarDays, lucideClipboardList, lucideClock, lucideCornerDownLeft, lucideFilePen, lucideHistory,
  lucidePackage, lucideReceipt, lucideSearch, lucideShoppingCart, lucideSlidersHorizontal, lucideUndo2, lucideUserCheck, lucideUsers, lucideZap,
} from '@ng-icons/lucide';
import { BrnCommand } from '@spartan-ng/brain/command';
import { BrnDialogState } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCommandImports } from '@spartan-ng/helm/command';
import { MENU_ICONS } from '../menu-icons';
import { MenuGroup, MenuItem } from '../menu.config';
import { AnimateIcon } from '../../../shared/components/animated-icon/animate-icon';
import { SearchNavigator } from '../../../features/search/data-access/search-navigator';
import { QUICK_SEARCHES, QuickSearch } from '../../../features/search/data-access/quick-searches';
import { RecentRecord, RecentRecords } from '../../../features/search/data-access/recent-records';
import { SEARCH_KINDS, SEARCH_MIN, SearchApi, SearchHit, SearchKind } from '../../../features/search/data-access/search.api';

/** Record items carry this mark in their value: the palette's filter keeps them once there is text (the server matched them). */
const REC = '\u0001';
/** Recent and quick items: shown only while nothing is typed. */
const IDLE = '\u0002';

/** The kinds a chip can narrow the palette to. */
const CHIPS: SearchKind[] = ['sales', 'returns', 'purchases', 'vouchers', 'parties', 'products'];

/** A scanner types a whole code in a few ms a key; a person is far slower. */
const SCAN_GAP_MS = 60;

interface Hit {
  label: string;
  icon: string;
  route: string;
  /** "Accounts · Reports" */
  trail: string;
}

/**
 * Search in the top bar (nexa-bee's hive search, on spartan's command dialog): shaped like a field, opens a palette
 * of every page the user's menu holds, and the records (bills, vouchers, parties, products) that match; Ctrl/⌘ K anywhere.
 * Chips narrow it to one kind; with nothing typed it offers the records opened last and ready searches.
 * Enter on "See all", or a scan, opens a bill straight away when the text is its full number, else the search page.
 * A scan anywhere outside a field (a bill's barcode or QR) does the same. Phones show the magnifier alone.
 */
@Component({
  selector: 'app-search',
  imports: [AnimateIcon, NgIcon, HlmButtonImports, HlmCommandImports],
  providers: [provideIcons({
    ...MENU_ICONS, lucideSearch, lucideCornerDownLeft, lucideReceipt, lucideShoppingCart, lucideClipboardList, lucideBoxes, lucideBookOpen,
    lucideBanknote, lucideUsers, lucidePackage, lucideHistory, lucideZap, lucideClock, lucideCalendarDays, lucideFilePen, lucideUserCheck, lucideUndo2, lucideSlidersHorizontal,
  })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'onKey($event)' },
  template: `
    <button hlmBtn variant="outline" type="button" class="text-muted-foreground md:w-56 md:justify-start lg:w-72"
      aria-label="Search pages" [attr.aria-keyshortcuts]="mac ? 'Meta+K' : 'Control+K'" (click)="state.set('open')">
      <ng-icon animate name="lucideSearch" />
      <span class="hidden font-normal md:inline">Search…</span>
      <kbd class="bg-muted text-foreground ms-auto hidden rounded-full border px-1.5 font-sans text-xs md:inline">{{ mac ? '⌘K' : 'Ctrl K' }}</kbd>
    </button>

    <hlm-command-dialog [state]="state()" (stateChange)="setState($event)" title="Search" description="Go to any page or record"
      dialogContentClass="sm:max-w-2xl w-[calc(100vw-2rem)]">
      <hlm-command [filter]="filter" [(search)]="query">
        <!-- Header in the brand colour: a see-through field and chips in the same colour. -->
        <div class="bg-primary text-primary-foreground -mx-1 -mt-1 rounded-t-xl px-2 pt-2
          [&_[data-slot=input-group]]:bg-primary-foreground/15! [&_[data-slot=input-group]]:text-primary-foreground [&_[data-slot=input-group]]:h-10! [&_[data-slot=input-group]]:border-primary-foreground/25!
          [&_input]:placeholder:text-primary-foreground/70! [&_ng-icon]:text-primary-foreground/80!">
        <hlm-command-input placeholder="Search pages, bills, parties, products…" data-testid="search-input" />
        <div class="flex flex-wrap gap-1.5 px-1 pt-2.5 pb-3" role="group" aria-label="Look in">
          <button hlmBtn size="xs" variant="outline" type="button" [class]="chip(!kind())"
            (mousedown)="$event.preventDefault()" (click)="kind.set(null)">All</button>
          @for (k of chips; track k) {
            <button hlmBtn size="xs" variant="outline" type="button" [class]="chip(kind() === k)" [attr.data-testid]="'search-chip-' + k"
              (mousedown)="$event.preventDefault()" (click)="kind.set(kind() === k ? null : k)">
              <ng-icon [name]="kinds[k].icon" /> {{ kinds[k].label }}
            </button>
          }
        </div>
        </div>
        @if (found(); as n) {
          <div class="bg-muted/50 flex items-center gap-2 border-b px-3 py-2 text-sm" data-testid="search-found">
            <span class="flex items-baseline gap-1"><b class="tabular-nums">{{ n.toLocaleString() }}</b><span class="text-muted-foreground">result{{ n === 1 ? '' : 's' }} found</span></span>
            <button hlmBtn size="xs" variant="ghost" type="button" class="text-primary hover:text-primary ms-auto"
              (mousedown)="$event.preventDefault()" (click)="seeAll()">
              <ng-icon name="lucideSlidersHorizontal" /> Filters
            </button>
          </div>
        }
        <hlm-command-list class="max-h-96">
          @if (recent.items().length) {
            <hlm-command-group>
              <hlm-command-group-label>Recently opened</hlm-command-group-label>
              @for (r of recentShown(); track r.link) {
                <button hlmCommandItem type="button" [class]="ITEM" [value]="IDLE + r.link" (selected)="openRecent(r)">
                  <span class="flex size-7 shrink-0 items-center justify-center rounded-md" [class]="kinds[r.kind].tone"><ng-icon [name]="kinds[r.kind].icon" /></span>
                  <span class="bidi-ltr truncate font-medium">{{ r.title }}</span>
                  <span class="text-muted-foreground ms-auto truncate text-xs">{{ kinds[r.kind].label }}</span>
                </button>
              }
            </hlm-command-group>
          }
          @for (group of pages(); track group.label) {
            <hlm-command-group>
              <hlm-command-group-label>{{ group.label }}</hlm-command-group-label>
              @for (hit of group.hits; track hit.route) {
                <button hlmCommandItem type="button" [class]="ITEM" [value]="hit.trail + ' ' + hit.label" (selected)="go(hit)">
                  <span class="bg-muted text-muted-foreground group-data-selected/command-item:bg-primary/12 group-data-selected/command-item:text-primary flex size-7 shrink-0 items-center justify-center rounded-md"><ng-icon [name]="hit.icon" /></span>
                  <span class="truncate">{{ hit.label }}</span>
                  @if (hit.trail !== group.label) {
                    <span class="text-muted-foreground ms-auto truncate text-xs">{{ hit.trail }}</span>
                  }
                </button>
              }
            </hlm-command-group>
          }
          @for (group of records.value()?.groups ?? []; track group.kind) {
            <hlm-command-group>
              <hlm-command-group-label>{{ group.label }} · {{ group.count }}</hlm-command-group-label>
              @for (hit of group.hits; track hit.link) {
                <button hlmCommandItem type="button" [class]="ITEM" [value]="REC + hit.link" (selected)="openRecord(hit, group.kind)" data-testid="search-record">
                  <span class="flex size-7 shrink-0 items-center justify-center rounded-md" [class]="kinds[group.kind].tone"><ng-icon [name]="kinds[group.kind].icon" /></span>
                  <span class="bidi-ltr truncate font-medium">{{ hit.title }}</span>
                  @if (hit.subtitle) {
                    <span class="text-muted-foreground ms-auto truncate text-xs">{{ hit.subtitle }}</span>
                  }
                </button>
              }
            </hlm-command-group>
          }
          <hlm-command-group>
            <button hlmCommandItem type="button" [class]="ITEM + ' text-primary font-medium'" [value]="REC + 'all'" (selected)="seeAll()" data-testid="search-all">
              <span class="bg-primary text-primary-foreground flex size-7 shrink-0 items-center justify-center rounded-md"><ng-icon name="lucideSearch" /></span>
              <span class="truncate">See all{{ kind() ? ' ' + kinds[kind()!].label.toLowerCase() : '' }} for “{{ query().trim() }}” and filter</span>
              <ng-icon name="lucideCornerDownLeft" class="text-muted-foreground ms-auto" />
            </button>
          </hlm-command-group>
        </hlm-command-list>
        <div *hlmCommandEmptyState hlmCommandEmpty>Type at least {{ min }} letters.</div>
        <div class="bg-warning-soft flex flex-wrap items-center gap-1.5 border-t px-3 py-2.5" data-testid="search-quick">
          <span class="text-warning-text me-1 flex items-center gap-1 text-xs font-semibold"><ng-icon name="lucideZap" /> Quick searches</span>
          @for (s of quick; track s.label) {
            <button hlmBtn size="xs" variant="outline" type="button" class="bg-background hover:bg-background rounded-full"
              (mousedown)="$event.preventDefault()" (click)="pickQuick(s)">
              <ng-icon [name]="s.icon" [class]="s.tone.split(' ')[1]" /> {{ s.label }}
            </button>
          }
        </div>
        <div class="bg-primary text-primary-foreground/85 -mx-1 -mb-1 flex items-center gap-4 rounded-b-xl px-4 py-2.5 text-xs">
          <span class="flex items-center gap-1"><kbd [class]="KEY">↑</kbd><kbd [class]="KEY">↓</kbd> move</span>
          <span class="flex items-center gap-1"><kbd [class]="KEY">Enter</kbd> open</span>
          <span class="flex items-center gap-1"><kbd [class]="KEY">Esc</kbd> close</span>
          <span class="text-primary-foreground ms-auto font-medium">Scan a bill to open it</span>
        </div>
      </hlm-command>
    </hlm-command-dialog>
  `,
})
export class AppSearch {
  private readonly router = inject(Router);
  private readonly api = inject(SearchApi);
  private readonly navigator = inject(SearchNavigator);
  protected readonly recent = inject(RecentRecords);
  private readonly injector = inject(Injector);
  private readonly command = viewChild(BrnCommand);

  readonly groups = input.required<MenuGroup[]>();

  protected readonly state = signal<BrnDialogState>('closed');
  protected readonly query = signal('');
  /** A chip: the palette shows only this kind of record (and no pages). */
  protected readonly kind = signal<SearchKind | null>(null);
  protected readonly REC = REC;
  /** Every line: a soft brand tint when picked, room for its coloured icon. */
  protected readonly ITEM = 'data-selected:bg-primary/8 py-1.5 gap-3';
  /** Chips on the brand-coloured header: see-through outlines, a brighter tint when picked. */
  protected chip(on: boolean): string {
    return on
      ? 'rounded-full bg-primary-foreground/25! text-primary-foreground! border-primary-foreground/60! font-semibold hover:bg-primary-foreground/30!'
      : 'rounded-full bg-transparent! border-primary-foreground/30! text-primary-foreground/90! hover:bg-primary-foreground/15!';
  }
  protected readonly KEY = 'bg-primary-foreground/15 border-primary-foreground/30 rounded border px-1 font-sans';
  protected readonly IDLE = IDLE;
  protected readonly min = SEARCH_MIN;
  protected readonly kinds = SEARCH_KINDS;
  protected readonly chips = CHIPS;
  protected readonly quick = QUICK_SEARCHES;
  /** Pages by their label; records and "See all" once there is enough to search for; recent and quick while empty. */
  protected readonly filter = (value: string, search: string): boolean => {
    const text = search.trim();
    if (value.startsWith(IDLE)) return text === '';
    if (value.startsWith(REC)) return text.length >= SEARCH_MIN;
    return value.toLowerCase().includes(search.toLowerCase());
  };

  private readonly debounced = signal('');
  protected readonly records = rxResource({
    params: () => (this.debounced().length >= SEARCH_MIN ? { q: this.debounced(), kind: this.kind() ?? undefined } : undefined),
    stream: ({ params }) => this.api.search(params.q, params.kind ? 6 : 4, { kind: params.kind }),
  });
  /** Records found for what is typed now (none while the answer is for older text). */
  protected readonly found = computed(() => {
    const q = this.query().trim();
    if (q.length < SEARCH_MIN || q !== this.debounced()) return 0;
    return (this.records.value()?.groups ?? []).reduce((s, g) => s + g.count, 0);
  });
  protected readonly recentShown = computed(() => this.recent.items().filter((r) => !this.kind() || r.kind === this.kind()).slice(0, 5));
  private scan = { text: '', at: 0 };

  constructor() {
    effect((onCleanup) => {
      const q = this.query().trim();
      const timer = setTimeout(() => this.debounced.set(q), 200);
      onCleanup(() => clearTimeout(timer));
    });
    // Records arrive after the pages: make the first line the one Enter opens (an exact bill comes first).
    effect(() => {
      if (!this.records.value()) return;
      afterNextRender(() => this.command()?.keyManager.setFirstItemActive(), { injector: this.injector });
    });
  }

  protected readonly mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

  protected readonly grouped = computed(() =>
    this.groups()
      .map((g) => ({ label: g.label, hits: g.items.flatMap((item) => this.flatten(item, g.label)) }))
      .filter((g) => g.hits.length > 0),
  );
  protected readonly pages = computed(() => (this.kind() ? [] : this.grouped()));

  protected go(hit: Hit): void {
    this.setState('closed');
    void this.router.navigateByUrl(hit.route);
  }

  protected openRecord(hit: SearchHit, kind: SearchKind): void {
    this.recent.add(hit, kind);
    this.setState('closed');
    void this.router.navigateByUrl(hit.link);
  }

  protected openRecent(r: RecentRecord): void {
    this.setState('closed');
    void this.router.navigateByUrl(r.link);
  }

  protected pickQuick(s: QuickSearch): void {
    this.setState('closed');
    void this.navigator.list('', s.filters());
  }

  protected seeAll(): void {
    const [q, kind] = [this.query(), this.kind() ?? undefined];
    this.setState('closed');
    void this.navigator.go(q, kind);
  }

  protected setState(state: BrnDialogState): void {
    this.state.set(state);
    if (state === 'closed') {
      this.query.set('');
      this.kind.set(null);
    }
  }

  protected onKey(event: KeyboardEvent): void {
    if (event.key.toLowerCase() === 'k' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.setState(this.state() === 'open' ? 'closed' : 'open');
      return;
    }
    this.scanned(event);
  }

  /** A scanner outside any field: collect its fast keys; on its Enter, open what it read. */
  private scanned(event: KeyboardEvent): void {
    const target = event.target as HTMLElement | null;
    if (this.state() === 'open' || event.ctrlKey || event.altKey || event.metaKey
      || (target && (target.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(target.tagName)))) {
      this.scan.text = '';
      return;
    }
    const now = performance.now();
    if (now - this.scan.at > SCAN_GAP_MS) this.scan.text = '';
    this.scan.at = now;
    if (event.key === 'Enter') {
      const code = this.scan.text.trim();
      this.scan.text = '';
      // The till scans products into the bill: a stray scan there must not leave the sale.
      if (code.length >= 4 && !this.router.url.startsWith('/app/sales/pos')) {
        event.preventDefault();
        void this.navigator.go(code);
      }
    } else if (event.key.length === 1) {
      this.scan.text += event.key;
    }
  }

  private flatten(item: MenuItem, trail: string): Hit[] {
    if (item.children?.length) return item.children.flatMap((c) => this.flatten({ ...c, icon: c.icon || item.icon }, `${trail} · ${item.label}`));
    return item.route ? [{ label: item.label, icon: item.icon, route: item.route, trail }] : [];
  }
}
