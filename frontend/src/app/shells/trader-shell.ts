import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { Auth } from '../core/auth';
import { ShellHeader } from './shell-header';
import { traderLinks } from './shell-links';

/**
 * The trader's workspace: the extraction screen and the supplier list. Its navigation is the trader's own and never carries
 * an admin link, whatever the signed-in account may also be allowed to do elsewhere.
 */
@Component({
  selector: 'app-trader-shell',
  imports: [RouterOutlet, ShellHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-shell-header [links]="links" [chip]="chip()" [signedIn]="true" />
    <main>
      <router-outlet />
    </main>
  `,
})
export class TraderShell {
  private readonly auth = inject(Auth);

  protected readonly links = traderLinks();

  /** The account chip: who is working, as the header of a workspace should say. */
  protected chip(): string | null {
    return this.auth.me()?.email ?? 'مساحة العمل';
  }
}
