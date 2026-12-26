import { HttpClient } from '@angular/common/http';
import { afterRenderEffect, computed, Directive, ElementRef, inject, Injectable, input, signal } from '@angular/core';
import { firstValueFrom, Observable } from 'rxjs';

/** One field of a form as the Form Designer set it; no row = as built. */
export interface FormFieldSetting {
  fieldKey: string;
  caption: string | null;
  isVisible: boolean;
  isRequired: boolean;
  /** Filled when the record is made, locked after. */
  isReadOnly: boolean;
  /** Its place among the fields of its card; null = as built. */
  sortOrder: number | null;
}

/** A field the designer can set, listed by the form that owns it. */
export interface FormFieldDef {
  key: string;
  /** The card it sits in. */
  card: string;
  label: string;
  /** Core fields (the name, the type) always show. */
  canHide: boolean;
  /** Fields with no empty state (a switch) cannot be required. */
  canRequire: boolean;
  canLock: boolean;
}

export interface FormDef {
  key: string;
  title: string;
  fields: FormFieldDef[];
}

const AS_BUILT = { caption: null, isVisible: true, isRequired: false, isReadOnly: false, sortOrder: null } as const;

@Injectable({ providedIn: 'root' })
export class FormDesignApi {
  private readonly http = inject(HttpClient);

  get(formKey: string): Observable<FormFieldSetting[]> {
    return this.http.get<FormFieldSetting[]>(`/api/form-design/${formKey}`);
  }

  save(formKey: string, fields: FormFieldSetting[]): Observable<FormFieldSetting[]> {
    return this.http.put<FormFieldSetting[]>(`/api/form-design/${formKey}`, { fields });
  }
}

/** A form's design, provided by the page that shows the form: its fields read it through [appFormField]. */
@Injectable()
export class FormDesign {
  private readonly api = inject(FormDesignApi);
  private readonly settings = signal(new Map<string, FormFieldSetting>());

  field(key: string): Omit<FormFieldSetting, 'fieldKey'> {
    return this.settings().get(key) ?? AS_BUILT;
  }

  /** Field keys and their setting, for the page to apply required / locked to its controls. */
  readonly all = computed(() => this.settings());

  async load(formKey: string): Promise<void> {
    const rows = await firstValueFrom(this.api.get(formKey)).catch(() => [] as FormFieldSetting[]);
    this.settings.set(new Map(rows.map((r) => [r.fieldKey, r])));
  }
}

/**
 * Put on a field's wrapper (the element holding its [hlmFieldLabel]): hides it, orders it within its card and swaps its
 * label for the designer's caption. Required and locked belong to the form control, so the page applies those.
 */
@Directive({
  selector: '[appFormField]',
  host: { '[class.hidden]': '!setting().isVisible', '[style.order]': 'setting().sortOrder' },
})
export class FormFieldDirective {
  readonly key = input.required<string>({ alias: 'appFormField' });
  private readonly design = inject(FormDesign);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  protected readonly setting = computed(() => this.design.field(this.key()));
  private built: string | null = null;

  constructor() {
    afterRenderEffect(() => {
      const { caption, isRequired } = this.setting();
      const label = this.host.nativeElement.querySelector('[hlmFieldLabel]');
      const text = label && [...label.childNodes].find((n) => n.nodeType === Node.TEXT_NODE && n.textContent?.trim());
      if (!label || !text) return;
      this.built ??= text.textContent!.trim();
      text.textContent = `${caption || this.built} `;
      // "(optional)" goes once the field is required; unit hints such as "(Gaz)" stay.
      label.querySelectorAll('span').forEach((s) => {
        if (s.textContent?.includes('optional')) s.classList.toggle('hidden', isRequired);
      });
    });
  }
}
