import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import { Auth } from '../../core/auth';
import { ContactsApi, SupplierContactsView } from '../../core/contacts';
import { contactKindWords } from '../../core/contact-words';
import { LanguageService } from '../../core/language';
import { ApiError, PackSummary } from '../../core/models';
import { Supplier, SupplierKind, SuppliersApi } from '../../core/suppliers';
import { DialogComponent } from '../../shared/dialog';

/**
 * The suppliers screen: two tabs, a search, and a card per supplier. Reading is open to any allowed
 * account; adding and editing live on the admin screen behind the same authorization rule.
 */
@Component({
  selector: 'app-suppliers-page',
  imports: [DialogComponent, FormsModule],
  templateUrl: './suppliers-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuppliersPage implements OnInit {
  private readonly api = inject(SuppliersApi);
  private readonly contactsApi = inject(ContactsApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly auth = inject(Auth);

  protected readonly kind = signal<SupplierKind>('telegram');
  protected readonly query = signal('');
  protected readonly rows = signal<Supplier[]>([]);
  protected readonly error = signal('');
  protected readonly note = signal('');
  /** The screen's words and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  /** The supplier whose contacts are open, and what the newest reading says about them. */
  protected readonly contactsFor = signal<string | null>(null);
  protected readonly contactsView = signal<SupplierContactsView | null>(null);
  protected readonly contactsError = signal('');
  protected readonly contactsLoading = signal(false);
  protected readonly copied = signal('');

  /** The message a person writes here, and the composed links the API answers for it. Nothing is sent from this screen: the
   *  link it hands over opens the supplier's own chat or mail with the words in it, and the person presses send there. */
  protected readonly composeText = signal('');
  protected readonly composeView = signal<SupplierContactsView | null>(null);
  protected readonly composeError = signal('');
  protected readonly composeAsking = signal(false);
  private composeTimer: ReturnType<typeof setTimeout> | null = null;

  protected readonly downloadOpen = signal(false);
  protected readonly downloading = signal<Supplier | null>(null);
  protected readonly busy = signal(false);

  ngOnInit(): void {
    // The tab is in the address, so /suppliers?kind=website opens the sites and not the channels.
    this.kind.set(this.kindFromUrl());
    this.load();
  }

  protected choose(kind: SupplierKind): void {
    if (this.kind() === kind) {
      return;
    }

    this.kind.set(kind);
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { kind },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
    this.load();
  }

  private kindFromUrl(): SupplierKind {
    return this.route.snapshot.queryParamMap.get('kind') === 'website' ? 'website' : 'telegram';
  }

  protected search(value: string): void {
    this.query.set(value);
    this.load();
  }

  protected load(): void {
    this.api.list(this.kind(), this.query()).subscribe({
      next: (rows) => {
        this.error.set('');
        this.rows.set(rows);
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ الموردين.'),
    });
  }

  /**
   * The contacts of one supplier, as its newest reading found them. Nothing is composed here: the link comes from the API,
   * built from the value the page printed, and copying hands the person the exact value the supplier published.
   */
  protected toggleContacts(supplier: Supplier): void {
    if (this.contactsFor() === supplier.id) {
      this.contactsFor.set(null);
      this.contactsView.set(null);
      this.contactsError.set('');
      return;
    }

    this.contactsFor.set(supplier.id);
    this.contactsView.set(null);
    this.contactsError.set('');
    this.contactsLoading.set(true);
    this.composeText.set('');
    this.composeView.set(null);
    this.composeError.set('');
    this.composeAsking.set(false);

    this.contactsApi.read(supplier.id).subscribe({
      next: (view) => {
        this.contactsView.set(view);
        this.contactsLoading.set(false);
      },
      error: (failure: { error?: ApiError }) => {
        this.contactsError.set(failure?.error?.error ?? 'مقدرتش أقرأ وسائل التواصل.');
        this.contactsLoading.set(false);
      },
    });
  }

  /** Typing is quiet for a moment before the link is asked for, so a sentence does not become a request per letter. */
  protected onCompose(supplier: Supplier, text: string): void {
    this.composeText.set(text);
    this.composeError.set('');

    if (this.composeTimer) {
      clearTimeout(this.composeTimer);
    }

    if (!text.trim()) {
      this.composeView.set(null);
      this.composeAsking.set(false);
      return;
    }

    this.composeAsking.set(true);
    this.composeTimer = setTimeout(() => {
      this.contactsApi.read(supplier.id, text).subscribe({
        next: (view) => {
          this.composeView.set(view);
          this.composeAsking.set(false);
        },
        error: (failure: { error?: ApiError }) => {
          this.composeError.set(failure?.error?.error ?? 'مقدرتش أجهز الرسالة.');
          this.composeAsking.set(false);
        },
      });
    }, 350);
  }

  /** The contacts that can take a message, with the words already in their link. A username or a website is not one. */
  protected composeTargets(): { kind: string; value: string; compose: string }[] {
    const view = this.composeView();
    if (!view) {
      return [];
    }

    return view.contacts
      .filter((contact) => contact.compose)
      .map((contact) => ({ kind: contact.kind, value: contact.value, compose: contact.compose as string }));
  }

  /** The kind in the operator's words, from the one mapping both screens read, in the interface's language. */
  protected kindLabel(kind: string): string {
    return contactKindWords(kind, this.language.language());
  }

  protected async copy(value: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(value);
      this.copied.set(value);
    } catch {
      this.copied.set('');
    }
  }

  /** A download costs one of the account's tries, so it asks first and says what it costs. */
  protected askDownload(supplier: Supplier): void {
    this.error.set('');
    this.note.set('');
    this.downloading.set(supplier);
    this.downloadOpen.set(true);
  }

  protected cancelDownload(): void {
    this.downloadOpen.set(false);
    this.downloading.set(null);
  }

  protected confirmDownload(): void {
    const supplier = this.downloading();
    if (!supplier || this.busy()) {
      return;
    }

    this.busy.set(true);
    this.api.download(supplier.id).subscribe({
      next: (summary) => {
        this.busy.set(false);
        this.downloadOpen.set(false);
        this.downloading.set(null);
        this.note.set('الملفات جاهزة، والتنزيل اتخصم من الكاونتر.');
        this.save(summary);
        this.auth.load();
      },
      error: (error: { error?: ApiError }) => {
        this.busy.set(false);
        this.downloadOpen.set(false);
        this.downloading.set(null);
        // A pull that produced nothing usable is not charged, and the reason is the whole answer.
        this.error.set(error?.error?.error ?? 'مقدرتش أنزّل بيانات المورد.');
      },
    });
  }

  /** Both files leave the browser the same way the results card's two links do. */
  private save(summary: PackSummary): void {
    const files = [
      { href: summary.docx, name: summary.docxName },
      { href: summary.pdf, name: summary.pdfName },
      { href: summary.xlsx, name: summary.xlsxName },
    ];
    for (const file of files) {
      if (!file.href) {
        continue;
      }

      const link = document.createElement('a');
      link.href = file.href;
      link.download = file.name || '';
      document.body.appendChild(link);
      link.click();
      link.remove();
    }
  }

  protected link(supplier: Supplier): string {
    return supplier.kind === 'telegram' ? 'https://t.me/' + supplier.value : supplier.value;
  }
}
