import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    path: '',
    loadComponent: () => import('./features/pack/pack-page').then((module) => module.PackPage),
  },
  { path: '**', redirectTo: '' },
];
