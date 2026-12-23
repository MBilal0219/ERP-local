import { ChangeDetectionStrategy, Component, computed, input, model, output, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronsUpDown, lucidePlus } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCommandImports } from '@spartan-ng/helm/command';
import { HlmPopoverImports } from '@spartan-ng/helm/popover';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { AnimateIcon } from '../animated-icon/animate-icon';

export interface EntityOption {
  id: string;
  label: string;
  hint?: string | null;
}

const CREATE = '__create__';
let nextId = 0;

/**
 * Searchable dropdown for picking a master record (spartan popover + command). With `creatable`, typing a name
 * that does not exist offers `Create "name"` inside the list — the page creates the record and sets `value`.
 */
@Component({
  selector: 'app-entity-select',
  imports: [AnimateIcon, NgIcon, HlmButtonImports, HlmCommandImports, HlmPopoverImports, HlmSpinnerImports],
  providers: [provideIcons({ lucideCheck, lucideChevronsUpDown, lucidePlus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './entity-select.html',
})
export class EntitySelect {
  readonly options = input.required<EntityOption[]>();
  readonly value = model<string | null>(null);
  /** Id of the trigger button, so a `<label for>` can point at it. */
  readonly inputId = input(`entity-select-${nextId++}`);
  readonly placeholder = input('Select…');
  readonly searchPlaceholder = input('Search…');
  /** Singular noun for the create item, e.g. "organization". */
  readonly noun = input('record');
  readonly creatable = input(false);
  /** True while the page is creating the new record. */
  readonly creating = input(false);
  readonly invalid = input(false);
  readonly create = output<string>();
  readonly touched = output<void>();

  protected readonly createValue = CREATE;
  protected readonly open = signal(false);
  protected readonly search = signal('');
  protected readonly selected = computed(() => this.options().find((o) => o.id === this.value()) ?? null);
  protected readonly term = computed(() => this.search().trim());
  protected readonly canCreate = computed(() => {
    const term = this.term().toLowerCase();
    return this.creatable() && term.length > 0 && !this.options().some((o) => o.label.toLowerCase() === term);
  });
  /** The create item always stays visible; options match on their label or hint (code, SKU, city). */
  protected readonly filter = (value: string, search: string) =>
    value === CREATE || value.toLowerCase().includes(search.trim().toLowerCase());

  protected onState(state: string): void {
    this.open.set(state === 'open');
    if (state === 'closed') {
      this.search.set('');
      this.touched.emit();
    }
  }

  protected pick(option: EntityOption): void {
    this.value.set(option.id);
    this.open.set(false);
  }

  protected requestCreate(): void {
    this.create.emit(this.term());
    this.open.set(false);
  }
}
