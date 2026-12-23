import { Type } from '@angular/core';

/** What a column's getters, formatters and cell components receive: the row and its value. */
export interface CellParams<T, V = any> {
  data: T | undefined;
  value: V;
  /** The grid's `context` input (e.g. row actions). */
  context: any;
}

/**
 * One column of `app-data-grid`. Kept close to the AG Grid column the lists were first written with, so a list
 * only names what it shows; the grid turns it into a TanStack column.
 */
export interface ColDef<T> {
  /** The row property shown; or use valueGetter. */
  field?: keyof T & string;
  /** Needed when there is no field (actions, computed columns). */
  colId?: string;
  headerName?: string;
  headerTooltip?: string;
  valueGetter?: (params: { data: T | undefined }) => any;
  valueFormatter?: (params: CellParams<T>) => string | null | undefined;
  /** A component with a `params` input of CellParams. */
  cellRenderer?: Type<{ params: unknown }>;
  cellClass?: string | ((params: CellParams<T>) => string);
  /** Numbers: right-aligned header and cells. */
  type?: 'rightAligned' | 'numericColumn';
  minWidth?: number;
  maxWidth?: number;
  width?: number;
  /** Default true. */
  sortable?: boolean;
  /** Ascending comparison of two values; descending is the reverse. */
  comparator?: (a: any, b: any) => number;
  tooltipField?: keyof T & string;
  tooltipValueGetter?: (params: CellParams<T>) => string | null | undefined;
  /** Starts hidden; the Columns menu can show it. */
  hide?: boolean;
}
