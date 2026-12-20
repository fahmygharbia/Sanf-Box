import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { Auth } from '../core/auth';
import { LanguageService } from '../core/language';
import { ShellHeader } from './shell-header';
import { ShellSidebar } from './shell-sidebar';
import { traderGroups } from './shell-links';

/**
 * The trader's workspace: the extraction screen and the supplier list. Its navigation is the trader's own and never carries
 * an admin link, whatever the signed-in account may also be allowed to do elsewhere.
 */
@Component({
  selector: 'app-trader-shell',
  imports: [RouterOutlet, ShellHeader, ShellSidebar],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-shell-header [chip]="chip()" [signedIn]="true" />
    <div class="shell-body">
      <app-shell-sidebar [groups]="groups" [label]="language.t('shell.workspace')" />
      <main>
        <router-outlet />
      </main>
    </div>
  `,
})
export class TraderShell {
  private readonly auth = inject(Auth);

  /** The workspace's own name, in the interface's language, on the navigation. */
  protected readonly language = inject(LanguageService);

  protected readonly groups = traderGroups();

  /** The account chip: who is working, as the header of a workspace should say. */
  protected chip(): string | null {
    return this.auth.me()?.email ?? this.language.t('shell.workspace');
  }
}
