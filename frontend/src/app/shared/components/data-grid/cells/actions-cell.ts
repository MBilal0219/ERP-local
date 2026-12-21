import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEllipsis } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { CellParams } from '../grid-column';

export interface RowAction {
  label: string;
  run: () => void;
  destructive?: boolean;
}

/** Grid context contract: `{ actionsFor(row): RowAction[] }` — permission filtering happens in the page. */
export interface RowActionsContext<T> {
  actionsFor(row: T): RowAction[];
}

@Component({
  selector: 'app-actions-cell',
  imports: [NgIcon, HlmButtonImports, HlmDropdownMenuImports],
  providers: [provideIcons({ lucideEllipsis })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './actions-cell.html',
})
export class ActionsCell<T> {
  readonly params = input.required<CellParams<T>>();
  protected readonly actions = computed(() => {
    const { data, context } = this.params();
    return data ? (context as RowActionsContext<T>).actionsFor(data) : [];
  });
}
