import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { ApiError, ProviderCredential, ProviderModel } from '../../core/models';

interface ProviderRow {
  provider: string;
  label: string;
  role: string;
  stored: ProviderCredential | null;
  models: ProviderModel[];
  selected: string | null;
}

/**
 * The keys screen: one provider at a time, its model as a real dropdown with the vision mark on each
 * entry, and its key as a masked row with a replace button. A new key is a modal, never a form inline
 * above a list.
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
  protected readonly models = signal<Record<string, ProviderModel[]>>({});
  protected readonly chosen = signal('gemini');
  protected readonly note = signal('');
  protected readonly error = signal('');
  protected readonly modelsOpen = signal(false);

  protected readonly replaceOpen = signal(false);
  protected readonly replaceFor = signal<string | null>(null);
  protected readonly replaceDraft = signal('');

  protected readonly rows = computed<ProviderRow[]>(() => {
    const stored = this.providers();
    return ['gemini', 'cloudflare'].map((provider) => {
      const row = stored.find((entry) => entry.provider === provider) ?? null;
      return {
        provider,
        label: provider === 'gemini' ? 'Gemini' : 'Cloudflare',
        role: provider === 'gemini' ? 'الأساسي' : 'الاحتياطي',
        stored: row,
        models: this.models()[provider] ?? [],
        selected: row?.selectedModel ?? null,
      };
    });
  });

  protected readonly current = computed(() => this.rows().find((row) => row.provider === this.chosen()) ?? this.rows()[0]);

  protected readonly currentModel = computed(() => {
    const row = this.current();
    return row?.models.find((model) => model.id === row.selected) ?? null;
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

  protected loadModels(provider: string): void {
    this.api.models(provider).subscribe({
      next: (models) => this.models.update((current) => ({ ...current, [provider]: models })),
      error: () => this.models.update((current) => ({ ...current, [provider]: [] })),
    });
  }

  protected pickProvider(provider: string): void {
    this.chosen.set(provider);
    this.modelsOpen.set(false);
  }

  protected toggleModels(): void {
    this.modelsOpen.update((open) => !open);
  }

  protected pickModel(provider: string, model: string): void {
    this.modelsOpen.set(false);
    this.note.set('');
    this.error.set('');
    this.api.saveModel(provider, model).subscribe({
      next: (row) => {
        this.providers.update((rows) =>
          rows.map((entry) => (entry.provider === row.provider ? { ...entry, selectedModel: row.selectedModel } : entry)),
        );
        this.note.set(row.supportsVision ? 'الموديل اتحفظ. بيقرا الصور، فالباك هيستخدمه.' : 'الموديل اتحفظ. مش بيقرا صور، فالباك هيتعمل بالاسم والنص بس.');
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'الموديل ماتحفظش.'),
    });
  }

  protected askReplace(provider: string): void {
    this.replaceFor.set(provider);
    this.replaceDraft.set('');
    this.replaceOpen.set(true);
  }

  protected cancelReplace(): void {
    this.replaceOpen.set(false);
    this.replaceFor.set(null);
  }

  protected confirmReplace(): void {
    const provider = this.replaceFor();
    const secret = this.replaceDraft().trim();
    if (!provider) {
      return;
    }

    if (!secret) {
      this.error.set('الصق المفتاح الجديد الأول.');
      return;
    }

    this.api.saveProvider(provider, secret).subscribe({
      next: (row) => {
        this.providers.update((rows) => [...rows.filter((entry) => entry.provider !== row.provider), row]);
        this.replaceOpen.set(false);
        this.replaceFor.set(null);
        this.note.set('المفتاح اتستبدل. اللي بيتعرض آخر ٤ حروف بس.');
        this.loadModels(provider);
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'المفتاح ماتحفظش.'),
    });
  }

  protected mask(tail: string | null | undefined): string {
    return tail ? '…' + tail : '';
  }
}
