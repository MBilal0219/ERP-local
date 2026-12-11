import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { Router } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCornerDownLeft, lucideSearch } from '@ng-icons/lucide';
import { BrnDialogState } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCommandImports } from '@spartan-ng/helm/command';
import { MENU_ICONS } from '../menu-icons';
import { MenuGroup, MenuItem } from '../menu.config';
import { AnimateIcon } from '../../../shared/components/animated-icon/animate-icon';

interface Hit {
  label: string;
  icon: string;
  route: string;
  /** "Accounts · Reports" */
  trail: string;
}

/**
 * Search in the top bar (nexa-bee's hive search, on spartan's command dialog): shaped like a field, opens a palette
 * of every page the user's menu holds; Ctrl/⌘ K anywhere. Phones show the magnifier alone.
 */
@Component({
  selector: 'app-search',
  imports: [AnimateIcon, NgIcon, HlmButtonImports, HlmCommandImports],
  providers: [provideIcons({ ...MENU_ICONS, lucideSearch, lucideCornerDownLeft })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'onKey($event)' },
  template: `
    <button hlmBtn variant="outline" type="button" class="text-muted-foreground md:w-56 md:justify-start lg:w-72"
      aria-label="Search pages" [attr.aria-keyshortcuts]="mac ? 'Meta+K' : 'Control+K'" (click)="state.set('open')">
      <ng-icon animate name="lucideSearch" />
      <span class="hidden font-normal md:inline">Search…</span>
      <kbd class="bg-muted text-foreground ms-auto hidden rounded-full border px-1.5 font-sans text-xs md:inline">{{ mac ? '⌘K' : 'Ctrl K' }}</kbd>
    </button>

    <hlm-command-dialog [state]="state()" (stateChange)="state.set($event)" title="Search" description="Go to any page"
      dialogContentClass="sm:max-w-lg w-[calc(100vw-2rem)]">
      <hlm-command>
        <hlm-command-input placeholder="Search pages…" />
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
        </hlm-command-list>
        <div *hlmCommandEmptyState hlmCommandEmpty>No pages found.</div>
      </hlm-command>
    </hlm-command-dialog>
  `,
})
export class AppSearch {
  private readonly router = inject(Router);

  readonly groups = input.required<MenuGroup[]>();

  protected readonly state = signal<BrnDialogState>('closed');
  protected readonly mac = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

  protected readonly grouped = computed(() =>
    this.groups()
      .map((g) => ({ label: g.label, hits: g.items.flatMap((item) => this.flatten(item, g.label)) }))
      .filter((g) => g.hits.length > 0),
  );

  protected go(hit: Hit): void {
    this.state.set('closed');
    void this.router.navigateByUrl(hit.route);
  }

  protected onKey(event: KeyboardEvent): void {
    if (event.key.toLowerCase() === 'k' && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.state.update((s) => (s === 'open' ? 'closed' : 'open'));
    }
  }

  private flatten(item: MenuItem, trail: string): Hit[] {
    if (item.children?.length) return item.children.flatMap((c) => this.flatten({ ...c, icon: c.icon || item.icon }, `${trail} · ${item.label}`));
    return item.route ? [{ label: item.label, icon: item.icon, route: item.route, trail }] : [];
  }
}
