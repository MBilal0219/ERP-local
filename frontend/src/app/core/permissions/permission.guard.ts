import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { PermissionService } from './permission.service';

/** Route guard: `canActivate: [permissionGuard(Permissions.Users.View)]`. Denied → tenant home. UX only. */
export function permissionGuard(code: string): CanActivateFn {
  return () => (inject(PermissionService).has(code) ? true : inject(Router).createUrlTree(['/app']));
}
