import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { PrintPrompt } from '../../../core/print/print.service';

export interface PrintPromptsContext {
  title: string;
  prompts: PrintPrompt[];
  action: string;
}

/** The values a report asks for each time it prints (gate pass no., driver). Closes with them, or undefined (cancelled). */
@Component({
  selector: 'app-print-prompts-dialog',
  imports: [HlmButtonImports, HlmDialogImports, HlmFieldImports, HlmInputImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  template: `
    <div hlmDialogHeader>
      <h3 hlmDialogTitle class="text-lg font-semibold">{{ ctx.title }}</h3>
      <p hlmDialogDescription>These print on the document. Leave one empty to leave it out.</p>
    </div>
    <form class="flex flex-col gap-3" (submit)="$event.preventDefault(); done()">
      @for (p of ctx.prompts; track p.key; let first = $first) {
        <div hlmField>
          <label hlmFieldLabel [for]="'ask-' + p.key">{{ p.label }}</label>
          <input hlmInput [id]="'ask-' + p.key" maxlength="200" autocomplete="off" [attr.autofocus]="first ? '' : null" [value]="values()[p.key] ?? ''"
            (input)="set(p.key, $event)" [attr.data-testid]="'ask-' + p.key" />
        </div>
      }
      <div hlmDialogFooter>
        <button hlmBtn variant="outline" type="button" (click)="ref.close(undefined)">Cancel</button>
        <button hlmBtn type="submit" data-testid="ask-go">{{ ctx.action }}</button>
      </div>
    </form>
  `,
})
export class PrintPromptsDialog {
  protected readonly ref = inject<BrnDialogRef<Record<string, string | null> | undefined>>(BrnDialogRef);
  protected readonly ctx = injectBrnDialogContext<PrintPromptsContext>();
  protected readonly values = signal<Record<string, string | null>>({});

  protected set(key: string, event: Event): void {
    const v = (event.target as HTMLInputElement).value;
    this.values.update((all) => ({ ...all, [key]: v.trim() ? v : null }));
  }

  protected done(): void {
    this.ref.close(this.values());
  }
}
