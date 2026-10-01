import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthStore } from '../data-access/auth.store';

/** EAS platform (super admin) area: requires session.type === 'platform'. */
export const platformGuard: CanActivateFn = () => {
  const store = inject(AuthStore);
  if (store.isPlatform()) return true;
  return inject(Router).createUrlTree([store.isAuthenticated() ? '/app' : '/login']);
};

/** Tenant area: platform sessions are sent to their own area. */
export const tenantGuard: CanActivateFn = () => {
  const store = inject(AuthStore);
  return store.isPlatform() ? inject(Router).createUrlTree(['/platform']) : true;
};
