import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AuthStore } from '../../core/auth/data-access/auth.store';
import { guestGuard } from '../../core/auth/guards/guest.guard';
import { AuthLayout } from '../../core/layout/auth-layout/auth-layout';

/** select-tenant only makes sense right after a multi-tenant login (pre-auth token in memory). */
const pendingSelectionGuard: CanActivateFn = () =>
  inject(AuthStore).pendingSelection() ? true : inject(Router).createUrlTree(['/login']);

export const AUTH_ROUTES: Routes = [
  {
    path: '',
    component: AuthLayout,
    children: [
      {
        path: 'login',
        canActivate: [guestGuard],
        title: 'Sign in · EAS Property ERP',
        loadComponent: () => import('./pages/login/login').then((m) => m.LoginPage),
      },
      {
        path: 'select-tenant',
        canActivate: [pendingSelectionGuard],
        title: 'Choose organization · EAS Property ERP',
        loadComponent: () => import('./pages/select-tenant/select-tenant').then((m) => m.SelectTenantPage),
      },
      {
        path: 'forgot-password',
        canActivate: [guestGuard],
        title: 'Forgot password · EAS Property ERP',
        loadComponent: () => import('./pages/forgot-password/forgot-password').then((m) => m.ForgotPasswordPage),
      },
      {
        path: 'reset-password',
        title: 'Reset password · EAS Property ERP',
        loadComponent: () => import('./pages/reset-password/reset-password').then((m) => m.ResetPasswordPage),
      },
      {
        path: 'accept-invite',
        title: 'Accept invitation · EAS Property ERP',
        loadComponent: () => import('./pages/accept-invite/accept-invite').then((m) => m.AcceptInvitePage),
      },
    ],
  },
];
