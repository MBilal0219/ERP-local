import {
  AfterContentChecked, booleanAttribute, ChangeDetectionStrategy, Component, computed, contentChildren, ElementRef, forwardRef, inject, input,
  linkedSignal, output, signal,
} from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { HlmSelectImports } from '@spartan-ng/helm/select';

let nextId = 0;

/** A group of options; its label heads the group in the list (like `<optgroup>`). */
@Component({
  selector: 'app-option-group',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { hidden: '' },
  template: `<ng-content />`,
})
export class SelectOptionGroup {
  readonly label = input.required<string>();
}

/** One choice of an `app-select`: its value, and its text as the label shown in the list and on the trigger. */
@Component({
  selector: 'app-option',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { hidden: '' },
  template: `<ng-content />`,
})
export class SelectOption {
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  readonly group = inject(SelectOptionGroup, { optional: true });

  readonly value = input<unknown>('');
  readonly disabled = input(false, { transform: booleanAttribute });

  /** The option's text as rendered: `{{ u.code }}` → "Pcs". */
  text(): string {
    return (this.host.nativeElement.textContent ?? '').replace(/\s+/g, ' ').trim();
  }
}

interface Choice {
  value: unknown;
  label: string;
  disabled: boolean;
}

/**
 * The app's dropdown: spartan's Select (`hlm-select`) with the choices written as `<app-option>` children, the way
 * `<option>`s are written, so the trigger and the list show the same labels without an `itemToString` on every page.
 * Works with reactive forms (`formControlName`) or `[value]` + `(valueChange)`; `(valueChange)` fires on the user's pick.
 * An option with an empty value ("All", "None") is shown on the trigger as the placeholder.
 */
@Component({
  selector: 'app-select',
  imports: [HlmSelectImports],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => AppSelect), multi: true }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    @if (ariaLabel()) {
      <label class="sr-only" [for]="selectId()">{{ ariaLabel() }}</label>
    }
    <hlm-select [value]="current()" [disabled]="isDisabled()" [itemToString]="itemToString()" (valueChange)="pick($event)">
      <hlm-select-trigger class="w-full" [buttonId]="selectId()" [size]="size()" (focusout)="onTouched()">
        <hlm-select-value [placeholder]="placeholderText()" />
      </hlm-select-trigger>
      <hlm-select-content *hlmSelectPortal>
        @for (g of groups(); track $index) {
          @if (g.label) {
            <hlm-select-group>
              <hlm-select-label>{{ g.label }}</hlm-select-label>
              @for (c of g.choices; track $index) {
                <hlm-select-item [value]="c.value" [disabled]="c.disabled">{{ c.label }}</hlm-select-item>
              }
            </hlm-select-group>
          } @else {
            @for (c of g.choices; track $index) {
              <hlm-select-item [value]="c.value" [disabled]="c.disabled">{{ c.label }}</hlm-select-item>
            }
          }
        }
      </hlm-select-content>
    </hlm-select>
  `,
})
export class AppSelect implements ControlValueAccessor, AfterContentChecked {
  readonly value = input<unknown>(undefined);
  readonly valueChange = output<any>();   // eslint-disable-line @typescript-eslint/no-explicit-any -- same as the native select's
  readonly selectId = input(`app-select-${nextId++}`);
  readonly size = input<'default' | 'sm'>('default');
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly placeholder = input<string | null>(null);
  readonly ariaLabel = input<string | null>(null, { alias: 'aria-label' });

  private readonly options = contentChildren(SelectOption, { descendants: true });
  /** The options' texts, re-read after each check: a label may change while its value stays. */
  private readonly texts = signal<string[]>([]);
  private readonly formDisabled = signal(false);

  protected readonly current = linkedSignal(() => this.value());
  protected readonly isDisabled = computed(() => this.disabled() || this.formDisabled());

  protected readonly choices = computed<Choice[]>(() => {
    const texts = this.texts();
    return this.options().map((o, i) => ({ value: o.value(), label: texts[i] ?? o.text(), disabled: o.disabled() }));
  });

  protected readonly groups = computed(() => {
    const list: { label: string | null; choices: Choice[] }[] = [];
    this.options().forEach((o, i) => {
      const label = o.group?.label() ?? null;
      let last = list[list.length - 1];
      if (!last || last.label !== label) list.push((last = { label, choices: [] }));
      last.choices.push(this.choices()[i]);
    });
    return list;
  });

  /** A new function whenever a label changes, so the trigger shows the current text. */
  protected readonly itemToString = computed(() => {
    const choices = this.choices();
    return (value: unknown) => choices.find((c) => c.value === value)?.label ?? '';
  });

  protected readonly placeholderText = computed(
    () => this.placeholder() ?? this.choices().find((c) => c.value === '' || c.value === null)?.label ?? '',
  );

  private onChange: (value: unknown) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  ngAfterContentChecked(): void {
    const texts = this.options().map((o) => o.text());
    const old = this.texts();
    if (texts.length !== old.length || texts.some((t, i) => t !== old[i])) this.texts.set(texts);
  }

  protected pick(value: unknown): void {
    const next = value ?? '';   // a cleared pick reads as the empty option, as with the native select
    if (next === this.current()) return;
    this.current.set(next);
    this.onChange(next);
    this.valueChange.emit(next);
  }

  writeValue(value: unknown): void {
    this.current.set(value ?? '');
  }

  registerOnChange(fn: (value: unknown) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.formDisabled.set(disabled);
  }
}

export const SelectImports = [AppSelect, SelectOption, SelectOptionGroup] as const;
