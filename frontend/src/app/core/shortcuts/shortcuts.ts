import { DestroyRef, Directive, effect, ElementRef, inject, Injectable, input, signal } from '@angular/core';

/** One key combination, written like `mod+s`, `alt+n`, `mod+shift+z`, `?` (`mod` is Ctrl, or ⌘ on a Mac). */
export interface Shortcut {
  keys: string;
  label: string;
  /** Heading in the help dialog; defaults to "This page". */
  group?: string;
  /** Left out: only listed (the page handles the key itself). Returning false passes the key on. */
  run?: () => boolean | void;
}

const MAC = typeof navigator !== 'undefined' && /Mac|iPhone|iPad/.test(navigator.platform);

/** Every app-wide key: one keydown listener; pages add theirs while they are open, the newest first. */
@Injectable({ providedIn: 'root' })
export class Shortcuts {
  readonly mac = MAC;
  readonly helpOpen = signal(false);
  private readonly items = signal<Shortcut[]>([]);
  readonly all = this.items.asReadonly();

  constructor() {
    document.addEventListener('keydown', (e) => this.handle(e));
  }

  /** Adds shortcuts; call the returned function to take them away again. */
  add(list: Shortcut[]): () => void {
    this.items.update((x) => [...x, ...list]);
    return () => this.items.update((x) => x.filter((s) => !list.includes(s)));
  }

  private handle(e: KeyboardEvent): void {
    if (e.defaultPrevented || e.isComposing) return;
    const combo = comboOf(e);
    const typing = editable(e.target);
    // A single key (? / Esc) belongs to the field being typed in; Ctrl / Alt keys work everywhere.
    if (typing && !/^(mod|alt)\+/.test(combo)) return;
    for (const s of [...this.items()].reverse()) {
      if (s.run && s.keys === combo && s.run() !== false) {
        e.preventDefault();
        return;
      }
    }
    if (combo === 'mod+s') {
      e.preventDefault();   // never the browser's "save page"
      saveButton()?.click();
    }
  }
}

/** While the calling component lives: its shortcuts (call in a constructor). */
export function useShortcuts(list: Shortcut[]): void {
  inject(DestroyRef).onDestroy(inject(Shortcuts).add(list));
}

/** `<button appShortcut="mod+s">Save</button>`: the key presses the button, when it can be pressed and no dialog covers it. */
@Directive({ selector: '[appShortcut]', host: { '[attr.aria-keyshortcuts]': 'aria()' } })
export class ShortcutKey {
  readonly appShortcut = input.required<string>();
  /** Help dialog text; defaults to the button's own text. */
  readonly shortcutLabel = input<string>();

  private readonly el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  protected readonly aria = () => ariaOf(this.appShortcut());

  constructor() {
    const shortcuts = inject(Shortcuts);
    const el = this.el;
    const label = () => this.shortcutLabel() ?? (el.textContent ?? '').trim();
    effect((onCleanup) => {
      const s: Shortcut = { keys: this.appShortcut(), get label() { return label(); }, run: () => press(el) };
      onCleanup(shortcuts.add([s]));
    });
  }
}

/** `mod+shift+z` → ['Ctrl', 'Shift', 'Z'] (⌘ ⇧ Z on a Mac), for <kbd>. */
export function keyCaps(keys: string): string[] {
  return keys.split('+').map((k) => {
    switch (k) {
      case 'mod': return MAC ? '⌘' : 'Ctrl';
      case 'alt': return MAC ? '⌥' : 'Alt';
      case 'shift': return MAC ? '⇧' : 'Shift';
      case 'enter': return 'Enter';
      case 'escape': return 'Esc';
      case 'tab': return 'Tab';
      default: return k.length === 1 ? k.toUpperCase() : k;
    }
  });
}

function ariaOf(keys: string): string {
  return keys.split('+').map((k) => ({ mod: MAC ? 'Meta' : 'Control', alt: 'Alt', shift: 'Shift', enter: 'Enter' })[k] ?? k.toUpperCase()).join('+');
}

/** The pressed keys as `mod+alt+shift+key`. Letters and digits by position (Alt on a Mac changes e.key); Shift is left out of ? and other typed symbols. */
export function comboOf(e: KeyboardEvent): string {
  const key = /^Key[A-Z]$/.test(e.code) ? e.code.slice(3).toLowerCase() : /^Digit\d$/.test(e.code) ? e.code.slice(5) : e.key.toLowerCase();
  const symbol = key.length === 1 && !/[a-z0-9]/.test(key);
  return [e.ctrlKey || e.metaKey ? 'mod' : '', e.altKey ? 'alt' : '', e.shiftKey && !symbol ? 'shift' : '', key].filter(Boolean).join('+');
}

function editable(t: EventTarget | null): boolean {
  return t instanceof HTMLElement && (t.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(t.tagName));
}

function openDialog(): Element | null {
  const all = document.querySelectorAll('[role=dialog],[role=alertdialog]');
  return all.length ? all[all.length - 1] : null;
}

/** Clicks el if a person could: shown, enabled, and not behind an open dialog. */
function press(el: HTMLElement): boolean {
  const dialog = openDialog();
  if (!el.isConnected || el.getClientRects().length === 0 || el.matches(':disabled,[aria-disabled=true]') || (dialog && !dialog.contains(el))) return false;
  el.click();
  return true;
}

/** Ctrl+S with no Save of its own: the open dialog's submit button, else the page header's. */
function saveButton(): HTMLElement | null {
  const scope = openDialog() ?? document.querySelector('app-page-header');
  const button = scope?.querySelector<HTMLElement>('button[type=submit]:not(:disabled)');
  return button && button.getClientRects().length ? button : null;
}
