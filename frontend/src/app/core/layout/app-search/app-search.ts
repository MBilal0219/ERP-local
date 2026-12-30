import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBanknote, lucideBookOpen, lucideBoxes, lucideClipboardList, lucideCornerDownLeft, lucidePackage, lucideReceipt, lucideSearch, lucideShoppingCart, lucideUsers,
} from '@ng-icons/lucide';
import { BrnDialogState } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCommandImports } from '@spartan-ng/helm/command';
import { MENU_ICONS } from '../menu-icons';
import { MenuGroup, MenuItem } from '../menu.config';
import { AnimateIcon } from '../../../shared/components/animated-icon/animate-icon';
import { SearchNavigator } from '../../../features/search/data-access/search-navigator';
import { SEARCH_MIN, SearchApi, SearchKind } from '../../../features/search/data-access/search.api';

/** Record items carry this mark in their value: the palette's filter always keeps them (the server already matched them). */
const REC = '\u0001';

const KIND_ICONS: Record<SearchKind, string> = {
  sales: 'lucideReceipt', purchases: 'lucideShoppingCart', orders: 'lucideClipboardList', stock: 'lucideBoxes',
  vouchers: 'lucideBookOpen', cheques: 'lucideBanknote', parties: 'lucideUsers', products: 'lucidePackage',
};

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
 * Enter on "See all", or a scan, opens a bill straight away when the text is its full number, else the search page.
 * A scan anywhere outside a field (a bill's barcode or QR) does the same. Phones show the magnifier alone.
 */
@Component({
  selector: 'app-search',
  imports: [AnimateIcon, NgIcon, HlmButtonImports, HlmCommandImports],
  providers: [provideIcons({
    ...MENU_ICONS, lucideSearch, lucideCornerDownLeft, lucideReceipt, lucideShoppingCart, lucideClipboardList, lucideBoxes, lucideBookOpen,
    lucideBanknote, lucideUsers, lucidePackage,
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
      dialogContentClass="sm:max-w-lg w-[calc(100vw-2rem)]">
      <hlm-command [filter]="filter" [(search)]="query">
        <hlm-command-input placeholder="Search pages, bills, parties, products…" data-testid="search-input" />
        <hlm-command-list class="max-h-80">
          @for (group of grouped(); track group.label) {
            <hlm-command-group>
              <hlm-command-group-label>{{ group.label }}</hlm-command-group-label>
              @for (hit of group.hits; track hit.route) {
                <button hlmCommandItem type="button" [value]="hit.trail + ' ' + hit.label" (selected)="go(hit)">
                  <ng-icon [name]="hit.icon" />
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
                <button hlmCommandItem type="button" [value]="REC + hit.link" (selected)="openRecord(hit.link)" data-testid="search-record">
                  <ng-icon [name]="icons[group.kind]" />
                  <span class="bidi-ltr truncate font-medium">{{ hit.title }}</span>
                  @if (hit.subtitle) {
                    <span class="text-muted-foreground ms-auto truncate text-xs">{{ hit.subtitle }}</span>
                  }
                </button>
              }
            </hlm-command-group>
          }
          <hlm-command-group>
            <button hlmCommandItem type="button" [value]="REC + 'all'" (selected)="seeAll()" data-testid="search-all">
              <ng-icon name="lucideSearch" />
              <span class="truncate">See all results for “{{ query().trim() }}”</span>
              <ng-icon name="lucideCornerDownLeft" class="text-muted-foreground ms-auto" />
            </button>
          </hlm-command-group>
        </hlm-command-list>
        <div *hlmCommandEmptyState hlmCommandEmpty>No pages found.</div>
      </hlm-command>
    </hlm-command-dialog>
  `,
})
export class AppSearch {
  private readonly router = inject(Router);
  private readonly api = inject(SearchApi);
  private readonly navigator = inject(SearchNavigator);

  readonly groups = input.required<MenuGroup[]>();

  protected readonly state = signal<BrnDialogState>('closed');
  protected readonly query = signal('');
  protected readonly REC = REC;
  protected readonly icons = KIND_ICONS;
  /** Pages by their label; records and "See all" once there is enough to search for. */
  protected readonly filter = (value: string, search: string): boolean =>
    value.startsWith(REC) ? search.trim().length >= SEARCH_MIN : value.toLowerCase().includes(search.toLowerCase());

  private readonly debounced = signal('');
  protected readonly records = rxResource({
    params: () => (this.debounced().length >= SEARCH_MIN ? this.debounced() : undefined),
    stream: ({ params }) => this.api.search(params, 4),
  });
  private scan = { text: '', at: 0 };

  constructor() {
    effect((onCleanup) => {
      const q = this.query().trim();
      const timer = setTimeout(() => this.debounced.set(q), 200);
      onCleanup(() => clearTimeout(timer));
    });
  }

  protected readonly mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

  protected readonly grouped = computed(() =>
    this.groups()
      .map((g) => ({ label: g.label, hits: g.items.flatMap((item) => this.flatten(item, g.label)) }))
      .filter((g) => g.hits.length > 0),
  );

  protected go(hit: Hit): void {
    this.setState('closed');
    void this.router.navigateByUrl(hit.route);
  }

  protected openRecord(link: string): void {
    this.setState('closed');
    void this.router.navigateByUrl(link);
  }

  protected seeAll(): void {
    const q = this.query();
    this.setState('closed');
    void this.navigator.go(q);
  }

  protected setState(state: BrnDialogState): void {
    this.state.set(state);
    if (state === 'closed') this.query.set('');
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
