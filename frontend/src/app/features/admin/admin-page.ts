import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { ApiError, ProviderCredential } from '../../core/models';

/**
 * The admin screen: the provider keys, on their own page. It used to be a card under the build form,
 * where it read as a leftover at the bottom of the page; a settings area belongs to its own place,
 * reached from the header, and the build screen stays about building a pack.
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

  protected readonly rows = computed(() => {
    const stored = this.providers();
    return ['gemini', 'cloudflare'].map((provider) => ({
      provider,
      label: provider === 'gemini' ? 'Gemini (الأساسي)' : 'Cloudflare (الاحتياطي)',
      state: stored.find((row) => row.provider === provider)?.maskedTail ?? null,
      draft: this.draft()[provider] ?? '',
    }));
  });

  ngOnInit(): void {
    this.api.providers().subscribe({
      next: (rows) => this.providers.set(rows),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ المفاتيح المحفوظة.'),
    });
  }

  protected typeSecret(provider: string, value: string): void {
    this.draft.update((current) => ({ ...current, [provider]: value }));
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
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'المفتاح ماتحفظش.'),
    });
  }
}
