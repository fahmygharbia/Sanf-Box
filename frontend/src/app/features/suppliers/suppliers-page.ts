import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';

import { Auth } from '../../core/auth';
import { ApiError } from '../../core/models';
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

  protected link(supplier: Supplier): string {
    return supplier.kind === 'telegram' ? 'https://t.me/' + supplier.value : supplier.value;
  }
}
