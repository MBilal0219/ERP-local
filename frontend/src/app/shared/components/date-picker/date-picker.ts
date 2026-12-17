import { booleanAttribute, ChangeDetectionStrategy, Component, computed, forwardRef, input, linkedSignal, output, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { HlmDatePickerImports } from '@spartan-ng/helm/date-picker';

let nextId = 0;
const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** "2026-12-17" → a local Date at midnight (no time zone shift). */
export function isoToDate(value: string | null | undefined): Date | undefined {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(value ?? '');
  return m ? new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3])) : undefined;
}

/** A local Date → "2026-12-17". */
export function dateToIso(date: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${p(date.getMonth() + 1)}-${p(date.getDate())}`;
}

/** A local Date → "17-Dec-2026", the app's date format. */
export function formatPickerDate(date: Date): string {
  return `${String(date.getDate()).padStart(2, '0')}-${MONTHS[date.getMonth()]}-${date.getFullYear()}`;
}

/**
 * The app's date field: spartan's Date Picker (a button that opens a calendar), shown as dd-MMM-yyyy.
 * The value is a plain "yyyy-MM-dd" string, the same as the API's dates.
 * Works with reactive forms (`formControlName`) or `[value]` + `(valueChange)`.
 */
@Component({
  selector: 'app-date-picker',
  imports: [HlmDatePickerImports],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => AppDatePicker), multi: true }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <hlm-date-picker [date]="date()" [minDate]="minDate()" [maxDate]="maxDate()" [disabled]="isDisabled()" captionLayout="dropdown"
      [formatDate]="format" autoCloseOnSelect align="start" (dateChange)="pick($event)">
      <hlm-date-picker-trigger class="w-full font-normal" [buttonId]="inputId()" [forceInvalid]="invalid()" (focusout)="onTouched()">
        {{ placeholder() }}
      </hlm-date-picker-trigger>
    </hlm-date-picker>
  `,
})
export class AppDatePicker implements ControlValueAccessor {
  readonly value = input<string | null | undefined>(undefined);
  readonly valueChange = output<string>();
  readonly inputId = input(`app-date-${nextId++}`);
  readonly min = input<string | null | undefined>(null);
  readonly max = input<string | null | undefined>(null);
  readonly disabled = input(false, { transform: booleanAttribute });
  readonly invalid = input(false, { transform: booleanAttribute });
  readonly placeholder = input('Pick a date');

  private readonly current = linkedSignal(() => this.value() ?? '');
  private readonly formDisabled = signal(false);

  protected readonly date = computed(() => isoToDate(this.current()));
  protected readonly minDate = computed(() => isoToDate(this.min()));
  protected readonly maxDate = computed(() => isoToDate(this.max()));
  protected readonly isDisabled = computed(() => this.disabled() || this.formDisabled());
  protected readonly format = formatPickerDate;

  private onChange: (value: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  protected pick(date: Date | null): void {
    const next = date ? dateToIso(date) : '';
    if (next === this.current()) return;
    this.current.set(next);
    this.onChange(next);
    this.valueChange.emit(next);
  }

  writeValue(value: string | null): void {
    this.current.set(value ?? '');
  }

  registerOnChange(fn: (value: string) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(isDisabled: boolean): void {
    this.formDisabled.set(isDisabled);
  }
}
