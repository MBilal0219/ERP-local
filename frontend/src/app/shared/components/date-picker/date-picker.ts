import { booleanAttribute, ChangeDetectionStrategy, Component, computed, forwardRef, input, linkedSignal, output, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { MaskitoDirective } from '@maskito/angular';
import { MaskitoOptions } from '@maskito/core';
import { maskitoDate } from '@maskito/kit';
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

/** A local Date → "17/12/2026", the format typed into the field. */
export function formatTypedDate(date: Date): string {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${p(date.getDate())}/${p(date.getMonth() + 1)}/${date.getFullYear()}`;
}

/**
 * What a person types → a date, day first as written in Pakistan. Accepts 17/12/2026, 17-12-26, 17.12.2026,
 * 17 Dec 2026, 17-dec-26, 17/12 (this year), 17 (this month), 17122026, 171226 and 2026-12-17. Null when it is not a real day.
 */
export function parseTypedDate(text: string, today = new Date()): Date | null {
  const t = text.trim().toLowerCase();
  if (!t) return null;
  let d: number, m: number, y: number;
  let r: RegExpExecArray | null;
  if ((r = /^(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})$/.exec(t))) {
    [y, m, d] = [Number(r[1]), Number(r[2]), Number(r[3])];
  } else if ((r = /^(\d{1,2})[\s\-/.,]+([a-z]{3,})[\s\-/.,]*(\d{2}|\d{4})?$/.exec(t))) {
    const i = MONTHS.findIndex((x) => r![2].startsWith(x.toLowerCase()));
    if (i < 0) return null;
    [d, m, y] = [Number(r[1]), i + 1, r[3] ? Number(r[3]) : today.getFullYear()];
  } else if ((r = /^(\d{1,2})(?:[\s\-/.]+(\d{1,2})(?:[\s\-/.]+(\d{2}|\d{4}))?)?$/.exec(t))) {
    [d, m, y] = [Number(r[1]), r[2] ? Number(r[2]) : today.getMonth() + 1, r[3] ? Number(r[3]) : today.getFullYear()];
  } else if ((r = /^(\d{2})(\d{2})(\d{2}|\d{4})$/.exec(t))) {
    [d, m, y] = [Number(r[1]), Number(r[2]), Number(r[3])];
  } else {
    return null;
  }
  if (y < 100) y += 2000;
  const date = new Date(y, m - 1, d);
  return date.getFullYear() === y && date.getMonth() === m - 1 && date.getDate() === d ? date : null;
}

/** A local Date → "17-Dec-2026", the app's date format. */
export function formatPickerDate(date: Date): string {
  return `${String(date.getDate()).padStart(2, '0')}-${MONTHS[date.getMonth()]}-${date.getFullYear()}`;
}

/**
 * The app's date field: spartan's Date Picker with its typing input, masked to dd/mm/yyyy like the browser's date
 * input (digits only, the slashes come by themselves, no day 32 or month 13). The calendar icon opens spartan's calendar.
 * The value is a plain "yyyy-MM-dd" string, the same as the API's dates.
 * Works with reactive forms (`formControlName`) or `[value]` + `(valueChange)`.
 */
@Component({
  selector: 'app-date-picker',
  imports: [HlmDatePickerImports, MaskitoDirective],
  providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => AppDatePicker), multi: true }],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <hlm-date-picker #picker [date]="date()" [minDate]="minDate()" [maxDate]="maxDate()" [disabled]="isDisabled()" captionLayout="dropdown"
      [formatDate]="typed" autoCloseOnSelect align="start" (dateChange)="pick($event)">
      <hlm-date-picker-input [maskito]="mask()" hlmDatePickerAnchor [hlmDatePickerAnchorFor]="picker.popover()" [inputId]="inputId()" [placeholder]="placeholder()"
        [parseDate]="parse" [formatInputDate]="typed" [showClear]="false" [forceInvalid]="invalid()" (focusout)="onTouched()" />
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
  readonly placeholder = input('dd/mm/yyyy');

  private readonly current = linkedSignal(() => this.value() ?? '');
  private readonly formDisabled = signal(false);

  protected readonly date = computed(() => isoToDate(this.current()));
  protected readonly minDate = computed(() => isoToDate(this.min()));
  protected readonly maxDate = computed(() => isoToDate(this.max()));
  protected readonly isDisabled = computed(() => this.disabled() || this.formDisabled());
  protected readonly mask = computed<MaskitoOptions>(() =>
    maskitoDate({ mode: 'dd/mm/yyyy', separator: '/', min: this.minDate(), max: this.maxDate() }),
  );
  protected readonly typed = formatTypedDate;
  protected readonly parse = (text: string) => parseTypedDate(text);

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
