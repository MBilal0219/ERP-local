import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideAlignCenter, lucideAlignJustify, lucideAlignLeft, lucideAlignRight, lucideBold, lucideCopy, lucideItalic, lucideTrash2, lucideUnderline,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSeparatorImports } from '@spartan-ng/helm/separator';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { HlmToggleImports } from '@spartan-ng/helm/toggle';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { SelectImports } from '../../../../shared/components/select/select';
import { AGGREGATES, FieldType, FONTS, FORMATS, placeholder, ReportElement, sampleDate } from '../reports.model';
import { ColorField } from './color-field';
import { imageDataUrl } from './image-file';

/** A field the element can show, with the group the pickers list it under. */
export interface FieldChoice {
  key: string;
  label: string;
  group: string;
  type: FieldType;
}

export interface ElementPatch {
  changes: Partial<ReportElement>;
  merge: boolean;
}

const KIND_LABELS: Record<ReportElement['type'], string> = {
  Text: 'Text', Field: 'Field', Line: 'Line', Box: 'Box', Image: 'Image', Qr: 'QR code', Barcode: 'Barcode', PageNumber: 'Page number',
};

/**
 * The right panel for the selected element: only its own options. Text: words with fields inside; Field: the value, its
 * total, format, date format, decimals, prefix and suffix; then the look (font, size, B/I/U, colour, align, direction, fill,
 * border, padding, grow), "show only if", and its place in mm.
 */
@Component({
  selector: 'app-element-props',
  imports: [
    NgIcon, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSeparatorImports, HlmSwitchImports, HlmTextareaImports, HlmToggleImports,
    HlmToggleGroupImports, HlmTooltipImports, SelectImports, ColorField,
  ],
  providers: [
    provideIcons({
      lucideAlignCenter, lucideAlignJustify, lucideAlignLeft, lucideAlignRight, lucideBold, lucideCopy, lucideItalic, lucideTrash2, lucideUnderline,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    @let e = element();
    <div class="flex items-center gap-2">
      <h3 class="text-sm font-semibold">{{ kindLabel() }}</h3>
      <button hlmBtn variant="ghost" size="icon-sm" type="button" class="ms-auto" aria-label="Duplicate" [hlmTooltip]="'Duplicate (Ctrl+D)'" (click)="duplicate.emit()">
        <ng-icon name="lucideCopy" />
      </button>
      <button hlmBtn variant="ghost" size="icon-sm" type="button" aria-label="Delete" [hlmTooltip]="'Delete (Del)'" (click)="remove.emit()" data-testid="el-delete">
        <ng-icon name="lucideTrash2" />
      </button>
    </div>

    <div hlmField>
      <label hlmFieldLabel for="el-band">Band</label>
      <app-select selectId="el-band" size="sm" [value]="bandKey()" (valueChange)="moveTo.emit($event)">
        @for (b of bands(); track b.key) {
          <app-option [value]="b.key">{{ b.label }}</app-option>
        }
      </app-select>
    </div>

    <!-- What it shows -->
    @switch (e.type) {
      @case ('Text') {
        <div hlmField>
          <label hlmFieldLabel for="el-text">Text</label>
          <textarea hlmTextarea id="el-text" rows="3" class="text-sm" [value]="e.text ?? ''" [attr.dir]="e.dir === 'Rtl' ? 'rtl' : 'auto'"
            [class.font-urdu]="e.font === 'Urdu'" (input)="text('text', $event)" (blur)="typing = null" data-testid="el-text"></textarea>
          <app-select size="sm" aria-label="Insert a field" placeholder="Insert a field…" [value]="''" (valueChange)="insert($event)">
            @for (f of fields(); track f.key) {
              <app-option-group [label]="f.group"><app-option [value]="f.key">{{ f.label }}</app-option></app-option-group>
            }
          </app-select>
        </div>
      }
      @case ('Field') {
        <div hlmField>
          <label hlmFieldLabel for="el-field">Field</label>
          <app-select selectId="el-field" size="sm" [value]="e.field ?? ''" (valueChange)="set({ field: $event || null })" data-testid="el-field">
            @for (f of fields(); track f.key) {
              <app-option-group [label]="f.group"><app-option [value]="f.key">{{ f.label }}</app-option></app-option-group>
            }
          </app-select>
        </div>
        <div class="grid grid-cols-2 gap-3">
          <div hlmField>
            <label hlmFieldLabel for="el-agg">Shows</label>
            <app-select selectId="el-agg" size="sm" [value]="e.aggregate" (valueChange)="set({ aggregate: $event })" data-testid="el-aggregate">
              @for (a of aggregates(); track a.value) {
                <app-option [value]="a.value">{{ a.label }}</app-option>
              }
            </app-select>
          </div>
          <div hlmField>
            <label hlmFieldLabel for="el-format">Format</label>
            <app-select selectId="el-format" size="sm" [value]="e.format" (valueChange)="set({ format: $event })">
              @for (f of formats; track f.value) {
                <app-option [value]="f.value">{{ f.label }}</app-option>
              }
            </app-select>
          </div>
        </div>
        @if (isDate()) {
          <div hlmField>
            <label hlmFieldLabel for="el-date">Date format</label>
            <app-select selectId="el-date" size="sm" [value]="e.dateFormat ?? ''" (valueChange)="set({ dateFormat: $event || null })" data-testid="el-date-format">
              <app-option value="">Software default · {{ sample(defaultDate()) }}</app-option>
              @for (f of dateFormats(); track f) {
                <app-option [value]="f">{{ sample(f) }}  ({{ f }})</app-option>
              }
            </app-select>
          </div>
        }
        @if (isNumber()) {
          <div class="grid grid-cols-2 gap-3">
            <div hlmField>
              <label hlmFieldLabel for="el-dec">Decimals</label>
              <input hlmInput id="el-dec" type="number" min="0" max="4" class="h-8" placeholder="Default" [value]="e.decimals ?? ''" (change)="decimals($event)" />
            </div>
            <div class="flex items-end gap-2 pb-1.5">
              <hlm-switch id="el-blank0" [checked]="e.blankZero" (checkedChange)="set({ blankZero: $event })" />
              <label hlmFieldLabel for="el-blank0">Blank when 0</label>
            </div>
          </div>
        }
        <div class="grid grid-cols-2 gap-3">
          <div hlmField>
            <label hlmFieldLabel for="el-prefix">Before</label>
            <input hlmInput id="el-prefix" class="h-8" maxlength="40" placeholder="e.g. Rs." [value]="e.prefix ?? ''" (input)="text('prefix', $event)" (blur)="typing = null" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="el-suffix">After</label>
            <input hlmInput id="el-suffix" class="h-8" maxlength="40" placeholder="e.g. /-" [value]="e.suffix ?? ''" (input)="text('suffix', $event)" (blur)="typing = null" />
          </div>
        </div>
      }
      @case ('PageNumber') {
        <div hlmField>
          <label hlmFieldLabel for="el-page">Text</label>
          <input hlmInput id="el-page" class="h-8" [value]="e.text ?? ''" (input)="text('text', $event)" (blur)="typing = null" />
          <p hlmFieldDescription>{{ pageHint }} Prints in the page's bottom margin, on the side it is placed.</p>
        </div>
      }
      @case ('Qr') {
        <div hlmField>
          <label hlmFieldLabel for="el-code">Value</label>
          <input hlmInput id="el-code" class="h-8 font-mono text-xs" [value]="e.text ?? ''" (input)="text('text', $event)" (blur)="typing = null" />
          <app-select size="sm" aria-label="Insert a field" placeholder="Insert a field…" [value]="''" (valueChange)="insert($event)">
            @for (f of fields(); track f.key) {
              <app-option-group [label]="f.group"><app-option [value]="f.key">{{ f.label }}</app-option></app-option-group>
            }
          </app-select>
        </div>
      }
      @case ('Barcode') {
        <div hlmField>
          <label hlmFieldLabel for="el-code">Value</label>
          <input hlmInput id="el-code" class="h-8 font-mono text-xs" [value]="e.text ?? ''" (input)="text('text', $event)" (blur)="typing = null" />
          <app-select size="sm" aria-label="Insert a field" placeholder="Insert a field…" [value]="''" (valueChange)="insert($event)">
            @for (f of fields(); track f.key) {
              <app-option-group [label]="f.group"><app-option [value]="f.key">{{ f.label }}</app-option></app-option-group>
            }
          </app-select>
        </div>
        <div class="flex items-center gap-3">
          <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Barcode type" [value]="e.barcode" (valueChange)="pick('barcode', $event)">
            <button hlmToggleGroupItem type="button" value="Code128">Code 128</button>
            <button hlmToggleGroupItem type="button" value="Ean13">EAN-13</button>
          </hlm-toggle-group>
          <hlm-switch id="el-showtext" [checked]="e.showText" (checkedChange)="set({ showText: $event })" />
          <label hlmFieldLabel for="el-showtext">Text under it</label>
        </div>
      }
      @case ('Image') {
        <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Picture" [value]="e.image === 'logo' ? 'logo' : 'upload'" (valueChange)="source($event)">
          <button hlmToggleGroupItem type="button" value="logo">Company logo</button>
          <button hlmToggleGroupItem type="button" value="upload">My picture</button>
        </hlm-toggle-group>
        @if (e.image !== 'logo') {
          <label hlmBtn variant="outline" size="sm" for="el-upload" class="cursor-pointer">{{ e.image ? 'Change picture' : 'Choose a picture' }}</label>
          <input id="el-upload" type="file" accept="image/png,image/jpeg,image/webp,image/gif" class="sr-only" (change)="upload($event)" />
        }
        <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Fit" [value]="e.fit" (valueChange)="pick('fit', $event)">
          <button hlmToggleGroupItem type="button" value="Contain">Fit</button>
          <button hlmToggleGroupItem type="button" value="Cover">Fill</button>
          <button hlmToggleGroupItem type="button" value="Fill">Stretch</button>
        </hlm-toggle-group>
      }
      @case ('Line') {
        <div class="flex items-center gap-2">
          <hlm-switch id="el-vertical" [checked]="e.vertical" (checkedChange)="vertical($event)" />
          <label hlmFieldLabel for="el-vertical">Vertical</label>
        </div>
      }
    }

    @if (hasText()) {
      <hlm-separator />
      <div class="grid grid-cols-[1fr_5rem] gap-3">
        <div hlmField>
          <label hlmFieldLabel for="el-font">Font</label>
          <app-select selectId="el-font" size="sm" [value]="e.font" (valueChange)="font($event)" data-testid="el-font">
            @for (f of fonts; track f.value) {
              <app-option [value]="f.value">{{ f.label }}</app-option>
            }
          </app-select>
        </div>
        <div hlmField>
          <label hlmFieldLabel for="el-size">Size (pt)</label>
          <input hlmInput id="el-size" type="number" min="5" max="72" step="0.5" class="h-8" placeholder="Theme" [value]="e.size ?? ''" (change)="size($event)" data-testid="el-size" />
        </div>
      </div>
      <div class="flex flex-wrap items-center gap-1">
        <button hlmToggle variant="outline" size="sm" type="button" aria-label="Bold" [state]="e.bold ? 'on' : 'off'" (stateChange)="set({ bold: !e.bold })" data-testid="el-bold">
          <ng-icon name="lucideBold" />
        </button>
        <button hlmToggle variant="outline" size="sm" type="button" aria-label="Italic" [state]="e.italic ? 'on' : 'off'" (stateChange)="set({ italic: !e.italic })">
          <ng-icon name="lucideItalic" />
        </button>
        <button hlmToggle variant="outline" size="sm" type="button" aria-label="Underline" [state]="e.underline ? 'on' : 'off'" (stateChange)="set({ underline: !e.underline })">
          <ng-icon name="lucideUnderline" />
        </button>
        <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Align" class="ms-auto" [value]="e.align" (valueChange)="pick('align', $event)">
          <button hlmToggleGroupItem type="button" value="Left" aria-label="Align left"><ng-icon name="lucideAlignLeft" /></button>
          <button hlmToggleGroupItem type="button" value="Center" aria-label="Centre"><ng-icon name="lucideAlignCenter" /></button>
          <button hlmToggleGroupItem type="button" value="Right" aria-label="Align right"><ng-icon name="lucideAlignRight" /></button>
          <button hlmToggleGroupItem type="button" value="Justify" aria-label="Justify"><ng-icon name="lucideAlignJustify" /></button>
        </hlm-toggle-group>
      </div>
      <div class="grid grid-cols-2 gap-3">
        <div hlmField>
          <span hlmFieldLabel>Text colour</span>
          <app-color-field label="Text colour" [value]="e.color ?? null" (changed)="set({ color: $event.value }, $event.merge)" />
        </div>
        <div hlmField>
          <span hlmFieldLabel>Direction</span>
          <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Direction" [value]="e.dir" (valueChange)="pick('dir', $event)">
            <button hlmToggleGroupItem type="button" value="Auto">Auto</button>
            <button hlmToggleGroupItem type="button" value="Ltr">LTR</button>
            <button hlmToggleGroupItem type="button" value="Rtl">RTL</button>
          </hlm-toggle-group>
        </div>
      </div>
      <div hlmField>
        <span hlmFieldLabel>Vertical position</span>
        <hlm-toggle-group type="single" variant="outline" size="sm" aria-label="Vertical position" [value]="e.vAlign" (valueChange)="pick('vAlign', $event)">
          <button hlmToggleGroupItem type="button" value="Top">Top</button>
          <button hlmToggleGroupItem type="button" value="Middle">Middle</button>
          <button hlmToggleGroupItem type="button" value="Bottom">Bottom</button>
        </hlm-toggle-group>
      </div>
      <div class="flex items-center gap-2">
        <hlm-switch id="el-grow" [checked]="e.canGrow" (checkedChange)="set({ canGrow: $event })" />
        <label hlmFieldLabel for="el-grow">Grow with long text</label>
      </div>
    }

    @if (e.type !== 'Image' && e.type !== 'Qr' && e.type !== 'Barcode') {
      <hlm-separator />
      <div class="grid grid-cols-2 gap-3">
        @if (e.type !== 'Line') {
          <div hlmField>
            <span hlmFieldLabel>Fill</span>
            <div class="flex items-center gap-1">
              <app-color-field label="Fill" [value]="e.fill ?? null" (changed)="set({ fill: $event.value }, $event.merge)" />
              @if (e.fill) {
                <button hlmBtn variant="ghost" size="sm" type="button" class="px-1.5" (click)="set({ fill: null })">None</button>
              }
            </div>
          </div>
        }
        <div hlmField>
          <span hlmFieldLabel>{{ e.type === 'Line' ? 'Colour' : 'Border colour' }}</span>
          <app-color-field label="Border colour" [value]="e.borderColor ?? null" (changed)="set({ borderColor: $event.value }, $event.merge)" />
        </div>
        <div hlmField>
          <label hlmFieldLabel for="el-border">{{ e.type === 'Line' ? 'Thickness (mm)' : 'Border (mm)' }}</label>
          <input hlmInput id="el-border" type="number" min="0" max="5" step="0.1" class="h-8" [value]="e.border" (change)="num('border', $event, 0, 5)" />
        </div>
        <div hlmField>
          <label hlmFieldLabel for="el-bstyle">Style</label>
          <app-select selectId="el-bstyle" size="sm" [value]="e.borderStyle" (valueChange)="set({ borderStyle: $event })">
            <app-option value="Solid">Solid</app-option>
            <app-option value="Dashed">Dashed</app-option>
            <app-option value="Dotted">Dotted</app-option>
          </app-select>
        </div>
        @if (e.type !== 'Line') {
          <div hlmField>
            <label hlmFieldLabel for="el-radius">Rounded (mm)</label>
            <input hlmInput id="el-radius" type="number" min="0" max="20" step="0.5" class="h-8" [value]="e.radius" (change)="num('radius', $event, 0, 20)" />
          </div>
          <div hlmField>
            <label hlmFieldLabel for="el-pad">Padding (mm)</label>
            <input hlmInput id="el-pad" type="number" min="0" max="10" step="0.5" class="h-8" [value]="e.padding" (change)="num('padding', $event, 0, 10)" />
          </div>
        }
      </div>
    }

    <hlm-separator />
    <div hlmField>
      <label hlmFieldLabel for="el-showif">Show only if</label>
      <app-select selectId="el-showif" size="sm" [value]="e.showIf ?? ''" (valueChange)="set({ showIf: $event || null })">
        <app-option value="">Always</app-option>
        @for (f of fields(); track f.key) {
          <app-option-group [label]="f.group"><app-option [value]="f.key">{{ f.label }} has a value</app-option></app-option-group>
        }
      </app-select>
    </div>

    <div class="grid grid-cols-4 gap-2">
      @for (p of places; track p) {
        <div hlmField>
          <label hlmFieldLabel class="text-xs uppercase" [for]="'el-' + p">{{ p }}</label>
          <input hlmInput type="number" step="0.5" min="0" class="h-8 px-2 tabular-nums" [id]="'el-' + p" [value]="e[p]" (change)="place(p, $event)" />
        </div>
      }
    </div>
    <p class="text-muted-foreground text-xs">Millimetres from the band's top-left. Arrow keys nudge (Shift = 5 mm).</p>
  `,
})
export class ElementProps {
  readonly element = input.required<ReportElement>();
  readonly fields = input.required<FieldChoice[]>();
  readonly bands = input.required<{ key: string; label: string }[]>();
  readonly bandKey = input.required<string>();
  /** In a row band: a running total can be shown. */
  readonly isRow = input(false);
  readonly dateFormats = input<string[]>([]);
  readonly defaultDate = input('dd-MMM-yyyy');
  readonly bandWidth = input(190);

  readonly patch = output<ElementPatch>();
  readonly moveTo = output<string>();
  readonly remove = output<void>();
  readonly duplicate = output<void>();

  protected readonly fonts = FONTS;
  protected readonly formats = FORMATS;
  protected readonly places = ['x', 'y', 'w', 'h'] as const;
  protected readonly pageHint = '{page} = this page, {pages} = all pages.';
  /** The text box being typed in: typing in one box is one undo step. */
  protected typing: string | null = null;

  protected readonly kindLabel = computed(() => {
    const e = this.element();
    return e.type === 'Text' && e.font === 'Urdu' ? 'Urdu text' : KIND_LABELS[e.type];
  });
  protected readonly aggregates = computed(() => AGGREGATES.filter((a) => a.value !== 'Running' || this.isRow() || this.element().aggregate === 'Running'));
  protected readonly hasText = computed(() => ['Text', 'Field', 'PageNumber'].includes(this.element().type));
  private readonly fieldTypeOf = computed(() => this.fields().find((f) => f.key === this.element().field)?.type ?? null);
  protected readonly isDate = computed(() => this.element().format === 'Date' || (this.element().format === 'Auto' && this.fieldTypeOf() === 'Date'));
  protected readonly isNumber = computed(() => {
    const f = this.element().format;
    const t = this.fieldTypeOf();
    return ['Number', 'Money', 'Qty'].includes(f) || (f === 'Auto' && (t === 'Money' || t === 'Qty' || t === 'Number')) || this.element().aggregate !== 'None';
  });

  protected sample(format: string): string {
    return sampleDate(format);
  }

  protected set(changes: Partial<ReportElement>, merge = false): void {
    this.patch.emit({ changes, merge });
  }

  protected pick<K extends keyof ReportElement>(key: K, value: unknown): void {
    if (typeof value === 'string' && value) this.set({ [key]: value } as Partial<ReportElement>);
  }

  protected text(key: 'text' | 'prefix' | 'suffix', event: Event): void {
    const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
    const merge = this.typing === key;
    this.typing = key;
    this.set({ [key]: value === '' && key !== 'text' ? null : value }, merge);
  }

  protected insert(key: unknown): void {
    if (typeof key !== 'string' || !key) return;
    const e = this.element();
    const text = e.text ?? '';
    this.set({ text: text + (text && !text.endsWith(' ') ? ' ' : '') + placeholder(key) });
  }

  protected font(value: unknown): void {
    if (typeof value !== 'string' || !value) return;
    // Urdu reads right to left; leaving Urdu goes back to automatic
    const e = this.element();
    this.set(value === 'Urdu'
      ? { font: 'Urdu', dir: 'Rtl', align: e.align === 'Left' ? 'Right' : e.align }
      : { font: value as ReportElement['font'], dir: e.font === 'Urdu' ? 'Auto' : e.dir });
  }

  protected size(event: Event): void {
    const raw = (event.target as HTMLInputElement).value.trim();
    if (!raw) return this.set({ size: null });
    const v = Number(raw);
    if (Number.isFinite(v)) this.set({ size: Math.min(72, Math.max(5, Math.round(v * 2) / 2)) });
  }

  protected decimals(event: Event): void {
    const raw = (event.target as HTMLInputElement).value.trim();
    this.set({ decimals: raw === '' ? null : Math.min(4, Math.max(0, Math.round(Number(raw)) || 0)) });
  }

  protected num(key: 'border' | 'radius' | 'padding', event: Event, min: number, max: number): void {
    const v = Number((event.target as HTMLInputElement).value);
    if (Number.isFinite(v)) this.set({ [key]: Math.min(max, Math.max(min, Math.round(v * 10) / 10)) });
  }

  protected place(key: 'x' | 'y' | 'w' | 'h', event: Event): void {
    const v = Number((event.target as HTMLInputElement).value);
    if (!Number.isFinite(v)) return;
    const e = this.element();
    const width = this.bandWidth();
    const r = (n: number) => Math.round(n * 100) / 100;
    if (key === 'x') this.set({ x: r(Math.min(Math.max(0, v), Math.max(0, width - e.w))) });
    else if (key === 'w') this.set({ w: r(Math.min(Math.max(1, v), width - e.x)) });
    else if (key === 'y') this.set({ y: r(Math.max(0, v)) });
    else this.set({ h: r(Math.max(e.type === 'Line' ? 0.1 : 1, v)) });
  }

  protected vertical(on: boolean): void {
    const e = this.element();
    this.set(on ? { vertical: true, w: 0.5, h: Math.max(e.h, 10) } : { vertical: false, w: Math.max(e.w, 20), h: 0.3 });
  }

  protected source(value: unknown): void {
    if (value === 'logo') this.set({ image: 'logo' });
    else if (value === 'upload' && this.element().image === 'logo') this.set({ image: null });
  }

  protected async upload(event: Event): Promise<void> {
    const box = event.target as HTMLInputElement;
    const file = box.files?.[0];
    box.value = '';
    if (!file) return;
    try {
      this.set({ image: await imageDataUrl(file) });
      toast.success('Picture added');
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'Could not read the picture');
    }
  }
}
