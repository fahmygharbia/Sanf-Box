import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { arabicDigits, rangeText, latinDigits } from '../../core/format';
import { ApiError } from '../../core/models';
import { SettingsApi, SettingsBody, SettingsView } from '../../core/settings';

/**
 * The settings screen: which readers may be used, and the limits that keep a build finite.
 *
 * Two rules shape it. Local-only wins over every provider key, so switching it on says so rather than leaving a person to
 * wonder why their Gemini switch did nothing. And a limit is a number the build obeys, so each one states the range it
 * accepts and what happens when it is left empty, instead of failing after the save.
 */
@Component({
  selector: 'app-settings-page',
  imports: [FormsModule],
  templateUrl: './settings-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SettingsPage implements OnInit {
  private readonly api = inject(SettingsApi);

  protected readonly arabicDigits = arabicDigits;
  protected readonly view = signal<SettingsView | null>(null);

  /**
   * A number typed on this screen is read the way the access screen reads one: the field shows Arabic-Indic digits, the value behind it is
   * a number, and an empty field is null. Two screens showing the same control printed the same number two ways - ٢٠ on one and 20 on the
   * other - which is the same two-paths defect as the dates and the sizes, in a form field.
   */
  protected setSampleSize(typed: string): void {
    const latin = latinDigits(typed).replace(/[^0-9]/g, '');
    this.sampleSize.set(latin === '' ? null : Number(latin));
  }

  protected setCacheHours(typed: string): void {
    const latin = latinDigits(typed).replace(/[^0-9]/g, '');
    this.cacheHours.set(latin === '' ? null : Number(latin));
  }
  protected readonly rangeText = rangeText;
  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');

  protected readonly localOnly = signal(false);
  protected readonly gemini = signal(false);
  protected readonly cloudflare = signal(false);
  protected readonly sampleSize = signal<number | null>(null);
  protected readonly cacheHours = signal<number | null>(null);
  protected readonly countEmptySearches = signal(false);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.api.get().subscribe({
      next: (view) => {
        this.view.set(view);
        this.localOnly.set(view.localOnly);
        this.gemini.set(view.geminiEnabled);
        this.cloudflare.set(view.cloudflareEnabled);
        this.sampleSize.set(view.tableSampleSize);
        this.cacheHours.set(view.supplierCacheHours);
        this.countEmptySearches.set(view.countEmptySearches);
        this.loading.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مقدرتش أقرا الإعدادات.');
        this.loading.set(false);
      },
    });
  }

  /** The whole row goes back, because the route replaces it: a field left out would be written as its default. */
  protected save(): void {
    const body: SettingsBody = {
      tableSampleSize: this.sampleSize() ?? 0,
      countEmptySearches: this.countEmptySearches(),
      localOnly: this.localOnly(),
      geminiEnabled: this.gemini(),
      cloudflareEnabled: this.cloudflare(),
      supplierCacheHours: this.cacheHours(),
    };

    this.saving.set(true);
    this.error.set('');
    this.notice.set('');

    this.api.save(body).subscribe({
      next: () => {
        this.notice.set('اتحفظت الإعدادات.');
        this.saving.set(false);
        // Read back, so the numbers on the screen are the ones the server now holds rather than the ones typed.
        this.load();
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'الإعدادات مش اتحفظت.');
        this.saving.set(false);
      },
    });
  }
}
