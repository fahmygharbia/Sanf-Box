import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { ShellHeader } from './shell-header';
import { ShellSidebar } from './shell-sidebar';
import { adminGroups } from './shell-links';

/**
 * The admin console: its own header and its own navigation, and it is only reachable by an admin because the route that
 * mounts it says so. A trader never sees these links, and the console never appears inside the trader's shell.
 */
@Component({
  selector: 'app-admin-shell',
  imports: [RouterOutlet, ShellHeader, ShellSidebar],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-shell-header chip="الإدارة" [signedIn]="true" />
    <div class="shell-body">
      <app-shell-sidebar [groups]="groups" label="الإدارة" />
      <main>
        <router-outlet />
      </main>
    </div>
  `,
})
export class AdminShell {
  protected readonly groups = adminGroups();
}
