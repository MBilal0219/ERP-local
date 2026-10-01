import { BadgeCellValue } from '../../../shared/components/data-grid/cells/badge-cell';
import { TenantStatus } from './platform.models';

/** Status badge used by every tenant grid (text + icon + color, never color alone). */
export function tenantStatusBadge(status: TenantStatus): BadgeCellValue {
  return { text: status, variant: status === 'Active' ? 'success' : status === 'Suspended' ? 'danger' : 'neutral' };
}
