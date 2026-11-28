import { inject } from '@angular/core';
import { ActivatedRouteSnapshot, CanActivateFn, Router } from '@angular/router';
import { PermissionService } from './permission.service';

type PermissionGuard = CanActivateFn & { permission: string };

/** Route guard: `canActivate: [permissionGuard(Permissions.Users.View)]`. Denied → tenant home. UX only. */
export function permissionGuard(code: string): CanActivateFn {
  const guard: CanActivateFn = () => (inject(PermissionService).has(code) ? true : inject(Router).createUrlTree(['/app']));
  // Tagged so a live permission change can re-check the page that is already open (requiredPermissions).
  return Object.assign(guard, { permission: code }) satisfies PermissionGuard;
}

/** Permissions the currently open route chain requires (from permissionGuard), root to leaf. */
export function requiredPermissions(route: ActivatedRouteSnapshot | null): string[] {
  const codes: string[] = [];
  for (let r = route; r; r = r.firstChild) {
    for (const guard of r.routeConfig?.canActivate ?? []) {
      const code = (guard as Partial<PermissionGuard>).permission;
      if (code) codes.push(code);
    }
  }
  return codes;
}
