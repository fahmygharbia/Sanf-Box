import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute } from '@angular/router';

import { arabicDigits, money, stamp } from '../../core/format';
import { TableWrap } from '../../core/table-wrap';

/** One row of a published package, as the public link returns it. Nothing here is a source address or a contact. */
interface PublishedRow {
  name: string;
  code?: string | null;
  category?: string | null;
  unitPrice?: number | null;
  cartonPrice?: number | null;
  currency?: string | null;
  availability?: string | null;
  publishedAt: string;
}

interface PublishedPackage {
  supplierTitle: string;
  version: number;
  publishedAt: string;
  expiresAt: string;
  approvedPrice?: number | null;
  approvedPriceCurrency?: string | null;
  rows: PublishedRow[];
}

/**
 * The page a merchant opens from a link, with no account.
 *
 * It shows what the console showed when the package was published - every row, the prices as they were, the approved price beside
 * them - and it carries no source address and no contact detail, because the payload it renders never held one. The link's own
 * state is the server's answer: a package that was withdrawn or has run out of days is a sentence, not an empty table.
 */
@Component({
  selector: 'app-published-page',
  imports: [TableWrap],
  templateUrl: './published-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PublishedPage implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);

  protected readonly arabicDigits = arabicDigits;
  protected readonly money = money;
  protected readonly stamp = stamp;

  protected readonly payload = signal<PublishedPackage | null>(null);
  protected readonly loading = signal(false);
  /** Empty while the link works; the server's own sentence when it does not. */
  protected readonly message = signal('');
  /** What the merchant typed. The link alone opens nothing: the code arrives in a message of its own. */
  protected readonly code = signal('');
  /** True once a code has been sent, so the page can show the refusal above the box rather than a bare form. */
  protected readonly asked = signal(false);

  private readonly token = this.route.snapshot.paramMap.get('token') ?? '';

  ngOnInit(): void {
    // Nothing is asked of the server until a code is given. A page that fetched first would answer whether a publication exists to
    // anybody holding the link, which is exactly what the gate is for.
  }

  protected unlock(): void {
    const offered = this.code().trim().toUpperCase();
    if (!offered || this.loading()) {
      return;
    }

    this.loading.set(true);
    this.http
      .get<PublishedPackage>(`/api/published/${encodeURIComponent(this.token)}`, {
        headers: { 'X-Sanf-Code': offered },
      })
      .subscribe({
        next: (payload) => {
          this.payload.set(payload);
          this.loading.set(false);
          this.asked.set(true);
        },
        error: (failure: HttpErrorResponse) => {
          // The server's own sentence, which is the same one for a wrong code and for a link nobody published.
          this.message.set(
            failure?.error?.error ?? 'اللينك ده مش متاح دلوقتي. جرّب تاني بعد شوية.',
          );
          this.loading.set(false);
          this.asked.set(true);
        },
      });
  }
}
