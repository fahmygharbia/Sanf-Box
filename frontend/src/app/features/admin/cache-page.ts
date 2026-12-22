import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { CacheApi, CacheEntry } from '../../core/cache';
import { SettingsApi, SettingsView } from '../../core/settings';
import { ApiError } from '../../core/models';
import { stamp, cacheKind, cacheReader, megabytes, rangeText } from '../../core/format';
import { LanguageService } from '../../core/language';
import { TableWrap } from '../../core/table-wrap';

/**
 * The cache screen: what is stored, how long we keep serving it, and one button that empties it.
 *
 * The number on this page is the one the build obeys, and the page says where it came from - his own value, or the default
 * this deployment was configured with - so nobody has to guess which of the two is running. Emptying the cache is the only
 * action here that costs him anything, so the question before it says what it costs rather than asking whether he is sure.
 */
@Component({
  selector: 'app-cache-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './cache-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CachePage implements OnInit {
  private readonly cache = inject(CacheApi);
  private readonly settingsApi = inject(SettingsApi);

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly stamp = stamp;
  protected readonly cacheKind = cacheKind;
  protected readonly cacheReader = cacheReader;
  protected readonly megabytes = megabytes;
  protected readonly entries = signal<CacheEntry[]>([]);
  protected readonly settings = signal<SettingsView | null>(null);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly saving = signal(false);
  protected readonly clearing = signal(false);
  protected readonly asking = signal(false);
  protected readonly draft = signal<number | null>(null);

  /** What the page says about the number in force: the value, and whose it is. */
  protected readonly rangeText = rangeText;

  protected readonly inForce = computed(() => {
    const current = this.settings();
    if (current === null) {
      return '';
    }

    // An answer that does not carry the number says nothing rather than "undefined ساعة": the page must not put a word on
    // screen that is not a fact.
    if (typeof current.supplierCacheHoursInForce !== 'number') {
      return '';
    }

    // One number and one source: the default is already stated under the field, so it is not repeated here.
    // The number goes through the digits rule like every other number on the product: "24 ساعة" beside "٢٤" elsewhere is two number
    // systems in one product again.
    // Three hour figures can be true at once - what is saved, what the default is, and what someone is typing - so the saved one says which
    // it is in words rather than leaving a reader to work out whether the number they are looking at is theirs or the deployment's.
    return this.language.t(
      current.supplierCacheHours === null ? 'cache.hoursDefault' : 'cache.hoursMine',
      { hours: this.hoursText(current.supplierCacheHoursInForce) },
    );
  });

  /** An hour count in the language's own plural: "1 hour" in English, "ساعة واحدة" in Arabic. */
  protected hoursText(count: number): string {
    return this.language.t(count === 1 ? 'cache.hoursOne' : 'cache.hoursMany', { count });
  }

  /** How many files are stored and what they take, in one sentence. */
  protected summaryText(): string {
    const count = this.entries().length;
    return this.language.t(count === 1 ? 'cache.summaryOne' : 'cache.summary', { count, total: this.megabytes(this.totalBytes()) });
  }

  /** A refusal the server sent: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
  }

  protected readonly totalBytes = computed(() =>
    this.entries().reduce((sum, entry) => sum + entry.bytes, 0));

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set('');
    this.notice.set('');

    this.settingsApi.get().subscribe({
      next: (current) => {
        this.settings.set(current);
        this.draft.set(current.supplierCacheHours);
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(this.serverError(failure?.error?.error, 'cache.settingsUnreadable'));
        this.loading.set(false);
        return;
      },
    });

    this.cache.list().subscribe({
      next: (entries) => {
        // The screen shows what the route sent only when it is a list: a refusal or an unexpected shape is not a cache with
        // nothing in it.
        this.entries.set(Array.isArray(entries) ? entries : []);
        this.loading.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.error.set(this.serverError(failure?.error?.error, 'cache.cacheUnreadable'));
        this.loading.set(false);
      },
    });
  }

  /** Saves the number he typed, or clears his override when he leaves it empty and the default takes over again. */
  protected save(): void {
    const current = this.settings();
    if (current === null) {
      return;
    }

    const typed = this.draft();
    this.saving.set(true);
    this.error.set('');
    this.notice.set('');

    this.settingsApi
      .save({
        tableSampleSize: current.tableSampleSize,
        countEmptySearches: current.countEmptySearches,
        localOnly: current.localOnly,
        geminiEnabled: current.geminiEnabled,
        cloudflareEnabled: current.cloudflareEnabled,
        supplierCacheHours: typed === null || Number.isNaN(typed) ? null : Number(typed),
      })
      .subscribe({
        next: () => {
          this.saving.set(false);
          this.load();
          this.notice.set(this.language.t('cache.saved'));
        },
        error: (failure: { error?: ApiError }) => {
          this.saving.set(false);
          this.error.set(this.serverError(failure?.error?.error, 'cache.saveFailed'));
        },
      });
  }

  protected askToClear(): void {
    this.asking.set(true);
    this.notice.set('');
  }

  protected cancelClear(): void {
    this.asking.set(false);
  }

  protected clear(): void {
    this.clearing.set(true);
    this.error.set('');
    this.asking.set(false);

    this.cache.clear().subscribe({
      next: (answer) => {
        this.clearing.set(false);
        this.notice.set(this.language.t(answer.cleared === 1 ? 'cache.clearedOne' : 'cache.cleared', { count: answer.cleared }));
        this.load();
      },
      error: (failure: { error?: ApiError }) => {
        this.clearing.set(false);
        this.error.set(this.serverError(failure?.error?.error, 'cache.clearFailed'));
      },
    });
  }
}
