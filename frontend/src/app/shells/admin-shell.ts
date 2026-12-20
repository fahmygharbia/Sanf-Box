import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { LanguageService } from '../core/language';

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
    <app-shell-header [chip]="language.t('shell.adminArea')" [signedIn]="true" />
    <div class="shell-body">
      <app-shell-sidebar [groups]="groups" [label]="language.t('shell.adminArea')" />
      <main>
        <router-outlet />
      </main>
    </div>
  `,
})
export class AdminShell {
  /** The console's own name, in the interface's language, in the header and on the navigation. */
  protected readonly language = inject(LanguageService);

  protected readonly groups = adminGroups();
}
