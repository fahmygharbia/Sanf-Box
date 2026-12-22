import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { dateOnly } from '../../core/format';
import { LanguageService } from '../../core/language';
import { ApiError, ProviderCredential, ProviderModel } from '../../core/models';
import { DialogComponent } from '../../shared/dialog';

interface ProviderRow {
  provider: string;
  label: string;
  role: string;
  stored: ProviderCredential | null;
  models: ProviderModel[];
  selected: string | null;
}

/**
 * The keys screen, as frame 03 draws it: the provider, its model as a dropdown with the vision mark on
 * each entry, and both key rows at once, each with its masked tail, its last-updated day and its own
 * "paste a new key" field. Replacing asks first, in frame 09's confirm.
 */
@Component({
  selector: 'app-admin-page',
  imports: [DialogComponent, FormsModule],
  templateUrl: './admin-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AdminPage implements OnInit {
  private readonly api = inject(PackApi);

  /** The screen's words come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly providers = signal<ProviderCredential[]>([]);
  protected readonly models = signal<Record<string, ProviderModel[]>>({});
  protected readonly chosen = signal('gemini');
  protected readonly note = signal('');
  protected readonly error = signal('');
  protected readonly modelsOpen = signal(false);

  /** What the provider last answered, as the API keeps it. Null fields mean the last build read fine. */
  protected readonly problem = signal<{ reader: string | null; status: number | null } | null>(null);

  /**
   * One line where the provider is configured. A 404 is a wrong model name, which is this screen's job to
   * fix; anything else says the models did not answer and that the pack was built from the post text.
   */
  protected readonly problemLine = computed(() => {
    const problem = this.problem();
    if (!problem?.reader) {
      return '';
    }

    return this.language.t(problem.status === 404 ? 'keys.problemNotFound' : 'keys.problemNoAnswer');
  });

  protected readonly dateOnly = dateOnly;

  protected readonly replaceOpen = signal(false);
  protected readonly replaceFor = signal<string | null>(null);
  protected readonly draft = signal('');
  protected readonly replaceError = signal('');

  protected readonly rows = computed<ProviderRow[]>(() => {
    const stored = this.providers();
    return ['gemini', 'cloudflare'].map((provider) => {
      const row = stored.find((entry) => entry.provider === provider) ?? null;
      return {
        provider,
        label: provider === 'gemini' ? 'Gemini' : 'Cloudflare',
        role: this.language.t(provider === 'gemini' ? 'keys.rolePrimary' : 'keys.roleBackup'),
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
    this.api.providerProblem().subscribe({
      next: (problem) => this.problem.set(problem),
      error: () => undefined,
    });

    this.api.providers().subscribe({
      next: (rows) => {
        this.providers.set(rows);
        for (const row of rows) {
          this.loadModels(row.provider);
        }
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'keys.readFailed')),
    });
  }

  /** A refusal the server sent: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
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
        this.note.set(this.language.t(row.supportsVision ? 'keys.modelSavedVision' : 'keys.modelSavedText'));
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'keys.modelFailed')),
    });
  }

  protected replaceLabel(): string {
    const row = this.rows().find((entry) => entry.provider === this.replaceFor());
    return row?.label ?? '';
  }

  protected setDraft(value: string): void {
    this.draft.set(value);
    this.replaceError.set('');
  }

  protected askReplace(row: ProviderRow): void {
    this.note.set('');
    this.error.set('');
    this.draft.set('');
    this.replaceError.set('');
    this.replaceFor.set(row.provider);
    this.replaceOpen.set(true);
  }

  protected cancelReplace(): void {
    this.replaceOpen.set(false);
    this.replaceFor.set(null);
  }

  protected confirmReplace(): void {
    const provider = this.replaceFor();
    const secret = this.draft().trim();
    if (!provider) {
      return;
    }

    if (!secret) {
      // A visible refusal, not a click that does nothing.
      this.replaceError.set(this.language.t('keys.pasteFirst'));
      return;
    }

    this.api.saveProvider(provider, secret).subscribe({
      next: (row) => {
        this.providers.update((rows) => [...rows.filter((entry) => entry.provider !== row.provider), row]);
        this.draft.set('');
        this.replaceOpen.set(false);
        this.replaceFor.set(null);
        this.note.set(this.language.t('keys.keyReplaced'));
        this.loadModels(provider);
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'keys.keyFailed')),
    });
  }
}
