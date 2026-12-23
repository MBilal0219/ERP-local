import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronDown, lucideFileDown, lucidePrinter, lucideStar } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { PrintChoice, PrintOptions, PrintService, PrintTarget } from '../../../core/print/print.service';
import { PrintPromptsContext, PrintPromptsDialog } from './print-prompts-dialog';

const PAPER: Record<PrintChoice['paper'], string> = { A4: 'A4', A5: 'A5', B5: 'B5', Thermal80: '80 mm', Thermal58: '58 mm' };

/**
 * Print and PDF buttons for a document (module 01d). A plain click prints the report's default template; the arrow lists
 * its other active templates (A5, receipt…). A report that asks for values (gate pass no.) asks them first. Which report
 * and templates: Administration → Reports & print, or the module's settings.
 */
@Component({
  selector: 'app-print-actions',
  imports: [NgIcon, HlmButtonImports, HlmDropdownMenuImports, HlmSpinnerImports],
  providers: [provideIcons({ lucideChevronDown, lucideFileDown, lucidePrinter, lucideStar })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'contents' },
  template: `
    <button hlmBtn variant="outline" type="button" [disabled]="busy() !== null" (click)="print(null)" data-testid="print">
      @if (busy() === 'print') {
        <hlm-spinner />
      } @else {
        <ng-icon name="lucidePrinter" />
      }
      Print
    </button>
    <button hlmBtn variant="outline" type="button" [disabled]="busy() !== null" (click)="pdf(null)" data-testid="print-pdf">
      @if (busy() === 'pdf') {
        <hlm-spinner />
      } @else {
        <ng-icon name="lucideFileDown" />
      }
      PDF
    </button>
    @if (choices().length > 1) {
      <button hlmBtn variant="outline" size="icon" type="button" [disabled]="busy() !== null" [hlmDropdownMenuTrigger]="more" align="end"
        aria-label="Other templates" data-testid="print-more">
        <ng-icon name="lucideChevronDown" />
      </button>
      <ng-template #more>
        <hlm-dropdown-menu class="w-60">
          <div hlmDropdownMenuLabel>{{ options()?.reportName }}</div>
          @for (c of choices(); track c.id) {
            <button hlmDropdownMenuItem (triggered)="print(c.id)" [attr.data-testid]="'print-' + c.id">
              <ng-icon name="lucidePrinter" /> Print · {{ c.name }}
              <span class="text-muted-foreground ms-auto flex items-center gap-1 text-xs">
                @if (c.isDefault) {
                  <ng-icon name="lucideStar" size="11" />
                }
                {{ paper[c.paper] }}
              </span>
            </button>
          }
          <div hlmDropdownMenuSeparator></div>
          @for (c of choices(); track c.id) {
            <button hlmDropdownMenuItem (triggered)="pdf(c.id)"><ng-icon name="lucideFileDown" /> PDF · {{ c.name }}</button>
          }
        </hlm-dropdown-menu>
      </ng-template>
    }
  `,
})
export class PrintActions {
  private readonly printer = inject(PrintService);
  private readonly dialogs = inject(HlmDialogService);

  readonly target = input.required<PrintTarget>();
  /** The PDF's file name (without .pdf), e.g. the document's number. */
  readonly fileName = input.required<string>();

  protected readonly paper = PAPER;
  protected readonly busy = signal<'print' | 'pdf' | null>(null);
  protected readonly options = signal<PrintOptions | null>(null);
  protected readonly choices = computed(() => this.options()?.templates ?? []);

  constructor() {
    // the report's templates and questions
    effect(() => {
      const doc = this.target().doc;
      untracked(() => {
        this.printer.options(doc).subscribe({
          next: (o) => this.options.set(o),
          error: () => this.options.set(null),
        });
      });
    });
  }

  protected async print(templateId: string | null): Promise<void> {
    const values = await this.ask('Print');
    if (values === undefined) return;
    this.busy.set('print');
    try {
      if ((await this.printer.print(this.target(), { templateId, values })) === 'blocked')
        toast.error('The browser blocked the print window. Allow pop-ups for this site.');
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }

  protected async pdf(templateId: string | null): Promise<void> {
    const values = await this.ask('Download PDF');
    if (values === undefined) return;
    this.busy.set('pdf');
    try {
      await this.printer.download(this.target(), { templateId, values }, this.fileName());
      toast.success(`${this.fileName()}.pdf downloaded`);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(null);
    }
  }

  /** The report's questions, asked in a dialog; undefined = cancelled. No questions = nothing asked. */
  private async ask(action: string): Promise<Record<string, string | null> | undefined> {
    const prompts = this.options()?.prompts ?? [];
    if (!prompts.length) return {};
    const ref = this.dialogs.open<Record<string, string | null> | undefined, PrintPromptsContext>(PrintPromptsDialog, {
      context: { title: `${this.options()?.reportName ?? 'Print'}`, prompts, action }, contentClass: 'sm:max-w-md',
    });
    return firstValueFrom(ref.closed$);
  }
}
