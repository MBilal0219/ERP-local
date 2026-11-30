import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { BranchStore } from './branch.store';

/** Adds X-Branch-Id (the top-bar branch) to tenant API calls; auth and platform calls never carry it. */
export const branchInterceptor: HttpInterceptorFn = (req, next) => {
  if (!req.url.startsWith('/api/') || req.url.startsWith('/api/auth/') || req.url.startsWith('/api/platform/')) return next(req);
  const branch = inject(BranchStore).selected();
  return next(branch ? req.clone({ setHeaders: { 'X-Branch-Id': branch.id } }) : req);
};
