import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { DAYS_RANGE, DEFAULT_DAYS } from '../../core/config';
import { arabicDigits, orDash, statsLine } from '../../core/format';
import { ApiError, PackSummary, ProviderCredential } from '../../core/models';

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
  private readonly route = inject(ActivatedRoute);

  protected readonly daysRange = DAYS_RANGE;
  protected readonly source = signal('');
  protected readonly days = signal(DEFAULT_DAYS);

  /** A shop's link carries a dot or a scheme; anything else is read as a Telegram handle. */
  protected readonly isStore = computed(() => looksLikeStore(this.source()));
  protected readonly readPictures = signal(true);
  protected readonly phase = signal<Phase>('idle');
  protected readonly message = signal('');
  protected readonly summary = signal<PackSummary | null>(null);

  protected readonly busy = computed(() => this.phase() === 'building');
  protected readonly stats = computed(() => {
    const summary = this.summary();
    if (!summary) {
      return '';
    }

    return statsLine(summary.stats.products, summary.stats.postsRead, summary.stats.duplicatesCollapsed);
  });

  protected readonly orDash = orDash;

  /** The Providers section: what is stored, masked, and one input per provider to set or replace it. */
  protected readonly providers = signal<ProviderCredential[]>([]);
  protected readonly providerNote = signal('');
  protected readonly providerError = signal('');
  protected readonly draft = signal<Record<string, string>>({});

  protected readonly providerRows = computed(() => {
    const stored = this.providers();
    return ['gemini', 'cloudflare'].map((provider) => ({
      provider,
      label: provider === 'gemini' ? 'Gemini (الأساسي)' : 'Cloudflare (الاحتياطي)',
      state: stored.find((row) => row.provider === provider)?.maskedTail ?? null,
      draft: this.draft()[provider] ?? '',
    }));
  });

  protected typeSecret(provider: string, value: string): void {
    this.draft.update((current) => ({ ...current, [provider]: value }));
  }

  protected loadProviders(): void {
    this.api.providers().subscribe({
      next: (rows) => this.providers.set(rows),
      error: (error: { error?: ApiError }) => this.providerError.set(error?.error?.error ?? 'مقدرتش أقرأ المفاتيح المحفوظة.'),
    });
  }

  protected saveProvider(provider: string): void {
    const secret = (this.draft()[provider] ?? '').trim();
    if (!secret) {
      this.providerError.set('الصق المفتاح الأول.');
      return;
    }

    this.providerNote.set('');
    this.providerError.set('');
    this.api.saveProvider(provider, secret).subscribe({
      next: (row) => {
        this.providers.update((rows) => [...rows.filter((existing) => existing.provider !== row.provider), row]);
        this.typeSecret(provider, '');
        this.providerNote.set('اتحفظ مشفّر. اللي بيتعرض هنا آخر ٤ حروف بس.');
      },
      error: (error: { error?: ApiError }) => this.providerError.set(error?.error?.error ?? 'المفتاح ماتحفظش.'),
    });
  }

  /** A link can carry the request: ?channel=kidsworldstore&days=30&pictures=0 builds it on arrival. */
  ngOnInit(): void {
    this.loadProviders();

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
    this.phase.set('building');
    this.message.set('بنجهز الباك… القناة اللي فيها بوستات كتير بتاخد دقيقة أو أكتر.');

    this.api.build(request).subscribe({
      next: (summary) => {
        this.summary.set(summary);
        this.phase.set('done');
        this.message.set('خلص. الملفين جاهزين تحت.');
      },
      error: (error: { error?: ApiError; status?: number }) => {
        this.fail(error?.error?.error ?? 'حصلت مشكلة في بناء الباك.');
      },
    });
  }

  private fail(message: string): void {
    this.phase.set('failed');
    this.message.set(message);
  }
}
