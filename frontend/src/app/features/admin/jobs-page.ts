import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';

import { JobsApi } from '../../core/jobs';
import { ApiError, JobRow } from '../../core/models';
import { arabicDigits, jobKind, jobState, stamp } from '../../core/format';
import { TableWrap } from '../../core/table-wrap';

/**
 * The jobs screen: what the queue holds, where each job got to, and why one stopped. It reads the queue's own answer and
 * shows every field it carries, because a job that failed is only useful if the reason is on the screen and not in a log
 * somebody has to go and find.
 */
@Component({
  selector: 'app-jobs-page',
  templateUrl: './jobs-page.html',
  imports: [TableWrap],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class JobsPage implements OnInit {
  private readonly api = inject(JobsApi);

  protected readonly stamp = stamp;
  protected readonly jobState = jobState;
  protected readonly jobKind = jobKind;
  protected readonly arabicDigits = arabicDigits;
  protected readonly jobs = signal<JobRow[]>([]);
  protected readonly loading = signal(true);
  protected readonly error = signal('');
  protected readonly selected = signal<JobRow | null>(null);

  /** How many of each state are in the list, so the top of the screen says something before the table is read. */
  protected readonly counts = computed(() => {
    const byStatus = new Map<string, number>();
    for (const job of this.jobs()) {
      byStatus.set(job.status, (byStatus.get(job.status) ?? 0) + 1);
    }
    return [...byStatus.entries()].sort((left, right) => right[1] - left[1]);
  });

  ngOnInit(): void {
    this.load();
  }

  protected load(): void {
    this.loading.set(true);
    this.error.set('');
    this.api.list().subscribe({
      next: (answer) => {
        this.jobs.set(answer.jobs);
        this.loading.set(false);

        // A row that was open keeps its place when the list is reloaded, unless it is gone.
        const open = this.selected();
        this.selected.set(open === null ? null : (answer.jobs.find((job) => job.id === open.id) ?? null));
      },
      // The API answers its refusals as { error }: the screen shows that sentence when there is one.
      error: (failure: { error?: ApiError }) => {
        this.error.set(failure?.error?.error ?? 'مش قادرين نجيب المهام دلوقتي.');
        this.loading.set(false);
      },
    });
  }

  protected open(job: JobRow): void {
    this.selected.set(job);
  }

  protected close(): void {
    this.selected.set(null);
  }
}
