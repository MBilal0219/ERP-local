import { booleanAttribute, ChangeDetectionStrategy, Component, computed, forwardRef, input, linkedSignal, output, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { HlmAutocompleteImports } from '@spartan-ng/helm/autocomplete';

let nextId = 0;

/**
 * Free text with suggestions (spartan Autocomplete, `hlm-autocomplete-search`): what is typed is kept; the list offers the
 * known values that match ("HBL, Meezan…", "Turning, Threading…"). Works with `formControlName` or `[value]` + `(valueChange)`.
 */
@Component({
  selector: 'app-suggest-input',
  imports: [HlmAutocompleteImports],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => SuggestInput), multi: true }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    @if (ariaLabel()) {
      <label class="sr-only" [for]="inputId()">{{ ariaLabel() }}</label>
    }
    <hlm-autocomplete-search [search]="text()" [disabled]="isDisabled()" (searchChange)="type($event)">
      <hlm-autocomplete-input [inputId]="inputId()" [placeholder]="placeholder()" [showSearch]="false" (focusout)="onTouched()" />
      <hlm-autocomplete-content *hlmAutocompletePortal>
        <div hlmAutocompleteList>
          @for (s of matches(); track s) {
            <hlm-autocomplete-item [value]="s">{{ s }}</hlm-autocomplete-item>
          }
        </div>
      </hlm-autocomplete-content>
    </hlm-autocomplete-search>
  `,
})
export class SuggestInput implements ControlValueAccessor {
  readonly suggestions = input<readonly string[]>([]);
  readonly value = input<string | null>(null);
  readonly valueChange = output<string>();
  readonly inputId = input(`app-suggest-${nextId++}`);
  readonly placeholder = input('');
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly ariaLabel = input<string | null>(null, { alias: 'aria-label' });

  protected readonly text = linkedSignal(() => this.value() ?? '');
  private readonly formDisabled = signal(false);
  protected readonly isDisabled = computed(() => this.disabled() || this.formDisabled());

  /** Suggestions that contain what is typed; all of them while the box is empty or holds one exactly. */
  protected readonly matches = computed(() => {
    const term = this.text().trim().toLowerCase();
    const all = this.suggestions();
    if (!term || all.some((s) => s.toLowerCase() === term)) return all;
    return all.filter((s) => s.toLowerCase().includes(term));
  });

  private onChange: (value: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  protected type(text: string): void {
    if (text === this.text()) return;
    this.text.set(text);
    this.onChange(text);
    this.valueChange.emit(text);
  }

  writeValue(value: string | null): void {
    this.text.set(value ?? '');
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.formDisabled.set(disabled);
  }
}
