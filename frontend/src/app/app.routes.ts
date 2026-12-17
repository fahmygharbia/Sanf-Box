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
    path: 'forgot',
    loadComponent: () => import('./features/reset/forgot-page').then((module) => module.ForgotPage),
  },
  {
    path: 'reset',
    loadComponent: () => import('./features/reset/reset-page').then((module) => module.ResetPage),
  },
  {
    path: 'suppliers',
    canActivate: [signedIn],
    loadComponent: () => import('./features/suppliers/suppliers-page').then((module) => module.SuppliersPage),
  },
  {
    path: 'admin/email/template',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/template-page').then((module) => module.TemplatePage),
  },
  {
    path: 'admin/email',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/email-page').then((module) => module.EmailPage),
  },
  {
    path: 'admin/suppliers',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/suppliers-admin-page').then((module) => module.SuppliersAdminPage),
  },
  {
    path: 'admin',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/admin-page').then((module) => module.AdminPage),
  },
  {
    path: 'admin/directory',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/directory-page').then((module) => module.DirectoryPage),
  },
  {
    path: 'admin/cache',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/cache-page').then((module) => module.CachePage),
  },
  {
    path: 'admin/jobs',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/jobs-page').then((module) => module.JobsPage),
  },
  {
    path: 'admin/access',
    canActivate: [signedIn, adminOnly],
    loadComponent: () => import('./features/admin/access-page').then((module) => module.AccessPage),
  },
  { path: '**', redirectTo: '' },
];
