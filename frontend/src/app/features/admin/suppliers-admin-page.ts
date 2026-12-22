import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { contactKindWords } from '../../core/contact-words';
import { dateOnly } from '../../core/format';
import { LanguageService } from '../../core/language';
import { ApiError } from '../../core/models';
import { Supplier, SupplierContactRow, SupplierKind, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';
import { DialogComponent } from '../../shared/dialog';

/**
 * The admin suppliers screen: a button, a full table, and a modal for adding or editing. A form never
 * sits inline above the table.
 */
@Component({
  selector: 'app-suppliers-admin-page',
  imports: [DialogComponent, FormsModule, TableWrap],
  templateUrl: './suppliers-admin-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuppliersAdminPage implements OnInit {
  /** The screen's words come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  private readonly api = inject(SuppliersApi);

  protected readonly dateOnly = dateOnly;
  protected readonly rows = signal<Supplier[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');

  protected readonly formOpen = signal(false);
  protected readonly editing = signal<Supplier | null>(null);
  protected readonly draftKind = signal<SupplierKind>('telegram');
  protected readonly draftTitle = signal('');
  protected readonly draftValue = signal('');
  protected readonly draftTags = signal('');

  protected readonly contactsOpen = signal(false);
  protected readonly contactsFor = signal<Supplier | null>(null);
  protected readonly contacts = signal<SupplierContactRow[]>([]);
  protected readonly contactsState = signal('');
  protected readonly contactsReadAt = signal<string | null>(null);
  protected readonly copied = signal('');
  protected readonly draftContactKind = signal('whatsapp');
  protected readonly contactValue = signal('');
  protected readonly savingContact = signal(false);
  protected readonly contactError = signal('');

  protected readonly removeOpen = signal(false);
  protected readonly removing = signal<Supplier | null>(null);

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.api.list('telegram', '').subscribe({
      next: (channels) =>
        this.api.list('website', '').subscribe({
          // Channels and sites are one list, newest first: a supplier just added is at the top.
          next: (sites) => this.rows.set([...channels, ...sites].sort((left, right) => right.createdAt.localeCompare(left.createdAt))),
          error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('adminSuppliers.readFailed')),
        }),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('adminSuppliers.readFailed')),
    });
  }

  protected openAdd(): void {
    this.editing.set(null);
    this.draftKind.set('telegram');
    this.draftTitle.set('');
    this.draftValue.set('');
    this.draftTags.set('');
    this.note.set('');
    this.error.set('');
    this.formOpen.set(true);
  }

  protected openEdit(supplier: Supplier): void {
    this.editing.set(supplier);
    this.draftKind.set(supplier.kind);
    this.draftTitle.set(supplier.title);
    this.draftValue.set(supplier.value);
    this.draftTags.set(supplier.tags.join(this.language.language() === 'en' ? ', ' : '\u060c '));
    this.note.set('');
    this.error.set('');
    this.formOpen.set(true);
  }

  protected closeForm(): void {
    this.formOpen.set(false);
  }

  protected save(): void {
    const tags = this.draftTags()
      .split(/[,\u060c]/)
      .map((tag) => tag.trim())
      .filter((tag) => tag.length > 0);

    if (!this.draftTitle().trim()) {
      this.error.set(this.language.t('adminSuppliers.titleRequired'));
      return;
    }

    const editing = this.editing();
    const request = editing
      ? this.api.update(editing.id, { title: this.draftTitle().trim(), tags })
      : this.api.create({
          kind: this.draftKind(),
          value: this.draftValue().trim(),
          title: this.draftTitle().trim(),
          tags,
        });

    request.subscribe({
      next: () => {
        this.formOpen.set(false);
        this.note.set(editing ? this.language.t('adminSuppliers.saved') : this.language.t('adminSuppliers.added'));
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('adminSuppliers.saveFailed')),
    });
  }

  /**
   * The contacts this supplier's page published. Nothing is invented here: a supplier never read answers with no contacts and says so,
   * which is different from a supplier whose page carried none.
   */
  protected openContacts(supplier: Supplier): void {
    this.contactsFor.set(supplier);
    this.contacts.set([]);
    this.contactsState.set('loading');
    this.contactsReadAt.set(null);
    this.copied.set('');
    this.contactsOpen.set(true);

    this.api.contacts(supplier.id).subscribe({
      next: (answer) => {
        this.contacts.set(answer.contacts);
        this.contactsState.set(answer.state);
        this.contactsReadAt.set(answer.readAt);
      },
      error: (error: { error?: ApiError }) => {
        this.contactsState.set('failed');
        this.error.set(error?.error?.error ?? this.language.t('adminSuppliers.contactsFailed'));
      },
    });
  }

  protected closeContacts(): void {
    this.contactsOpen.set(false);
    this.contactsFor.set(null);
  }

  /** The kind in the operator's words, from the one mapping both screens read. */
  protected contactKind(kind: string): string {
    return contactKindWords(kind);
  }

  /** Records a contact by hand. The server decides what a valid number or address is; this only carries what was typed. */
  protected recordContact(): void {
    const supplier = this.contactsFor();
    if (!supplier || !this.contactValue().trim()) {
      this.contactError.set(this.language.t('adminSuppliers.contactRequired'));
      return;
    }

    this.savingContact.set(true);
    this.contactError.set('');

    this.api.recordContact(supplier.id, this.draftContactKind(), this.contactValue().trim()).subscribe({
      next: () => {
        this.savingContact.set(false);
        this.contactValue.set('');
        this.openContacts(supplier);
      },
      error: (error: { error?: ApiError }) => {
        this.savingContact.set(false);
        this.contactError.set(error?.error?.error ?? this.language.t('adminSuppliers.contactFailed'));
      },
    });
  }

  /** Where a contact came from, in the operator's words: a page reading or somebody's own record. */
  protected originWords(origin: string): string {
    return origin === 'typed' ? this.language.t('adminSuppliers.originTyped') : this.language.t('adminSuppliers.originPage');
  }

  /** The ready-to-send message, copied rather than opened: nothing is sent from here. */
  protected copy(contact: SupplierContactRow): void {
    navigator.clipboard?.writeText(contact.compose).then(
      () => this.copied.set(contact.value),
      () => this.copied.set(''),
    );
  }

  protected askRemove(supplier: Supplier): void {
    this.removing.set(supplier);
    this.removeOpen.set(true);
  }

  protected cancelRemove(): void {
    this.removeOpen.set(false);
    this.removing.set(null);
  }

  protected confirmRemove(): void {
    const supplier = this.removing();
    if (!supplier) {
      return;
    }

    this.api.remove(supplier.id).subscribe({
      next: () => {
        this.removeOpen.set(false);
        this.removing.set(null);
        this.note.set(this.language.t('adminSuppliers.removed'));
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? this.language.t('adminSuppliers.removeFailed')),
    });
  }
}
