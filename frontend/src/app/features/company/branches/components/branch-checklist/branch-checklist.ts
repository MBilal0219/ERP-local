import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { StatusBadge } from '../../../../../shared/components/status-badge/status-badge';
import { Branch } from '../../data-access/branches.api';

/** Branches a user works in, with the one they start on after signing in. */
@Component({
  selector: 'app-branch-checklist',
  imports: [HlmButtonImports, HlmCheckboxImports, HlmFieldImports, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <fieldset hlmFieldSet>
      <legend hlmFieldLegend variant="label">Branches</legend>
      <div hlmFieldGroup class="gap-3">
        @for (b of branches(); track b.id) {
          <div hlmField orientation="horizontal">
            <hlm-checkbox [inputId]="'branch-' + b.id" [checked]="selected().has(b.id)" (checkedChange)="toggle(b.id, $event)" />
            <div hlmFieldContent>
              <label hlmFieldLabel [for]="'branch-' + b.id">{{ b.name }}</label>
              <p hlmFieldDescription>{{ b.code }}{{ b.city ? ' · ' + b.city : '' }}{{ b.isActive ? '' : ' · closed' }}</p>
            </div>
            @if (selected().has(b.id) && selected().size > 1) {
              @if (defaultId() === b.id) {
                <app-status-badge variant="info" text="Default" />
              } @else {
                <button hlmBtn variant="ghost" size="sm" type="button" (click)="defaultIdChange.emit(b.id)">Make default</button>
              }
            }
          </div>
        }
      </div>
    </fieldset>
  `,
})
export class BranchChecklist {
  readonly branches = input.required<Branch[]>();
  readonly selected = input.required<ReadonlySet<string>>();
  readonly defaultId = input<string | null>(null);
  readonly selectedChange = output<ReadonlySet<string>>();
  readonly defaultIdChange = output<string | null>();

  protected toggle(id: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(id);
    else next.delete(id);
    this.selectedChange.emit(next);
    const current = this.defaultId();
    if (!current || !next.has(current)) this.defaultIdChange.emit([...next][0] ?? null);
  }
}
