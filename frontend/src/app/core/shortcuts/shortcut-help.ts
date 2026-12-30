import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideKeyboard } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmKbdImports } from '@spartan-ng/helm/kbd';
import { AnimateIcon } from '../../shared/components/animated-icon/animate-icon';
import { keyCaps, Shortcut, Shortcuts, useShortcuts } from './shortcuts';

/** Keys every screen has; a page's own are added while it is open. */
const EVERYWHERE: Shortcut[] = [
  { keys: '?', label: 'Show the keyboard shortcuts', group: 'Everywhere' },
  { keys: 'mod+k', label: 'Search pages', group: 'Everywhere' },
  { keys: 'mod+s', label: 'Save the form you are on', group: 'Everywhere' },
  { keys: 'mod+z', label: 'Undo (typing, or in a designer)', group: 'Everywhere' },
  { keys: 'mod+y', label: 'Redo', group: 'Everywhere' },
  { keys: 'escape', label: 'Close a dialog, menu or list', group: 'Everywhere' },
  { keys: 'tab', label: 'Next field (Shift Tab goes back)', group: 'Everywhere' },
];

/** Top-bar keyboard button and the shortcuts dialog (also on ?). */
@Component({
  selector: 'app-shortcut-help',
  imports: [HlmScrollAreaImports, NgScrollbar, AnimateIcon, NgIcon, HlmButtonImports, HlmDialogImports, HlmKbdImports],
  providers: [provideIcons({ lucideKeyboard })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button hlmBtn variant="ghost" size="icon-sm" type="button" class="hidden md:inline-flex" aria-label="Keyboard shortcuts" aria-keyshortcuts="?"
      title="Keyboard shortcuts (?)" (click)="keys.helpOpen.set(true)" data-testid="shortcuts-open">
      <ng-icon animate name="lucideKeyboard" />
    </button>
    <hlm-dialog [state]="keys.helpOpen() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && keys.helpOpen.set(false)">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-lg">
        <hlm-dialog-header>
          <h3 hlmDialogTitle>Keyboard shortcuts</h3>
          <p hlmDialogDescription>Ctrl and Alt keys work while typing; the others when no field has the cursor.</p>
        </hlm-dialog-header>
        <ng-scrollbar hlm orientation="vertical" class="min-w-0 max-h-[60vh]"><div class="flex flex-col gap-4" data-testid="shortcuts-list">
          @for (g of groups(); track g.name) {
            <section class="flex flex-col gap-1">
              <h4 class="text-muted-foreground text-xs font-medium">{{ g.name }}</h4>
              @for (s of g.items; track s.keys) {
                <div class="flex items-center justify-between gap-4 py-1 text-sm">
                  <span>{{ s.label }}</span>
                  <span hlmKbdGroup>
                    @for (cap of caps(s.keys); track $index) {
                      <kbd hlmKbd>{{ cap }}</kbd>
                    }
                  </span>
                </div>
              }
            </section>
          }
        </div></ng-scrollbar>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class ShortcutHelp {
  protected readonly keys = inject(Shortcuts);
  protected readonly caps = keyCaps;

  /** This page first, then the rest; one row a key (the newest wins). */
  protected readonly groups = computed(() => {
    void this.keys.helpOpen();   // labels read from the buttons: fresh each time it opens
    const seen = new Set<string>();
    const rows = [...this.keys.all()].reverse().filter((s) => s.label && !seen.has(s.keys) && seen.add(s.keys)).reverse();
    const names = [...new Set(rows.map((s) => s.group ?? 'This page'))].sort((a, b) => (a === 'Everywhere' ? 1 : b === 'Everywhere' ? -1 : 0));
    return names.map((name) => ({ name, items: rows.filter((s) => (s.group ?? 'This page') === name) }));
  });

  constructor() {
    useShortcuts(EVERYWHERE.map((s) => (s.keys === '?' ? { ...s, run: () => this.keys.helpOpen.update((o) => !o) } : s)));
  }
}
