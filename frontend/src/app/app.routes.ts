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
        canActivate: [signedIn],
        data: { shell: 'trader', titleKey: 'tab.package' },
        loadComponent: () => import('./features/pack/pack-page').then((module) => module.PackPage),
      },
      {
        path: 'results',
        canActivate: [signedIn],
        data: { shell: 'trader', titleKey: 'tab.results' },
        loadComponent: () => import('./features/results/results-page').then((module) => module.ResultsPage),
      },
      {
        path: 'suppliers',
        canActivate: [signedIn],
        data: { shell: 'trader', titleKey: 'tab.suppliers' },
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
        data: { shell: 'public', titleKey: 'tab.login' },
        loadComponent: () => import('./features/login/login-page').then((module) => module.LoginPage),
      },
      {
        path: 'forgot',
        data: { shell: 'public', titleKey: 'tab.forgot' },
        loadComponent: () => import('./features/reset/forgot-page').then((module) => module.ForgotPage),
      },
      {
        path: 'reset',
        data: { shell: 'public', titleKey: 'tab.reset' },
        loadComponent: () => import('./features/reset/reset-page').then((module) => module.ResetPage),
      },
      {
        // The link a merchant opens with no account. It sits in the public shell because that is what it is: the first screen of
        // ours somebody sees without signing in.
        path: 'p/:token',
        data: { shell: 'public', titleKey: 'tab.package' },
        loadComponent: () => import('./features/published/published-page').then((module) => module.PublishedPage),
      },
      {
        // The buyer's own page: what they paid for, the one download, where the money went and who to ask. Also no account.
        path: 'o/:token',
        data: { shell: 'public', titleKey: 'tab.order' },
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
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.admin' },
        loadComponent: () => import('./features/admin/admin-page').then((module) => module.AdminPage),
      },
      {
        path: 'directory',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.directory' },
        loadComponent: () => import('./features/admin/directory-page').then((module) => module.DirectoryPage),
      },
      {
        path: 'suppliers',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.adminSuppliers' },
        loadComponent: () => import('./features/admin/suppliers-admin-page').then((module) => module.SuppliersAdminPage),
      },
      {
        path: 'access',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.access' },
        loadComponent: () => import('./features/admin/access-page').then((module) => module.AccessPage),
      },
      {
        path: 'email',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.email' },
        loadComponent: () => import('./features/admin/email-page').then((module) => module.EmailPage),
      },
      {
        path: 'email/template',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.emailTemplate' },
        loadComponent: () => import('./features/admin/template-page').then((module) => module.TemplatePage),
      },
      {
        path: 'jobs',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.jobs' },
        loadComponent: () => import('./features/admin/jobs-page').then((module) => module.JobsPage),
      },
      {
        path: 'cache',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.cache' },
        loadComponent: () => import('./features/admin/cache-page').then((module) => module.CachePage),
      },
      {
        // The exception queue: the rows the built packs flagged, with the four decisions a person can record about one.
        path: 'quality',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.review' },
        loadComponent: () => import('./features/admin/quality-page').then((module) => module.QualityPage),
      },
      {
        path: 'package',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.package' },
        loadComponent: () => import('./features/admin/package-page').then((module) => module.PackagePage),
      },
      {
        path: 'orders',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.orders' },
        loadComponent: () => import('./features/admin/orders-page').then((module) => module.OrdersPage),
      },
      {
        path: 'settings',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.settings' },
        loadComponent: () => import('./features/admin/settings-page').then((module) => module.SettingsPage),
      },
      {
        path: 'import',
        canActivate: [signedIn, adminOnly],
        data: { shell: 'admin', titleKey: 'tab.import' },
        loadComponent: () => import('./features/admin/import-page').then((module) => module.ImportPage),
      },
    ],
  },
  { path: '**', redirectTo: '' },
];
