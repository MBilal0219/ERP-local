import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEllipsis } from '@ng-icons/lucide';
import { ICellRendererAngularComp } from 'ag-grid-angular';
import { ICellRendererParams } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';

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
export class ActionsCell<T> implements ICellRendererAngularComp {
  protected readonly actions = signal<RowAction[]>([]);

  agInit(params: ICellRendererParams<T, unknown, RowActionsContext<T>>): void {
    this.actions.set(params.data ? params.context.actionsFor(params.data) : []);
  }

  refresh(params: ICellRendererParams<T, unknown, RowActionsContext<T>>): boolean {
    this.agInit(params);
    return true;
  }
}
