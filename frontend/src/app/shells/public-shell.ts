import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { ShellHeader } from './shell-header';

/**
 * The public surface: sign-in, forgot and reset. No navigation and no account chip, because nobody is signed in yet, and
 * nothing from the trader or admin workspace appears here.
 */
@Component({
  selector: 'app-public-shell',
  imports: [RouterOutlet, ShellHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-shell-header [links]="[]" [chip]="null" [signedIn]="false" [tag]="null" />
    <main>
      <router-outlet />
    </main>
  `,
})
export class PublicShell {}
