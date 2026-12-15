import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { ApiError, ProviderCredential, ProviderModel } from '../../core/models';

/**
 * The admin screen: the provider keys and the model each provider runs, on their own page. The model
 * list is the provider's own answer, so the screen says whether it is live or the documented list
 * rather than presenting one as the other.
 */
@Component({
  selector: 'app-admin-page',
  imports: [FormsModule],
  templateUrl: './admin-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminPage implements OnInit {
  private readonly api = inject(PackApi);

  protected readonly providers = signal<ProviderCredential[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');
  protected readonly draft = signal<Record<string, string>>({});
  protected readonly models = signal<Record<string, ProviderModel[]>>({});

  protected readonly rows = computed(() => {
    const stored = this.providers();
    return ['gemini', 'cloudflare'].map((provider) => ({
      provider,
      label: provider === 'gemini' ? 'Gemini (الأساسي)' : 'Cloudflare (الاحتياطي)',
      state: stored.find((row) => row.provider === provider)?.maskedTail ?? null,
      selected: stored.find((row) => row.provider === provider)?.selectedModel ?? null,
      draft: this.draft()[provider] ?? '',
      models: this.models()[provider] ?? [],
    }));
  });

  ngOnInit(): void {
    this.api.providers().subscribe({
      next: (rows) => {
        this.providers.set(rows);
        for (const row of rows) {
          this.loadModels(row.provider);
        }
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ المفاتيح المحفوظة.'),
    });
  }

  protected typeSecret(provider: string, value: string): void {
    this.draft.update((current) => ({ ...current, [provider]: value }));
  }

  protected loadModels(provider: string): void {
    this.api.models(provider).subscribe({
      next: (models) => this.models.update((current) => ({ ...current, [provider]: models })),
      error: () => this.models.update((current) => ({ ...current, [provider]: [] })),
    });
  }

  protected save(provider: string): void {
    const secret = (this.draft()[provider] ?? '').trim();
    if (!secret) {
      this.error.set('الصق المفتاح الأول.');
      return;
    }

    this.note.set('');
    this.error.set('');
    this.api.saveProvider(provider, secret).subscribe({
      next: (row) => {
        this.providers.update((rows) => [...rows.filter((existing) => existing.provider !== row.provider), row]);
        this.typeSecret(provider, '');
        this.note.set('اتحفظ مشفّر. اللي بيتعرض هنا آخر ٤ حروف بس.');
        this.loadModels(provider);
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'المفتاح ماتحفظش.'),
    });
  }

  protected pick(provider: string, model: string): void {
    this.note.set('');
    this.error.set('');
    this.api.saveModel(provider, model).subscribe({
      next: (row) => {
        this.providers.update((rows) =>
          rows.map((existing) =>
            existing.provider === row.provider ? { ...existing, selectedModel: row.selectedModel } : existing,
          ),
        );
        this.note.set('الموديل اتحفظ: ' + (row.selectedModel ?? '') + (row.supportsVision ? ' — بيقرا الصور.' : ' — مش بيقرا صور.'));
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الموديل ماتحفظش.'),
    });
  }

  protected isPicked(provider: string, model: string): boolean {
    return this.providers().find((row) => row.provider === provider)?.selectedModel === model;
  }

  protected sourceNote(models: ProviderModel[]): string {
    if (models.length === 0) {
      return '';
    }

    return models[0].source === 'live'
      ? 'مباشرة: القايمة دي جاية من البروفايدر بالمفتاح المحفوظ.'
      : 'موثقة: البروفايدر مش مقروء دلوقتي، دي الموديلات الموثقة عنده وممكن تكون قديمة.';
  }
}
