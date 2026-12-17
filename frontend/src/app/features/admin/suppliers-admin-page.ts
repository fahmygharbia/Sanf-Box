import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { dateOnly } from '../../core/format';
import { ApiError } from '../../core/models';
import { Supplier, SupplierKind, SuppliersApi } from '../../core/suppliers';
import { TableWrap } from '../../core/table-wrap';

/**
 * The admin suppliers screen: a button, a full table, and a modal for adding or editing. A form never
 * sits inline above the table.
 */
@Component({
  selector: 'app-suppliers-admin-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './suppliers-admin-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuppliersAdminPage implements OnInit {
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
          error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ الموردين.'),
        }),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ الموردين.'),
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
    this.draftTags.set(supplier.tags.join('، '));
    this.note.set('');
    this.error.set('');
    this.formOpen.set(true);
  }

  protected closeForm(): void {
    this.formOpen.set(false);
  }

  protected save(): void {
    const tags = this.draftTags()
      .split(/[,،]/)
      .map((tag) => tag.trim())
      .filter((tag) => tag.length > 0);

    if (!this.draftTitle().trim()) {
      this.error.set('اكتب عنوان للمورد.');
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
        this.note.set(editing ? 'المورد اتعدل.' : 'المورد اتضاف.');
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'المورد ماتحفظش.'),
    });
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
        this.note.set('المورد اتشال من القائمة.');
        this.load();
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'المورد ماتشالش.'),
    });
  }
}
