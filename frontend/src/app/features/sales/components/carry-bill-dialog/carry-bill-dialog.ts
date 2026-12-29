import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

export type CarryChoice = 'take' | 'discard';

/** Switching between the POS screen and the table form with lines on the bill: take them along, or leave them. */
@Component({
  selector: 'app-carry-bill-dialog',
  imports: [HlmButtonImports, HlmDialogImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <hlm-dialog [state]="open() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && closed.emit()">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-md" data-testid="carry-dialog">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="pe-8 text-lg font-semibold">Take this bill to the {{ target() }}?</h3>
          <p hlmDialogDescription>
            {{ lineCount() }} {{ lineCount() === 1 ? 'line on the bill is' : 'lines on the bill are' }} not saved.{{ leftBehind() ? ' ' + leftBehind() : '' }}
          </p>
        </hlm-dialog-header>
        <hlm-dialog-footer class="gap-2">
          <button hlmBtn variant="ghost" type="button" (click)="closed.emit()">Stay here</button>
          <button hlmBtn variant="outline" type="button" class="text-destructive" (click)="chosen.emit('discard')" data-testid="carry-discard">Discard</button>
          <button hlmBtn type="button" (click)="chosen.emit('take')" data-testid="carry-take">Take it along</button>
        </hlm-dialog-footer>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class CarryBillDialog {
  readonly open = input(false);
  /** "table form" or "POS screen". */
  readonly target = input.required<string>();
  readonly lineCount = input(0);
  /** What does not travel, said in one sentence; '' = everything does. */
  readonly leftBehind = input('');
  readonly chosen = output<CarryChoice>();
  readonly closed = output<void>();
}
