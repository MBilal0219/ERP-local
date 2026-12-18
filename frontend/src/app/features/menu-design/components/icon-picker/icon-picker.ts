import { ChangeDetectionStrategy, Component, input, model, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronsUpDown } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCommandImports } from '@spartan-ng/helm/command';
import { HlmPopoverImports } from '@spartan-ng/helm/popover';
import { MENU_ICONS } from '../../../../core/layout/menu-icons';

/** "lucideHandCoins" → "Hand coins". */
const nameOf = (icon: string) => icon.replace(/^lucide/, '').replace(/([a-z])([A-Z0-9])/g, '$1 $2').replace(/^./, (c) => c.toUpperCase()).replace(/ (\w)/g, (m) => m.toLowerCase());

/** Searchable icon picker (popover + command) limited to the icons the sidebar registers. */
@Component({
  selector: 'app-icon-picker',
  imports: [NgIcon, HlmButtonImports, HlmCommandImports, HlmPopoverImports],
  providers: [provideIcons({ ...MENU_ICONS, lucideChevronsUpDown })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <hlm-popover [state]="open() ? 'open' : 'closed'" (stateChanged)="open.set($event === 'open')" align="start" sideOffset="4">
      <button hlmBtn hlmPopoverTrigger variant="outline" type="button" class="w-full justify-between font-normal" [id]="inputId()"
        [disabled]="disabled()" [attr.aria-label]="'Icon: ' + label(value())">
        <span class="inline-flex items-center gap-2"><ng-icon [name]="value()" size="16" />{{ label(value()) }}</span>
        <ng-icon name="lucideChevronsUpDown" class="opacity-50" />
      </button>
      <hlm-popover-content *hlmPopoverPortal="let ctx" class="w-72 gap-0 p-0">
        <hlm-command>
          <hlm-command-input placeholder="Find an icon…" />
          <hlm-command-list class="max-h-72">
            <hlm-command-group>
              @for (icon of icons; track icon) {
                <button hlmCommandItem type="button" [value]="label(icon)" (selected)="pick(icon)">
                  <ng-icon [name]="icon" size="16" />{{ label(icon) }}
                </button>
              }
            </hlm-command-group>
          </hlm-command-list>
        </hlm-command>
      </hlm-popover-content>
    </hlm-popover>
  `,
})
export class IconPicker {
  readonly value = model.required<string>();
  readonly inputId = input('icon-picker');
  readonly disabled = input(false);

  protected readonly open = signal(false);
  protected readonly icons = Object.keys(MENU_ICONS).filter((i) => i !== 'lucideChevronRight').sort();

  protected label(icon: string): string {
    return nameOf(icon);
  }

  protected pick(icon: string): void {
    this.value.set(icon);
    this.open.set(false);
  }
}
