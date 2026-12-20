import { ChangeDetectionStrategy, Component, OnInit, effect, inject } from '@angular/core';
import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { filter } from 'rxjs';

import { Auth } from './core/auth';
import { LanguageService } from './core/language';

/**
 * The root is routing and providers, nothing else. It used to own the one bar every screen shared, which is exactly the
 * structure UX-EXPERIENCE.md says to replace: each shell owns its header and navigation now, and a trader's shell never
 * receives an admin's links.
 *
 * The one thing it does own is the browser tab's own title. A route names its title by a catalogue key in its data, and the
 * title is read from there in the interface's language - a tab that says الباقة while the page under it is English is the same
 * half-translated screen as a label would be, and it is the part a person sees before the page has even drawn.
 */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<router-outlet />`,
})
export class App implements OnInit {
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);
  private readonly language = inject(LanguageService);

  constructor() {
    // The title belongs to the language, so switching the language re-reads it without waiting for another navigation.
    effect(() => {
      this.language.language();
      this.applyTitle();
    });
  }

  ngOnInit(): void {
    this.auth.load();
    this.router.events.pipe(filter((event) => event instanceof NavigationEnd)).subscribe(() => this.applyTitle());
  }

  /** The deepest route that has a title key names the tab, because that is the screen on the page. */
  private applyTitle(): void {
    if (typeof document === 'undefined') {
      return;
    }

    let route = this.router.routerState.snapshot.root;
    while (route.firstChild) {
      route = route.firstChild;
    }

    const key = route.data['titleKey'] as string | undefined;
    document.title = key ? `Sanf Box · ${this.language.t(key)}` : 'Sanf Box';
  }
}
