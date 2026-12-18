import { Routes } from '@angular/router';

/** My notifications (the bell's full list): every user, only their own lines in the current company. */
export const NOTIFICATIONS_ROUTES: Routes = [
  {
    path: '',
    title: 'Notifications · EAS ERP',
    loadComponent: () => import('./pages/notifications/notifications').then((m) => m.NotificationsPage),
  },
];
