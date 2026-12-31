import { inject } from '@angular/core';
import { CanActivateFn, Router, Routes } from '@angular/router';
import { AuthStore } from '../../core/auth/data-access/auth.store';
import { guestGuard } from '../../core/auth/guards/guest.guard';

/** select-tenant only makes sense right after a multi-tenant login (pre-auth token in memory). */
const pendingSelectionGuard: CanActivateFn = () =>
  inject(AuthStore).pendingSelection() ? true : inject(Router).createUrlTree(['/login']);

/** Only right after a login with a password typed by an administrator (token in memory). */
const pendingChangeGuard: CanActivateFn = () =>
  inject(AuthStore).passwordChangePending() ? true : inject(Router).createUrlTree(['/login']);

export const AUTH_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('../../core/layout/auth-layout/auth-layout').then((m) => m.AuthLayout),
    children: [
      {
        path: 'login',
        canActivate: [guestGuard],
        title: 'Sign in · EAS ERP',
        loadComponent: () => import('./pages/login/login').then((m) => m.LoginPage),
      },
      {
        path: 'select-tenant',
        canActivate: [pendingSelectionGuard],
        title: 'Choose organization · EAS ERP',
        loadComponent: () => import('./pages/select-tenant/select-tenant').then((m) => m.SelectTenantPage),
      },
      {
        path: 'change-password-required',
        canActivate: [pendingChangeGuard],
        title: 'Choose your password · EAS ERP',
        loadComponent: () => import('./pages/first-password/first-password').then((m) => m.FirstPasswordPage),
      },
      {
        path: 'forgot-password',
        canActivate: [guestGuard],
        title: 'Forgot password · EAS ERP',
        loadComponent: () => import('./pages/forgot-password/forgot-password').then((m) => m.ForgotPasswordPage),
      },
      {
        path: 'reset-password',
        title: 'Reset password · EAS ERP',
        loadComponent: () => import('./pages/reset-password/reset-password').then((m) => m.ResetPasswordPage),
      },
      {
        path: 'accept-invite',
        title: 'Accept invitation · EAS ERP',
        loadComponent: () => import('./pages/accept-invite/accept-invite').then((m) => m.AcceptInvitePage),
      },
    ],
  },
];
