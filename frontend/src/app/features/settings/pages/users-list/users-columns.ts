import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ActionsCell } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell, BadgeCellValue } from '../../../../shared/components/data-grid/cells/badge-cell';
import { UserRow } from '../../data-access/settings.models';

export const USER_STATUS: Record<UserRow['status'], BadgeCellValue> = {
  Active: { text: 'Active', variant: 'success' },
  Invited: { text: 'Invited', variant: 'info' },
  Deactivated: { text: 'Deactivated', variant: 'neutral' },
};

export function userColumns(withActions: boolean): ColDef<UserRow>[] {
  const columns: ColDef<UserRow>[] = [
    { headerName: 'Name', field: 'fullName', minWidth: 160 },
    { headerName: 'Email', field: 'email', minWidth: 200 },
    {
      headerName: 'Roles',
      colId: 'roles',
      minWidth: 180,
      sortable: false,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) =>
        data?.isOwner
          ? [{ text: 'Owner', variant: 'info' }]
          : (data?.roles ?? []).map((r) => ({ text: r.name, variant: 'neutral' })),
    },
    { headerName: 'Branches', colId: 'branches', minWidth: 140, valueGetter: ({ data }) => (data?.branches ?? []).join(', ') || '—' },
    { headerName: 'Status', colId: 'status', maxWidth: 160, cellRenderer: BadgeCell, valueGetter: ({ data }) => (data ? USER_STATUS[data.status] : null) },
    { headerName: 'Last login', colId: 'lastLoginAt', maxWidth: 190, cellClass: 'bidi-ltr', valueGetter: ({ data }) => formatAppDate(data?.lastLoginAt, true) },
  ];
  if (withActions) {
    columns.push({ headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell });
  }
  return columns;
}
