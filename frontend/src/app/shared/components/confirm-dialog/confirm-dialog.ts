import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

export interface ConfirmOptions {
  title: string;
  description: string;
  confirmLabel?: string;
  cancelLabel?: string;
  destructive?: boolean;
}

/** Opened by ConfirmService through spartan's HlmDialogService; closes with true (confirm) or false. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [HlmButtonImports, HlmDialogImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  templateUrl: './confirm-dialog.html',
})
export class ConfirmDialog {
  private readonly ref = inject<BrnDialogRef<boolean>>(BrnDialogRef);
  protected readonly options = injectBrnDialogContext<ConfirmOptions>();

  protected close(result: boolean): void {
    this.ref.close(result);
  }
}
