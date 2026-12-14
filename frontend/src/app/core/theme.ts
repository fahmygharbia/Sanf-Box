import { Injectable, signal } from '@angular/core';

type Theme = 'dark' | 'light';

const STORAGE_KEY = 'sanfbox-theme';

/** Dark and light, remembered between visits. The pack is Arabic, so dark is the default. */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  private readonly current = signal<Theme>(this.stored());

  constructor() {
    this.apply(this.current());
  }

  isDark(): boolean {
    return this.current() === 'dark';
  }

  toggle(): void {
    const next: Theme = this.current() === 'dark' ? 'light' : 'dark';
    this.current.set(next);
    localStorage.setItem(STORAGE_KEY, next);
    this.apply(next);
  }

  private stored(): Theme {
    return localStorage.getItem(STORAGE_KEY) === 'light' ? 'light' : 'dark';
  }

  private apply(theme: Theme): void {
    document.documentElement.dataset['theme'] = theme;
  }
}
