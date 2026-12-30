import { Routes } from '@angular/router';

/** /app/search?q= — every record that matches, by kind. Each kind only shows what the user may view. */
export const SEARCH_ROUTES: Routes = [
  {
    path: '',
    title: 'Search · EAS ERP',
    loadComponent: () => import('./pages/search-results/search-results').then((m) => m.SearchResultsPage),
  },
];
