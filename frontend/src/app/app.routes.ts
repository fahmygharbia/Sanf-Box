import { Routes } from '@angular/router';

import { adminOnly, signedIn } from './core/guard';

export const routes: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./features/login/login-page').then((module) => module.LoginPage),
  },
  {
    path: '',
    pathMatch: 'full',
    canActivate: [signedIn],
    loadComponent: () => import('./features/pack/pack-page').then((module) => module.PackPage),
  },
  {
    path: 'admin',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/admin-page').then((module) => module.AdminPage),
  },
  {
    path: 'admin/access',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/access-page').then((module) => module.AccessPage),
  },
  { path: '**', redirectTo: '' },
];
