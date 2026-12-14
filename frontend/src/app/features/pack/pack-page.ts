import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { PackApi } from '../../core/api';
import { DAYS_RANGE, DEFAULT_DAYS } from '../../core/config';
import { arabicDigits, orDash, statsLine } from '../../core/format';
import { ApiError, PackSummary } from '../../core/models';

type Phase = 'idle' | 'building' | 'done' | 'failed';

/** The pack screen: a channel in, a Word and a PDF out. */
@Component({
  selector: 'app-pack-page',
  imports: [FormsModule],
  templateUrl: './pack-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PackPage implements OnInit {
  private readonly api = inject(PackApi);
  private readonly route = inject(ActivatedRoute);

  protected readonly daysRange = DAYS_RANGE;
  protected readonly channel = signal('');
  protected readonly days = signal(DEFAULT_DAYS);
  protected readonly readPictures = signal(true);
  protected readonly phase = signal<Phase>('idle');
  protected readonly message = signal('');
  protected readonly summary = signal<PackSummary | null>(null);

  protected readonly busy = computed(() => this.phase() === 'building');
  protected readonly stats = computed(() => {
    const summary = this.summary();
    if (!summary) {
      return '';
    }

    return statsLine(summary.stats.products, summary.stats.postsRead, summary.stats.duplicatesCollapsed);
  });

  protected readonly orDash = orDash;

  /** A link can carry the request: ?channel=kidsworldstore&days=30&pictures=0 builds it on arrival. */
  ngOnInit(): void {
    const params = this.route.snapshot.queryParamMap;
    const channel = params.get('channel');
    if (!channel) {
      return;
    }

    this.channel.set(channel);
    const days = Number(params.get('days'));
    if (Number.isFinite(days) && days > 0) {
      this.days.set(days);
    }

    this.readPictures.set(params.get('pictures') !== '0');
    this.build();
  }
  protected readonly arabicDigits = arabicDigits;

  protected build(): void {
    const channel = this.channel().trim().replace(/^@/, '');
    if (!channel) {
      this.fail('اكتب اسم القناة الأول.');
      return;
    }

    this.summary.set(null);
    this.phase.set('building');
    this.message.set('بنجهز الباك… القناة اللي فيها بوستات كتير بتاخد دقيقة أو أكتر.');

    this.api.build({ channel, days: this.days(), readPictures: this.readPictures() }).subscribe({
      next: (summary) => {
        this.summary.set(summary);
        this.phase.set('done');
        this.message.set('خلص. الملفين جاهزين تحت.');
      },
      error: (error: { error?: ApiError; status?: number }) => {
        this.fail(error?.error?.error ?? 'حصلت مشكلة في بناء الباك.');
      },
    });
  }

  private fail(message: string): void {
    this.phase.set('failed');
    this.message.set(message);
  }
}
