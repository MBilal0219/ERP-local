import { NgComponentOutlet } from '@angular/common';
import { booleanAttribute, ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked, WritableSignal } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideArrowDown, lucideArrowUp, lucideChevronDown, lucideChevronsUpDown, lucideDownload, lucideFileSpreadsheet, lucideFileText, lucideSettings2, lucideX,
} from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import {
  Column, columnFilteringFeature, ColumnDef, columnVisibilityFeature, ColumnVisibilityState, createFilteredRowModel,
  createPaginatedRowModel, createSortedRowModel, globalFilteringFeature, injectTable, PaginationState, Row, rowPaginationFeature,
  rowSelectionFeature, RowSelectionState, rowSortingFeature, sortFn_alphanumeric, sortFn_basic, sortFn_datetime, sortFn_text, SortingState,
  tableFeatures, Updater,
} from '@tanstack/angular-table';
import { NgScrollbar } from 'ngx-scrollbar';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { EmptyState } from '../empty-state/empty-state';
import { SelectImports } from '../select/select';
import { TableSkeleton } from '../table-skeleton/table-skeleton';
import { CellParams, ColDef } from './grid-column';
import { ListExportFormat, ListExportService } from './list-export';
import { remembered } from '../../../core/layout/back-navigation';
import type { Observable } from 'rxjs';

const features = tableFeatures({
  rowSortingFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns: { alphanumeric: sortFn_alphanumeric, text: sortFn_text, basic: sortFn_basic, datetime: sortFn_datetime },
  columnFilteringFeature,
  globalFilteringFeature,
  filteredRowModel: createFilteredRowModel(),
  rowPaginationFeature,
  paginatedRowModel: createPaginatedRowModel(),
  columnVisibilityFeature,
  rowSelectionFeature,
});
type Features = typeof features;

/** A value as the cell shows it: formatted, or the text of its badges. */
export function cellText<T>(col: ColDef<T>, params: CellParams<T>): string {
  if (col.valueFormatter) return col.valueFormatter(params) ?? '';
  const v = params.value;
  if (v === null || v === undefined) return '';
  if (Array.isArray(v)) return v.map((b) => (typeof b === 'object' ? b?.text : b)).join(' ');
  return typeof v === 'object' ? String(v.text ?? '') : String(v);
}

type Density = 'compact' | 'comfortable';

/** What a user changed on a list, kept per page in this browser: row height, rows per page, hidden columns. */
interface GridPrefs { density?: Density; pageSize?: number; hidden?: ColumnVisibilityState }

const set = <S>(target: WritableSignal<S>) => (next: Updater<S>) =>
  typeof next === 'function' ? target.update(next as (old: S) => S) : target.set(next);

/**
 * The one list table (M00 §8), laid out like spartan's data table. Toolbar: Filter box, the page's own filters
 * (`[gridFilters]`), Export (Excel / PDF of the rows as shown) and View (row height, columns). Chosen rows get a bar with
 * their count, the page's bulk actions (`[gridBulk]`), export and clear; Shift+click chooses a range. Footer: "Showing
 * 1–10 of 23", rows per page, page n of m. Row height, rows per page and hidden columns are kept per page in this browser.
 * Keeps the three list states: loading (table-shaped skeleton), empty (projected `[empty]` actions) and error (retry).
 */
@Component({
  selector: 'app-data-grid',
  imports: [NgComponentOutlet, NgIcon, NgScrollbar, HlmScrollAreaImports, HlmButtonImports, HlmCheckboxImports, HlmDropdownMenuImports,
    HlmInputImports, HlmSpinnerImports, HlmTableImports, SelectImports, EmptyState, TableSkeleton],
  providers: [provideIcons({
    lucideArrowDown, lucideArrowUp, lucideChevronDown, lucideChevronsUpDown, lucideDownload, lucideFileSpreadsheet, lucideFileText, lucideSettings2, lucideX,
  })],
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
  readonly rowId = input<((params: { data: T }) => string) | undefined>(undefined);
  /** Passed to getters, formatters and cell components as `params.context` (e.g. row actions). */
  readonly context = input<unknown>(null);
  /** Rows per page. */
  readonly pageSize = input(10);
  /** The page already searches on the server: no Filter box here. */
  readonly search = input(true, { transform: booleanAttribute });
  /** A Columns menu to hide and show columns. */
  readonly columnsMenu = input(true, { transform: booleanAttribute });
  /** Row checkboxes; the chosen rows come out of selectionChange. */
  readonly selectable = input(true, { transform: booleanAttribute });
  /** The rows are one server page (the page has its own app-pager): show them all, no Previous / Next here. */
  readonly serverPaged = input(false, { transform: booleanAttribute });
  /** An Export menu: Excel or PDF of the rows as shown (all pages, filtered and sorted), or of the chosen rows. */
  readonly exportable = input(true, { transform: booleanAttribute });
  /** The file's title; default the page's title. */
  readonly exportTitle = input<string | null>(null);
  /** What the page's own filters narrow the list to ("Posted · Dec 2026"), printed under the title. */
  readonly exportSubtitle = input<string | null>(null);
  /** Server-paged lists: every row of the current filters (all pages), for Export. */
  readonly exportRows = input<(() => Promise<T[]>) | null>(null);
  /**
   * The row's detail read, started when the pointer rests on a row (like Next.js's link prefetch): it lands in the
   * read cache, so the click opens the page with its data already there.
   */
  readonly prefetch = input<((row: T) => Observable<unknown>) | null>(null);
  readonly retry = output<void>();
  readonly rowClicked = output<T>();
  readonly selectionChange = output<T[]>();

  protected readonly hasRows = computed(() => (this.rows() ?? []).length > 0);
  protected readonly headers = computed(() => this.columns().map((c) => c.headerName ?? ''));

  // Back to this list: the same search, sort and page as when it was left.
  private readonly sorting = remembered<SortingState>('grid.sort', []);
  protected readonly filter = remembered('grid.filter', '');
  protected readonly Math = Math;
  protected readonly pagination = remembered<PaginationState>('grid.page', { pageIndex: 0, pageSize: 10 });
  private readonly prefsKey = `grid:${location.pathname}`;
  private readonly prefs = signal<GridPrefs>(readPrefs(this.prefsKey));
  protected readonly density = computed<Density>(() => this.prefs().density ?? 'comfortable');
  protected readonly perPage = computed(() => this.prefs().pageSize ?? this.pageSize());
  protected readonly pageSizes = [10, 25, 50, 100];
  protected readonly exporting = signal<ListExportFormat | null>(null);
  private hoverTimer: ReturnType<typeof setTimeout> | undefined;
  private readonly warmed = new Set<T>();
  private anchor: number | null = null;   // the last row checked, for Shift+click ranges
  protected shift = false;
  private readonly exporter = inject(ListExportService);
  private readonly pageTitle = inject(Title);
  private readonly selection = signal<RowSelectionState>({});
  private readonly hidden = signal<ColumnVisibilityState | null>(this.prefs().hidden ?? null);   // null: as the columns say

  private readonly tableColumns = computed(() =>
    this.columns().map((c, i): ColumnDef<Features, T, unknown> => ({
      id: c.colId ?? c.field ?? `col${i}`,
      accessorFn: (row: T) => (c.valueGetter ? c.valueGetter({ data: row }) : c.field ? row[c.field] : undefined),
      header: c.headerName ?? '',
      enableSorting: c.sortable !== false && !!(c.field || c.valueGetter),
      sortFn: c.comparator ? (a, b, id) => c.comparator!(a.getValue(id), b.getValue(id)) : 'auto',
      enableHiding: !!c.headerName,
      enableGlobalFilter: !c.cellRenderer || !!(c.field || c.valueGetter),
      meta: c,
    } as ColumnDef<Features, T, unknown>)));

  private readonly visibility = computed<ColumnVisibilityState>(() =>
    this.hidden() ?? Object.fromEntries(this.columns().map((c, i) => [c.colId ?? c.field ?? `col${i}`, !c.hide])));

  protected readonly table = injectTable(() => ({
    features,
    columns: this.tableColumns(),
    data: this.rows() ?? [],
    getRowId: this.rowId() ? (row: T) => this.rowId()!({ data: row }) : undefined,
    state: {
      sorting: this.sorting(),
      globalFilter: this.filter(),
      pagination: this.serverPaged() ? { pageIndex: 0, pageSize: Math.max(1, (this.rows() ?? []).length) } : { ...this.pagination(), pageSize: this.perPage() },
      rowSelection: this.selection(),
      columnVisibility: this.visibility(),
    },
    onSortingChange: set(this.sorting),
    onGlobalFilterChange: (next: Updater<string>) => this.filter.set(typeof next === 'function' ? next(this.filter()) : (next ?? '')),
    onPaginationChange: set(this.pagination),
    onRowSelectionChange: (next: Updater<RowSelectionState>) => {
      set(this.selection)(next);
      const chosen = this.selection();
      this.selectionChange.emit(Object.keys(chosen).filter((id) => chosen[id]).map((id) => this.table.getRow(id, true).original));
    },
    onColumnVisibilityChange: (next: Updater<ColumnVisibilityState>) => {
      this.hidden.set(typeof next === 'function' ? next(this.visibility()) : next);
      this.savePrefs({ hidden: this.hidden()! });
    },
    sortDescFirst: false,   // every column sorts up first, numbers too
    enableRowSelection: this.selectable(),
    globalFilterFn: (row: Row<Features, T>, columnId: string, value: string) => {
      const col = this.colOf(row.getAllCells().find((c) => c.column.id === columnId)!.column);
      return cellText(col, this.params(col, row.original, row.getValue(columnId))).toLowerCase().includes(String(value).toLowerCase());
    },
  }));

  constructor() {
    // A server page is a new set of rows: what was chosen on the last page is not on this one.
    // A deleted row leaves the choice too, so "N selected" and the bulk actions only count rows still here.
    effect(() => {
      const rows = this.rows() ?? [];
      untracked(() => {
        const chosen = this.selection();
        if (!Object.keys(chosen).length) return;
        const rowId = this.rowId();
        const here = new Set(this.serverPaged() || !rowId ? [] : rows.map((data) => rowId({ data })));
        const kept = Object.fromEntries(Object.entries(chosen).filter(([id]) => here.has(id)));
        if (Object.keys(kept).length === Object.keys(chosen).length) return;
        this.selection.set(kept);
        this.selectionChange.emit(rows.filter((data) => kept[rowId?.({ data }) ?? '']));
      });
    });
  }

  /** A short rest first, so a pointer passing over the list does not read every row. */
  protected warm(row: T): void {
    const read = this.prefetch();
    clearTimeout(this.hoverTimer);
    if (!read || this.warmed.has(row)) return;
    this.hoverTimer = setTimeout(() => {
      this.warmed.add(row);
      read(row).subscribe({ error: () => undefined });
    }, 120);
  }

  protected cool(): void {
    clearTimeout(this.hoverTimer);
  }

  protected colOf(column: Column<Features, T, unknown>): ColDef<T> {
    return column.columnDef.meta as ColDef<T>;
  }

  protected params(col: ColDef<T>, data: T, value: unknown): CellParams<T> {
    return { data, value, context: this.context() };
  }

  protected text(col: ColDef<T>, params: CellParams<T>): string {
    return cellText(col, params);
  }

  protected cellClass(col: ColDef<T>, params: CellParams<T>): string {
    const own = typeof col.cellClass === 'function' ? col.cellClass(params) : (col.cellClass ?? '');
    // Long text stops at a readable width (the whole of it in the tooltip), so the number columns stay on screen.
    return `${this.end(col) ? 'text-end ' : ''}${col.maxWidth ? 'truncate ' : 'max-w-md truncate '}${own}`;
  }

  protected end(col: ColDef<T>): boolean {
    return col.type === 'rightAligned' || col.type === 'numericColumn';
  }

  protected tooltip(col: ColDef<T>, params: CellParams<T>): string | null {
    const v = col.tooltipValueGetter ? col.tooltipValueGetter(params)
      : col.tooltipField ? params.data?.[col.tooltipField]
      : col.cellRenderer ? null : cellText(col, params).length > 50 ? cellText(col, params) : null;
    return v === null || v === undefined || v === '' ? null : String(v);
  }

  protected searchFor(value: string): void {
    this.table.setGlobalFilter(value);
    this.table.setPageIndex(0);
  }

  protected setDensity(density: Density): void {
    this.savePrefs({ density });
  }

  protected setPageSize(size: number): void {
    this.savePrefs({ pageSize: size });
    this.table.setPageIndex(0);
  }

  private savePrefs(change: GridPrefs): void {
    this.prefs.update((p) => ({ ...p, ...change }));
    try { localStorage.setItem(this.prefsKey, JSON.stringify(this.prefs())); } catch { /* private mode: kept for this visit only */ }
  }

  /** A row's checkbox; with Shift held, every row between it and the last one checked on this page takes its state. */
  protected choose(row: Row<Features, T>, checked: boolean): void {
    const rows = this.table.getRowModel().rows;
    const at = rows.indexOf(row);
    if (this.shift && this.anchor !== null && this.anchor < rows.length) {
      const [from, to] = [Math.min(this.anchor, at), Math.max(this.anchor, at)];
      this.table.setRowSelection((old) => {
        const next = { ...old };
        for (const r of rows.slice(from, to + 1)) {
          if (checked) next[r.id] = true;
          else delete next[r.id];
        }
        return next;
      });
    } else row.toggleSelected(checked);
    this.anchor = at;
    this.shift = false;   // a later keyboard toggle is a single row
  }

  protected chosenCount(): number {
    return Object.values(this.selection()).filter(Boolean).length;
  }

  /** Excel or PDF of the chosen rows, else of every row as shown (all pages; a server-paged list fetches them). */
  protected async export(format: ListExportFormat, chosenOnly: boolean): Promise<void> {
    const cols = this.table.getVisibleLeafColumns().map((c) => this.colOf(c)).filter((c) => c.headerName && (c.field || c.valueGetter));
    const shown = this.table.getPrePaginatedRowModel().rows;
    this.exporting.set(format);
    try {
      const data = chosenOnly ? shown.filter((r) => r.getIsSelected()).map((r) => r.original)
        : this.exportRows() ? await this.exportRows()!() : shown.map((r) => r.original);
      const title = this.exportTitle() ?? this.pageTitle.getTitle().split(' · ')[0];
      const filter = this.filter().trim();
      const subtitle = [this.exportSubtitle(), filter ? `Search "${filter}"` : null, chosenOnly ? `${data.length} chosen rows` : null]
        .filter(Boolean).join(' · ');
      await this.exporter.download(format, {
        title,
        subtitle: subtitle || null,
        columns: cols.map((c) => ({ header: c.headerName!, number: this.end(c) })),
        rows: data.map((row) => cols.map((c) =>
          cellText(c, this.params(c, row, c.valueGetter ? c.valueGetter({ data: row }) : row[c.field!])) || null)),
      });
      toast.success(`${title}: ${data.length} rows saved as ${format === 'excel' ? 'Excel' : 'PDF'}`);
    } catch (error) {
      toastError(error);
    } finally {
      this.exporting.set(null);
    }
  }
}

function readPrefs(key: string): GridPrefs {
  try { return JSON.parse(localStorage.getItem(key) ?? '{}') as GridPrefs; } catch { return {}; }
}
