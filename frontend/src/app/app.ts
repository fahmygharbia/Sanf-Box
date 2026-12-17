import { ChangeDetectionStrategy, Component, OnInit, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';

import { Auth } from './core/auth';

/**
 * The root is routing and providers, nothing else. It used to own the one bar every screen shared, which is exactly the
 * structure UX-EXPERIENCE.md says to replace: each shell owns its header and navigation now, and a trader's shell never
 * receives an admin's links.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<router-outlet />`,
})
export class App implements OnInit {
  private readonly auth = inject(Auth);

  ngOnInit(): void {
    this.auth.load();
  }
}
