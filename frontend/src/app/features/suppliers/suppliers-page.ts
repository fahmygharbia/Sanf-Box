import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import { Auth } from '../../core/auth';
import { arabicDigits } from '../../core/format';
import { ApiError, PackSummary } from '../../core/models';
import { Supplier, SupplierKind, SuppliersApi } from '../../core/suppliers';

/**
 * The suppliers screen: two tabs, a search, and a card per supplier. Reading is open to any allowed
 * account; adding and editing live on the admin screen behind the same authorization rule.
 */
@Component({
  selector: 'app-suppliers-page',
  imports: [FormsModule],
  templateUrl: './suppliers-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SuppliersPage implements OnInit {
  private readonly api = inject(SuppliersApi);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly auth = inject(Auth);

  protected readonly kind = signal<SupplierKind>('telegram');
  protected readonly query = signal('');
  protected readonly rows = signal<Supplier[]>([]);
  protected readonly error = signal('');
  protected readonly note = signal('');
  protected readonly arabicDigits = arabicDigits;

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
