import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./features/pack/pack-page').then((module) => module.PackPage),
  },
  {
    path: 'admin',
    loadComponent: () => import('./features/admin/admin-page').then((module) => module.AdminPage),
  },
  { path: '**', redirectTo: '' },
];
