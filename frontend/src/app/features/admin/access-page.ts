import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';

import { ALLOWANCE_RANGE, API_BASE } from '../../core/config';
import { dateOnly, latinDigits, stamp, megabytes, cacheReader } from '../../core/format';
import { LanguageService } from '../../core/language';

type BulkAction = 'revoke' | 'delete' | 'allowance';
import { AccountRow, ApiError } from '../../core/models';
import { TableWrap } from '../../core/table-wrap';
import { DialogComponent } from '../../shared/dialog';

/**
 * The access screen: who may sign in, what they may do, and how many tries they have left. A form is
 * never inline above the table - adding an email is a button and a modal.
 */
@Component({
  selector: 'app-access-page',
  imports: [DialogComponent, FormsModule, TableWrap],
  templateUrl: './access-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AccessPage implements OnInit {
  private readonly http = inject(HttpClient);

  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly stamp = stamp;
  protected readonly dateOnly = dateOnly;
  protected readonly latinDigits = latinDigits;
  protected readonly rows = signal<AccountRow[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');
  protected readonly modalOpen = signal(false);
  protected readonly selected = signal<ReadonlySet<string>>(new Set<string>());
  protected readonly counterDraft = signal('30');
  protected readonly bulk = signal<{ action: BulkAction; count: number } | null>(null);
  protected readonly draftEmail = signal('');
  protected readonly rowConfirm = signal<{ action: 'revoke' | 'reset' | 'delete'; row: AccountRow } | null>(null);
  protected readonly draftAllowance = signal(30);

  /** Whether a search that came back empty spends a try. Off is how the tool ships. */
  protected readonly countEmptySearches = signal(false);

  /** How much of the table everyone sees. Admin-only here, and the API refuses anyone else. */
  protected readonly tableSampleSize = signal(20);
  protected readonly settingsNote = signal('');

  /** What is cached right now, so the cache is something he can see and empty, not a rumour. */
  protected readonly cacheRows = signal<CacheRow[]>([]);
  protected readonly cacheNote = signal('');
  protected readonly confirmClear = signal(false);

  /** His explicit choice: no provider at all, the local reader only. Wins over every key. */
  protected readonly localOnly = signal(false);

  /** A provider switched off is never called, even when its key is present and valid. */
  protected readonly geminiEnabled = signal(true);
  protected readonly cloudflareEnabled = signal(true);

  protected readonly allSelected = computed(() => {
    const rows = this.rows().filter((row) => row.role !== 'Owner');
    return rows.length > 0 && rows.every((row) => this.selected().has(row.id));
  });

  ngOnInit(): void {
    this.load();
    this.loadSettings();
    this.loadCache();
  }

  /** The cached packs, newest first: source, when, which reader, how big. */
  private loadCache(): void {
    this.http.get<CacheRow[]>(`${API_BASE}/cache`).subscribe({
      next: (rows) => this.cacheRows.set(rows),
      error: () => this.cacheRows.set([]),
    });
  }

  protected deleteCacheEntry(id: string): void {
    this.http.delete<{ deleted: string }>(`${API_BASE}/cache/${id}`).subscribe({
      next: () => {
        this.cacheNote.set(this.language.t('access.cacheDeleted'));
        this.loadCache();
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.deleteFailed')),
    });
  }

  protected clearCache(): void {
    if (!this.confirmClear()) {
      this.confirmClear.set(true);
      return;
    }

    this.http.delete<{ cleared: number }>(`${API_BASE}/cache`).subscribe({
      next: (answer) => {
        this.confirmClear.set(false);
        this.cacheNote.set(this.language.t('access.cacheCleared', { count: answer.cleared }));
        this.loadCache();
      },
      error: (error: { error?: ApiError }) => {
        this.confirmClear.set(false);
        this.error.set(this.serverError(error?.error?.error, 'access.clearFailed'));
      },
    });
  }

  // Both of these had their own answer: a size in ميجا/كيلو where the cache screen prints م.ب, and a date through the browser's
  // ar-EG locale, which prints ٢٠٢٦/١٢/١٨ where every other screen prints ١٨ ديسمبر ٢٠٢٦. Two paths to one rule again - they call the
  // shared helpers now, so the two screens cannot disagree about how a date or a size is written.
  protected readonly cacheSize = megabytes;
  protected readonly cacheDate = stamp;
  protected readonly cacheReader = cacheReader;

  private loadSettings(): void {
    this.http
      .get<{
        tableSampleSize: number;
        countEmptySearches: boolean;
        localOnly: boolean;
        geminiEnabled: boolean;
        cloudflareEnabled: boolean;
      }>(`${API_BASE}/settings`)
      .subscribe({
        next: (settings) => {
          // A setting the server does not send keeps the value the screen already has. Taking a missing number as-is blanked
          // the field, which leaves an owner unable to tell what the sample is - and the sample has a default whether or not
          // this response carried one.
          this.countEmptySearches.set(settings.countEmptySearches ?? this.countEmptySearches());
          this.tableSampleSize.set(
            Number.isInteger(settings.tableSampleSize) && settings.tableSampleSize > 0
              ? settings.tableSampleSize
              : this.tableSampleSize(),
          );
          this.localOnly.set(settings.localOnly ?? this.localOnly());
          this.geminiEnabled.set(settings.geminiEnabled ?? this.geminiEnabled());
          this.cloudflareEnabled.set(settings.cloudflareEnabled ?? this.cloudflareEnabled());
        },
        error: () => undefined,
      });
  }

  /** The switch writes the whole setting, so the other values travel with it unchanged. */
  protected setCountEmptySearches(value: boolean): void {
    this.saveSettings(this.tableSampleSize(), value);
  }

  /** No provider at all: the build uses the local reader even when a key is stored. */
  protected setLocalOnly(value: boolean): void {
    this.localOnly.set(value);
    this.saveSettings(this.tableSampleSize(), this.countEmptySearches());
  }

  protected setProviderEnabled(provider: 'gemini' | 'cloudflare', value: boolean): void {
    if (provider === 'gemini') {
      this.geminiEnabled.set(value);
    } else {
      this.cloudflareEnabled.set(value);
    }

    this.saveSettings(this.tableSampleSize(), this.countEmptySearches());
  }

  /** The sample the table shows. The files still carry every product, and the label says so. */
  protected setTableSampleSize(value: string): void {
    const typed = Number(latinDigits(value));
    if (!Number.isInteger(typed) || typed < 1 || typed > 500) {
      this.error.set(this.language.t('access.sampleRange', { min: 1, max: 500 }));
      return;
    }

    this.saveSettings(typed, this.countEmptySearches());
  }

  private saveSettings(tableSampleSize: number, countEmptySearches: boolean): void {
    this.http
      .put<{
        tableSampleSize: number;
        countEmptySearches: boolean;
        localOnly: boolean;
        geminiEnabled: boolean;
        cloudflareEnabled: boolean;
      }>(`${API_BASE}/settings`, {
        tableSampleSize,
        countEmptySearches,
        localOnly: this.localOnly(),
        geminiEnabled: this.geminiEnabled(),
        cloudflareEnabled: this.cloudflareEnabled(),
      })
      .subscribe({
        next: (saved) => {
          this.countEmptySearches.set(saved.countEmptySearches);
          this.tableSampleSize.set(saved.tableSampleSize);
          this.localOnly.set(saved.localOnly);
          this.geminiEnabled.set(saved.geminiEnabled);
          this.cloudflareEnabled.set(saved.cloudflareEnabled);
          this.settingsNote.set(this.language.t('access.settingsSaved'));
          this.error.set('');
        },
        error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.settingsFailed')),
      });
  }

  /** A refusal the server sent: its own words in Arabic, the screen's own sentence in English. */
  private serverError(error: string | undefined, fallbackKey: string): string {
    return this.language.isArabic() && error ? error : this.language.t(fallbackKey);
  }

  /** How many rows are selected, counted in the language's own plural. */
  protected selectedText(): string {
    const count = this.selected().size;
    return this.language.t(count === 1 ? 'access.selectedOne' : 'access.selected', { count });
  }

  /** The owner is never selectable, so no bulk action can ever be aimed at it. */
  protected toggle(row: AccountRow): void {
    if (row.role === 'Owner') {
      return;
    }

    this.selected.update((current) => {
      const next = new Set(current);
      if (next.has(row.id)) {
        next.delete(row.id);
      } else {
        next.add(row.id);
      }

      return next;
    });
  }

  protected toggleAll(): void {
    const rows = this.rows().filter((row) => row.role !== 'Owner');
    this.selected.set(this.allSelected() ? new Set<string>() : new Set(rows.map((row) => row.id)));
  }

  protected askBulk(action: BulkAction): void {
    this.error.set('');
    this.note.set('');
    this.bulk.set({ action, count: this.selected().size });
  }

  protected cancelBulk(): void {
    this.bulk.set(null);
  }

  /** One call for the whole selection, never a loop of single calls from here. */
  protected runBulk(): void {
    const pending = this.bulk();
    if (!pending || pending.count === 0) {
      return;
    }

    const allowance = pending.action === 'allowance' ? Number(latinDigits(this.counterDraft())) : null;
    if (pending.action === 'allowance') {
      const refusal = this.refusalFor(allowance ?? Number.NaN);
      if (refusal !== null) {
        this.error.set(refusal);
        return;
      }
    }

    this.http
      .post<{ applied: number; skipped: number }>(`${API_BASE}/accounts/bulk`, {
        action: pending.action,
        ids: [...this.selected()],
        allowance,
      })
      .subscribe({
        next: (result) => {
          this.bulk.set(null);
          this.selected.set(new Set<string>());
          this.note.set(
            this.language.t(
              pending.action === 'delete'
                ? 'access.bulkDeleted'
                : pending.action === 'revoke'
                  ? 'access.bulkRevoked'
                  : 'access.bulkAllowance',
              { count: result.applied },
            ),
          );
          this.load();
        },
        error: (error: { error?: ApiError }) => {
          this.bulk.set(null);
          this.error.set(this.serverError(error?.error?.error, 'access.bulkFailed'));
        },
      });
  }

  protected load(): void {
    this.http.get<AccountRow[]>(`${API_BASE}/accounts`).subscribe({
      next: (rows) => this.rows.set(rows),
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.accountsUnreadable')),
    });
  }

  /** The dialog's box is read in Arabic digits, so what is typed comes back as Arabic-Indic. */
  protected onDraftAllowance(value: string): void {
    this.draftAllowance.set(Number(latinDigits(value)) || 0);
  }

  protected openModal(): void {
    this.draftEmail.set('');
    this.draftAllowance.set(30);
    this.note.set('');
    this.error.set('');
    this.modalOpen.set(true);
  }

  protected closeModal(): void {
    this.modalOpen.set(false);
  }

  protected add(): void {
    const email = this.draftEmail().trim();
    if (!email) {
      this.error.set(this.language.t('access.writeEmail'));
      return;
    }

    this.http
      .post(`${API_BASE}/accounts`, { email, role: 'User', allowance: this.draftAllowance() })
      .subscribe({
        next: () => {
          this.modalOpen.set(false);
          this.note.set(this.language.t('access.emailAdded'));
          this.load();
        },
        error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.emailFailed')),
      });
  }

  protected setAllowance(row: AccountRow, allowance: number): void {
    this.http.put(`${API_BASE}/accounts/${row.id}/allowance`, { allowance }).subscribe({
      next: () => this.load(),
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.allowanceFailed')),
    });
  }

  /** A row action asks first: a stop and a credential change never fire from one click. */
  protected askRow(action: 'revoke' | 'reset' | 'delete', row: AccountRow): void {
    this.note.set('');
    this.error.set('');
    this.rowConfirm.set({ action, row });
  }

  protected cancelRow(): void {
    this.rowConfirm.set(null);
  }

  protected runRow(): void {
    const pending = this.rowConfirm();
    if (!pending) {
      return;
    }

    this.rowConfirm.set(null);
    if (pending.action === 'reset') {
      this.resetPassword(pending.row);
    } else if (pending.action === 'delete') {
      this.remove(pending.row);
    } else {
      this.revoke(pending.row);
    }
  }

  /** Gone, not stopped: the row, its counter and its reset links go with it, so it asks first. */
  protected remove(row: AccountRow): void {
    this.http.delete(`${API_BASE}/accounts/${row.id}`).subscribe({
      next: () => {
        this.note.set(this.language.t('access.accountDeleted'));
        this.selected.update((current) => {
          const next = new Set(current);
          next.delete(row.id);
          return next;
        });
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.accountDeleteFailed')),
    });
  }

  protected resetPassword(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/reset-password`, {}).subscribe({
      next: () => {
        this.note.set(this.language.t('access.passwordCleared'));
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.passwordClearFailed')),
    });
  }

  /** Stopping an account keeps its row and its counter; only the door closes. */
  protected revoke(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/revoke`, {}).subscribe({
      next: () => {
        this.note.set(this.language.t('access.revokedNote'));
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.revokeFailed')),
    });
  }

  protected reallow(row: AccountRow): void {
    this.http.post(`${API_BASE}/accounts/${row.id}/reallow`, {}).subscribe({
      next: () => this.load(),
      error: (error: { error?: ApiError }) => this.error.set(this.serverError(error?.error?.error, 'access.reallowFailed')),
    });
  }

  /** The one rule for the counter, shared with the bulk dialog: a whole number in the range, or a message. */
  private refusalFor(allowance: number): string | null {
    if (!Number.isFinite(allowance) || !Number.isInteger(allowance)) {
      return this.language.t('access.counterInteger');
    }

    if (allowance < ALLOWANCE_RANGE.min || allowance > ALLOWANCE_RANGE.max) {
      return this.language.t('access.counterRange', { max: ALLOWANCE_RANGE.max });
    }

    return null;
  }

  protected onAllowanceInput(row: AccountRow, value: string): void {
    // The box is read in Arabic digits, so what is typed comes back as Arabic-Indic.
    const allowance = Number(latinDigits(value));
    const refusal = this.refusalFor(allowance);
    if (refusal !== null) {
      this.error.set(refusal);
      return;
    }

    this.error.set('');
    this.setAllowance(row, allowance);
  }
}

/** One cached pack as the admin screen shows it. */
interface CacheRow {
  id: string;
  kind: string;
  source: string;
  builtAt: string;
  products: number;
  reader: string | null;
  docxBytes: number;
  pdfBytes: number;
  bytes: number;
}
