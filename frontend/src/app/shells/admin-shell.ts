import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { ShellHeader } from './shell-header';
import { adminLinks } from './shell-links';

/**
 * The admin console: its own header and its own navigation, and it is only reachable by an admin because the route that
 * mounts it says so. A trader never sees these links, and the console never appears inside the trader's shell.
 */
@Component({
  selector: 'app-admin-shell',
  imports: [RouterOutlet, ShellHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-shell-header [links]="links" chip="الإدارة" [signedIn]="true" />
    <main>
      <router-outlet />
    </main>
  `,
})
export class AdminShell {
  protected readonly links = adminLinks();
}
