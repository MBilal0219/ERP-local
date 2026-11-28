import { ChangeDetectionStrategy, Component, effect, input, output, signal } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmRadioGroupImports } from '@spartan-ng/helm/radio-group';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { TenantOption } from '../../../../core/auth/data-access/auth.models';

/** Organization choice after a multi-tenant login (radio "choice cards" + Continue). */
@Component({
  selector: 'app-tenant-picker',
  imports: [HlmButtonImports, HlmFieldImports, HlmRadioGroupImports, HlmSpinnerImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './tenant-picker.html',
})
export class TenantPicker {
  readonly tenants = input.required<TenantOption[]>();
  readonly pending = input(false);
  readonly picked = output<string>();

  protected readonly selected = signal<string | null>(null);

  constructor() {
    effect(() => {
      const first = this.tenants()[0];
      if (first && this.selected() === null) this.selected.set(first.id);
    });
  }

  protected submit(): void {
    const id = this.selected();
    if (id) this.picked.emit(id);
  }
}
