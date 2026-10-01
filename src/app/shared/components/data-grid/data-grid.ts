import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { AgGridAngular } from 'ag-grid-angular';
import { AllCommunityModule, ColDef, GetRowIdFunc, ModuleRegistry, RowClickedEvent } from 'ag-grid-community';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { DirectionService } from '../../../core/theme/direction.service';
import { EmptyState } from '../empty-state/empty-state';
import { TableSkeleton } from '../table-skeleton/table-skeleton';
import { easGridTheme } from './grid-theme';

ModuleRegistry.registerModules([AllCommunityModule]);

/**
 * AG Grid wrapper (M00 §8): shared theme, RTL, and the three required list states —
 * loading (table-shaped skeleton with the real column headers), empty (projected `[empty]` actions) and error (retry).
 */
@Component({
  selector: 'app-data-grid',
  imports: [AgGridAngular, HlmButtonImports, EmptyState, TableSkeleton],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './data-grid.html',
})
export class DataGrid<T extends object> {
  readonly rows = input<T[] | null>(null);
  readonly columns = input.required<ColDef<T>[]>();
  readonly loading = input(false);
  readonly error = input<string | null>(null);
  readonly emptyTitle = input('Nothing here yet');
  readonly emptyDescription = input<string | null>(null);
  readonly rowId = input<GetRowIdFunc<T> | undefined>(undefined);
  /** Passed to cell renderers as `params.context` (e.g. row actions). */
  readonly context = input<unknown>(null);
  readonly retry = output<void>();
  readonly rowClicked = output<T>();

  protected readonly theme = easGridTheme;
  private readonly direction = inject(DirectionService);
  protected readonly rtl = computed(() => this.direction.dir() === 'rtl');
  protected readonly headers = computed(() => this.columns().map((c) => c.headerName ?? ''));
  protected readonly defaultColDef: ColDef = { sortable: true, resizable: true, suppressMovable: true, flex: 1, minWidth: 110 };

  protected onRowClicked(event: RowClickedEvent<T>): void {
    if (event.data) this.rowClicked.emit(event.data);
  }
}
