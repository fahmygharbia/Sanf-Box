import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { HttpClient } from '@angular/common/http';
import { PackApi } from '../../core/api';
import { API_BASE, DAYS_RANGE, DEFAULT_DAYS } from '../../core/config';
import { Auth } from '../../core/auth';
import { arabicDigits, latinDigits, orDash, statsLine } from '../../core/format';
import { ApiError, PackSummary } from '../../core/models';

type Phase = 'idle' | 'building' | 'done' | 'failed';

/** A shop's address carries a dot or a scheme; a channel handle carries neither. */
const looksLikeStore = (value: string): boolean => /^(https?:\/\/)?[^\s@]+\.[a-z]{2,}/i.test(value.trim());

/** The pack screen: a channel or a shop in, a Word and a PDF out. */
@Component({
  selector: 'app-pack-page',
  imports: [FormsModule],
  templateUrl: './pack-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PackPage implements OnInit {
  private readonly api = inject(PackApi);
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  protected readonly auth = inject(Auth);

  protected readonly daysRange = DAYS_RANGE;

  /** How many rows he wants to read at a time. His choice, on the screen, not a constant in the build. */
  /** How many products the table shows at all: a sample of the pack, not a page of it. */
  protected readonly sampleSize = signal(20);
  protected readonly sampleSaved = signal('');

  protected readonly pageSizes = [10, 20, 30, 40];
  protected readonly pageSize = signal(20);
  protected readonly page = signal(0);
  protected readonly source = signal('');
  protected readonly days = signal(DEFAULT_DAYS);

  /** What is left of this account's tries, read from the account rather than counted on the screen. */
  protected readonly attempts = computed(() => {
    const me = this.auth.me();
    if (me?.role === 'Owner' || me?.remaining === undefined) {
      return '';
    }

    return arabicDigits(me.remaining);
  });

  /** The owner has no counter at all, so the line says that instead of a budget he does not have. */
  protected readonly unlimited = computed(() => this.auth.me()?.role === 'Owner');

  protected readonly allowanceLine = computed(() => arabicDigits(this.auth.me()?.allowance ?? 0));

  /** The days box is read in Arabic digits, so what is typed comes back as Arabic-Indic and is clamped. */
  protected setDays(value: string): void {
    const typed = Number(latinDigits(value));
    if (!Number.isFinite(typed)) {
      return;
    }

    this.days.set(Math.min(this.daysRange.max, Math.max(this.daysRange.min, Math.trunc(typed))));
  }

  /** A shop's link carries a dot or a scheme; anything else is read as a Telegram handle. */
  protected readonly isStore = computed(() => looksLikeStore(this.source()));
  protected readonly readPictures = signal(true);
  protected readonly phase = signal<Phase>('idle');
  protected readonly message = signal('');
  protected readonly summary = signal<PackSummary | null>(null);

  /** Which path the next build will take, read from the model he picked, before he presses the button. */
  /** The link outlived its window: the files are gone even though the pack was built. */
  protected readonly expired = signal(false);

  protected readonly plannedMode = signal<'ocr' | 'vision'>('ocr');
  protected readonly plannedModel = signal<string | null>(null);

  protected readonly busy = computed(() => this.phase() === 'building');
  protected readonly stats = computed(() => {
    const summary = this.summary();
    if (!summary) {
      return '';
    }

    return statsLine(summary.stats.products, summary.stats.postsRead, summary.stats.duplicatesCollapsed);
  });

  protected readonly orDash = orDash;

  /** The rows on this page of the table, and how many pages there are. */
  protected readonly sampled = computed(() => {
    const pack = this.summary();
    return pack ? pack.products.slice(0, this.sampleSize()) : [];
  });

  protected readonly visibleProducts = computed(() => {
    const start = this.page() * this.pageSize();
    return this.sampled().slice(start, start + this.pageSize());
  });

  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.sampled().length / this.pageSize())));

  /** How much of the pack the table is showing, said plainly so the sample cannot be mistaken for the pack. */
  protected readonly sampleLine = computed(() => {
    const total = this.summary()?.products.length ?? 0;
    const shown = this.sampled().length;
    return shown === total
      ? 'الجدول بيعرض كل ' + arabicDigits(total) + ' منتج'
      : 'الجدول بيعرض عيّنة من ' + arabicDigits(shown) + ' من أصل ' + arabicDigits(total) + ' منتج';
  });

  /** The admin's sample size. Everyone else reads the line above the table and does not change it. */
  protected setSampleSize(value: string): void {
    const typed = Number(latinDigits(value));
    if (!Number.isInteger(typed) || typed < 1 || typed > 500) {
      this.sampleSaved.set('العدد لازم يكون من ١ لـ ٥٠٠.');
      return;
    }

    this.http
      .put<{ tableSampleSize: number; countEmptySearches: boolean }>(`${API_BASE}/settings`, {
        tableSampleSize: typed,
        countEmptySearches: this.countEmptySearches,
      })
      .subscribe({
        next: (saved) => {
          this.sampleSize.set(saved.tableSampleSize);
          this.sampleSaved.set('اتحفظ.');
          this.page.set(0);
        },
        error: () => this.sampleSaved.set('العدد ماتحفظش.'),
      });
  }

  private countEmptySearches = false;

  private loadSettings(): void {
    this.http
      .get<{ tableSampleSize: number; countEmptySearches: boolean }>(`${API_BASE}/settings`)
      .subscribe({
        next: (settings) => {
          this.sampleSize.set(settings.tableSampleSize);
          this.countEmptySearches = settings.countEmptySearches;
        },
        error: () => undefined,
      });
  }

  protected setPageSize(size: number): void {
    this.pageSize.set(size);
    this.page.set(0);
  }

  protected turn(by: number): void {
    this.page.update((current) => Math.min(this.pages() - 1, Math.max(0, current + by)));
  }

  /** A link can carry the request: ?channel=kidsworldstore&days=30&pictures=0 builds it on arrival. */
  /** The pick decides the path, so the screen reads it the same way the API does. */
  private loadPlannedMode(): void {
    this.api.providers().subscribe({
      next: (rows) => {
        const picked = rows.find((row) => row.selectedModel);
        if (!picked?.selectedModel) {
          this.plannedMode.set('ocr');
          return;
        }

        const model = picked.selectedModel;
        this.api.models(picked.provider).subscribe({
          next: (models) => {
            const chosen = models.find((entry) => entry.id === model);
            this.plannedModel.set(chosen?.label ?? model);
            this.plannedMode.set(chosen?.supportsVision ? 'vision' : 'ocr');
          },
          error: () => this.plannedMode.set('ocr'),
        });
      },
      error: () => this.plannedMode.set('ocr'),
    });
  }

  ngOnInit(): void {
    this.loadPlannedMode();
    this.loadSettings();

    const params = this.route.snapshot.queryParamMap;
    const source = params.get('store') ?? params.get('channel');
    if (!source) {
      return;
    }

    this.source.set(source);
    const days = Number(params.get('days'));
    if (Number.isFinite(days) && days > 0) {
      this.days.set(days);
    }

    this.readPictures.set(params.get('pictures') !== '0');
    this.build();
  }
  protected readonly arabicDigits = arabicDigits;

  /** A failure that earns a panel of its own, in the set's warning pattern. */
  protected readonly failure = signal<{ title: string; body: string } | null>(null);

  protected build(): void {
    const typed = this.source().trim();
    if (!typed) {
      this.fail('اكتب اسم القناة أو لينك المتجر الأول.');
      return;
    }

    const request = looksLikeStore(typed)
      ? { store: typed, days: this.days(), readPictures: this.readPictures() }
      : { channel: typed.replace(/^@/, ''), days: this.days(), readPictures: this.readPictures() };

    this.summary.set(null);
    this.failure.set(null);
    this.page.set(0);
    this.phase.set('building');
    this.message.set('بنجهز ملف المنتجات… القناة اللي فيها بوستات كتير بتاخد دقيقة أو أكتر.');

    this.api.build(request).subscribe({
      next: (summary) => {
        this.summary.set(summary);
        this.phase.set('done');
        this.message.set('خلص. الملفين جاهزين تحت.');
        // The counter on the account has just changed, so the line under the button reads it again.
        this.auth.load();
      },
      error: (error: { error?: ApiError; status?: number }) => {
        // The sentence is the API's own, shown character for character. A private channel gets the
        // warning panel the rest of the set uses; anything else stays one clear line.
        if (error?.error?.reason === 'channel-private' && error.error.error) {
          this.phase.set('failed');
          this.message.set('');
          this.failure.set({ title: 'قناة خاصة', body: error.error.error });
          return;
        }

        this.fail(error?.error?.error ?? 'حصلت مشكلة في استخراج المنتجات.');
      },
    });
  }

  /** True when the build finished but produced nothing worth a file. */
  protected readonly nothingUsable = computed(() => {
    const summary = this.summary();
    return summary !== null && summary.stats.products === 0;
  });

  /**
   * Downloads through a fetch, not a bare link, so a link that has expired says so on the screen
   * instead of failing silently in the browser.
   */
  protected download(path: string, filename: string): void {
    this.expired.set(false);
    this.http.get(path, { responseType: 'blob' }).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = filename;
        anchor.click();
        URL.revokeObjectURL(url);
      },
      error: () => this.expired.set(true),
    });
  }

  protected rebuild(): void {
    this.expired.set(false);
    this.build();
  }

  private fail(message: string): void {
    this.phase.set('failed');
    this.failure.set(null);
    this.message.set(message);
  }
}
