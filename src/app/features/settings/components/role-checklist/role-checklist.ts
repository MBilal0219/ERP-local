import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { Role } from '../../data-access/settings.models';

/** Checkbox list of assignable roles (the Owner role is never assignable). */
@Component({
  selector: 'app-role-checklist',
  imports: [HlmCheckboxImports, HlmFieldImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './role-checklist.html',
})
export class RoleChecklist {
  readonly roles = input.required<Role[]>();
  readonly selected = input.required<ReadonlySet<string>>();
  readonly selectedChange = output<ReadonlySet<string>>();

  protected toggle(roleId: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(roleId);
    else next.delete(roleId);
    this.selectedChange.emit(next);
  }
}
