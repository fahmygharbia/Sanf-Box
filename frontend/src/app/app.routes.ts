import { Routes } from '@angular/router';

import { adminOnly, signedIn } from './core/guard';
import { AdminShell } from './shells/admin-shell';
import { PublicShell } from './shells/public-shell';
import { TraderShell } from './shells/trader-shell';

/**
 * Three surfaces, not one bar with everything appended. Each parent is a shell that owns its own header, navigation and
 * access rules; the children are the screens that already existed, at the same paths, with their own guards still on them so
 * a direct URL is refused exactly as before.
 *
 * Every leaf carries `data: { shell }` and ShellCoverageTests fails the build if a route belongs to no shell, to two, or is
 * missing from the capture list.
 *
 * The order of the two empty-path shells is not cosmetic. For `/`, the router takes the first parent whose path matches the
 * empty URL, and if that parent has no child for the empty path it still activates the parent - which is a shell drawn around
 * nothing. The trader shell therefore comes first, because it owns `/`, and the public shell's children all have their own
 * paths. ShellCoverageTests holds that rule from both ends.
 */
export const routes: Routes = [
  // The trader's workspace lives under /app, so the public surface owns the root. These three redirects are what keeps an
  // address somebody bookmarked - or a link in an email - landing on the screen it named rather than on the wildcard.
  { path: '', pathMatch: 'full', redirectTo: 'app' },
  { path: 'results', pathMatch: 'full', redirectTo: 'app/results' },
  { path: 'suppliers', pathMatch: 'full', redirectTo: 'app/suppliers' },
  {
    path: 'app',
    component: TraderShell,
    canActivate: [signedIn],
    data: { shell: 'trader' },
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Sanf Box · الباقة',
        canActivate: [signedIn],
        data: { shell: 'trader' },
        loadComponent: () => import('./features/pack/pack-page').then((module) => module.PackPage),
      },
      {
        path: 'results',
        title: 'Sanf Box · نتايج الاستخراج',
        canActivate: [signedIn],
        data: { shell: 'trader' },
        loadComponent: () => import('./features/results/results-page').then((module) => module.ResultsPage),
      },
      {
        path: 'suppliers',
        title: 'Sanf Box · الموردين',
        canActivate: [signedIn],
        data: { shell: 'trader' },
        loadComponent: () => import('./features/suppliers/suppliers-page').then((module) => module.SuppliersPage),
      },
    ],
  },
  {
    path: '',
    component: PublicShell,
    data: { shell: 'public' },
    children: [
      {
        path: 'login',
        title: 'Sanf Box · دخول',
        data: { shell: 'public' },
        loadComponent: () => import('./features/login/login-page').then((module) => module.LoginPage),
      },
      {
        path: 'forgot',
        title: 'Sanf Box · نسيت كلمة المرور',
        data: { shell: 'public' },
        loadComponent: () => import('./features/reset/forgot-page').then((module) => module.ForgotPage),
      },
      {
        path: 'reset',
        title: 'Sanf Box · كلمة مرور جديدة',
        data: { shell: 'public' },
        loadComponent: () => import('./features/reset/reset-page').then((module) => module.ResetPage),
      },
      {
        // The link a merchant opens with no account. It sits in the public shell because that is what it is: the first screen of
        // ours somebody sees without signing in.
        path: 'p/:token',
        title: 'Sanf Box · الباقة',
        data: { shell: 'public' },
        loadComponent: () => import('./features/published/published-page').then((module) => module.PublishedPage),
      },
      {
        // The buyer's own page: what they paid for, the one download, where the money went and who to ask. Also no account.
        path: 'o/:token',
        title: 'Sanf Box · أوردرك',
        data: { shell: 'public' },
        loadComponent: () => import('./features/order/order-page').then((module) => module.OrderPage),
      },
    ],
  },
  {
    path: 'admin',
    component: AdminShell,
    canActivate: [signedIn, adminOnly],
    data: { shell: 'admin' },
    children: [
      {
        path: '',
        pathMatch: 'full',
        title: 'Sanf Box · الإدارة',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/admin-page').then((module) => module.AdminPage),
      },
      {
        path: 'directory',
        title: 'Sanf Box · الدليل',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/directory-page').then((module) => module.DirectoryPage),
      },
      {
        path: 'suppliers',
        title: 'Sanf Box · موردين الإدارة',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/suppliers-admin-page').then((module) => module.SuppliersAdminPage),
      },
      {
        path: 'access',
        title: 'Sanf Box · الصلاحيات',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/access-page').then((module) => module.AccessPage),
      },
      {
        path: 'email',
        title: 'Sanf Box · الإيميل',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/email-page').then((module) => module.EmailPage),
      },
      {
        path: 'email/template',
        title: 'Sanf Box · قالب الإيميل',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/template-page').then((module) => module.TemplatePage),
      },
      {
        path: 'jobs',
        title: 'Sanf Box · المهام',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/jobs-page').then((module) => module.JobsPage),
      },
      {
        path: 'cache',
        title: 'Sanf Box · الكاش',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/cache-page').then((module) => module.CachePage),
      },
      {
        // The exception queue: the rows the built packs flagged, with the four decisions a person can record about one.
        path: 'quality',
        title: 'Sanf Box · طابور المراجعة',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/quality-page').then((module) => module.QualityPage),
      },
      {
        path: 'package',
        title: 'Sanf Box · الباقة',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/package-page').then((module) => module.PackagePage),
      },
      {
        path: 'orders',
        title: 'Sanf Box · الطلبات',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/orders-page').then((module) => module.OrdersPage),
      },
      {
        path: 'settings',
        title: 'Sanf Box · الإعدادات',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/settings-page').then((module) => module.SettingsPage),
      },
      {
        path: 'import',
        title: 'Sanf Box · استيراد',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin' },
        loadComponent: () => import('./features/admin/import-page').then((module) => module.ImportPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
