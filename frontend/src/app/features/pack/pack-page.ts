import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { FormsModule } from '@angular/forms';

import { HttpClient } from '@angular/common/http';
import { PackApi } from '../../core/api';
import { API_BASE, DAYS_RANGE, DEFAULT_DAYS } from '../../core/config';
import { Auth } from '../../core/auth';
import { LanguageService } from '../../core/language';
import { BuildHub } from '../../core/build-hub';
import { latinDigits, orDash } from '../../core/format';
import { ApiError, BuildProgress, OcrReadiness, PackPlan, PackSummary } from '../../core/models';
import { TableWrap } from '../../core/table-wrap';

type Phase = 'idle' | 'building' | 'done' | 'failed';

/** A shop's address carries a dot or a scheme; a channel handle carries neither. */
const looksLikeStore = (value: string): boolean => /^(https?:\/\/)?[^\s@]+\.[a-z]{2,}/i.test(value.trim());

/** The pack screen: a channel or a shop in, a Word and a PDF out. */
@Component({
  selector: 'app-pack-page',
  imports: [FormsModule, TableWrap],
  templateUrl: './pack-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PackPage implements OnInit {
  private readonly api = inject(PackApi);
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly hub = inject(BuildHub);
  protected readonly auth = inject(Auth);

  /** The screen's strings and digits come from the interface language, so one switch turns the whole page. */
  protected readonly language = inject(LanguageService);

  protected readonly daysRange = DAYS_RANGE;

  /** How many rows he wants to read at a time. His choice, on the screen, not a constant in the build. */
  /** How many products the table shows at all: a sample of the pack, not a page of it. */
  protected readonly sampleSize = signal(20);

  /** One number decides how many rows show (the admin's sample). The pager only walks that sample. */
  protected readonly pageSize = 20;
  protected readonly page = signal(0);
  protected readonly source = signal('');
  protected readonly days = signal(DEFAULT_DAYS);


  /** What is left of this account's tries, read from the account rather than counted on the screen. */
  protected readonly attempts = computed(() => {
    const me = this.auth.me();
    if (me?.role === 'Owner' || me?.remaining === undefined) {
      return '';
    }

    return this.language.number(me.remaining);
  });

  /** The owner has no counter at all, so the line says that instead of a budget he does not have. */
  protected readonly unlimited = computed(() => this.auth.me()?.role === 'Owner');

  protected readonly allowanceLine = computed(() => this.language.number(this.auth.me()?.allowance ?? 0));

  /** The days box is read in Arabic digits, so what is typed comes back as Arabic-Indic and is clamped. */
  protected setDays(value: string): void {
    const typed = Number(latinDigits(value));
    if (!Number.isFinite(typed)) {
      return;
    }

    this.days.set(Math.min(this.daysRange.max, Math.max(this.daysRange.min, Math.trunc(typed))));
    this.startOver();
  }

  /** What the period holds, asked only when he asks: one preview page, so it is cheap. */
  protected readonly periodCount = signal('');
  protected readonly periodWarning = signal('');
  protected readonly counting = signal(false);

  /**
   * The search an estimate was computed for: the source and the days, as one key. It is kept with the
   * estimate so the line can be checked before it is shown, and a line that belongs to another channel
   * can never appear against this one.
   */
  private readonly estimatedFor = signal<string | null>(null);

  /** What the screen is asking about right now. */
  private readonly searchKey = computed(() => this.source().trim().toLowerCase() + '|' + this.days());

  /** True only when the estimate on the screen belongs to the search on the screen. */
  protected readonly estimateMatches = computed(() => this.estimatedFor() === this.searchKey());

  /**
   * A new search starts with nothing from the last one. Every piece of state a build writes lives here, and
   * both the inputs and the start of a build call it, so there is no path where an old value is shown
   * against a new search.
   */
  private startOver(): void {
    this.stopWatching();
    this.periodCount.set('');
    this.periodWarning.set('');
    this.estimatedFor.set(null);
    this.counting.set(false);
    this.phase.set('idle');
    this.message.set('');
    this.expired.set(false);
    this.summary.set(null);
    this.progress.set(null);
    this.failure.set(null);
    this.page.set(0);
  }

  /** Typing a different source is a different search: nothing from the last one stays on the screen. */
  protected changeSource(value: string): void {
    this.source.set(value);
    this.startOver();
  }

  protected countPeriod(): void {
    const typed = this.source().trim().replace(/^@/, '');
    if (!typed || looksLikeStore(typed)) {
      this.periodCount.set('');
      this.periodWarning.set('');
      this.estimatedFor.set(null);
      return;
    }

    this.counting.set(true);
    this.api.countPosts(typed, this.days()).subscribe({
      next: (answer) => {
        this.counting.set(false);
        this.periodCount.set(this.language.t('pack.periodCount', { n: answer.estimated }));
        // The estimate is stamped with the search it belongs to, so it can be checked before it is shown.
        this.estimatedFor.set(this.searchKey());

        // A period that holds thousands of posts is a long build, and he should know that before he starts
        // rather than discovering it. The estimate comes from one page, so the line says "حوالي".
        if (answer.estimated > 300) {
          const low = Math.max(1, Math.round((answer.estimated / 10) * 1.8 / 60));
          const high = Math.max(2, Math.round((answer.estimated / 10) * 5 / 60));
          this.periodWarning.set(this.language.t('pack.periodBig', { low, high }));
        } else {
          this.periodWarning.set('');
        }
      },
      error: () => {
        this.counting.set(false);
        this.periodCount.set(this.language.t('pack.periodUnknown'));
        this.periodWarning.set('');
        this.estimatedFor.set(this.searchKey());
      },
    });
  }

  /** A shop's link carries a dot or a scheme; anything else is read as a Telegram handle. */
  protected readonly isStore = computed(() => looksLikeStore(this.source()));
  protected readonly readPictures = signal(true);
  protected readonly phase = signal<Phase>('idle');
  protected readonly message = signal('');
  protected readonly summary = signal<PackSummary | null>(null);

  /** Which path the next build will take, read from the model he picked, before he presses the button. */
  /** The link outlived its window: the files are gone even though the pack was built. */
  protected readonly expired = signal(false);

  /** The API's own answer about the next build's path; the screen only displays it. */
  protected readonly plan = signal<PackPlan | null>(null);

  /** What the running build is doing, polled while it runs so a long build never looks like a hang. */
  protected readonly progress = signal<BuildProgress | null>(null);

  /** The build is over and nothing came back: the screen offers to start it again rather than leaving a dead id. */
  protected readonly canRestart = signal(false);
  private poller: ReturnType<typeof setInterval> | null = null;

  /** One line the person can read while waiting: the stage, and how far it has got. */
  protected readonly progressLine = computed(() => {
    const running = this.progress();
    if (!running || running.finished) {
      return '';
    }

    const parts = [running.stageLabel];
    if (running.postsRead > 0) {
      parts.push(this.language.t('pack.postsRead', { n: running.postsRead }));
    }

    if (running.picturesTotal > 0) {
      parts.push(this.language.t('pack.picturesOf', { n: running.picturesRead, total: running.picturesTotal }));
    } else if (running.picturesRead > 0) {
      parts.push(this.language.t('pack.pictures', { n: running.picturesRead }));
    }

    if (running.productsFound > 0) {
      parts.push(this.language.t('pack.products', { n: running.productsFound }));
    }

    return parts.join(' — ');
  });

  /** The log the panel shows: the server's lines, newest last, short enough for a phone. */
  protected readonly logLines = computed(() => (this.progress()?.log ?? []).slice(-14));

  /** What the local reader can do here. Null until the API answers, so nothing is said before it does. */
  protected readonly ocr = signal<OcrReadiness | null>(null);

  protected readonly busy = computed(() => this.phase() === 'building');
  protected readonly stats = computed(() => {
    const summary = this.summary();
    if (!summary) {
      return '';
    }

    return this.language.t('pack.statsLine', {
      products: summary.stats.products,
      posts: summary.stats.postsRead,
      duplicates: summary.stats.duplicatesCollapsed,
    });
  });

  protected readonly orDash = orDash;

  /** The rows on this page of the table, and how many pages there are. */
  protected readonly sampled = computed(() => {
    const pack = this.summary();
    return pack ? pack.products.slice(0, this.sampleSize()) : [];
  });

  protected readonly visibleProducts = computed(() => {
    const start = this.page() * this.pageSize;
    return this.sampled().slice(start, start + this.pageSize);
  });

  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.sampled().length / this.pageSize)));

  /** How much of the pack the table is showing, said plainly so the sample cannot be mistaken for the pack. */
  protected readonly sampleLine = computed(() => {
    // What the build found, not how many rows the API sent: the sentence is about the pack, not the payload.
    const found = this.summary()?.stats.products ?? 0;
    const shown = this.sampled().length;
    if (found === 0) {
      return '';
    }

    if (shown >= found) {
      return this.language.t('pack.foundAll', { n: found });
    }

    // One sentence that names both numbers and says why they differ: "عينة من ٢٠ من أصل ٥٠" named neither.
    return this.language.t('pack.foundSample', { n: found, shown });
  });

  /** The admin sets this on the permissions screen; here it is only read, and the line above the table says it. */
  private loadSettings(): void {
    this.http
      .get<{ tableSampleSize: number }>(`${API_BASE}/settings`)
      .subscribe({
        next: (settings) => this.sampleSize.set(settings.tableSampleSize),
        error: () => undefined,
      });
  }

  protected turn(by: number): void {
    this.page.update((current) => Math.min(this.pages() - 1, Math.max(0, current + by)));
  }

  /** Why the local reader ran, in his words rather than the API's. */
  protected readonly readerReason = computed(() => {
    switch (this.summary()?.readerNote) {
      case 'local-only':
        return this.language.t('pack.providersOff');
      case 'provider-off':
        return this.language.t('pack.providerOffInSettings');
      case 'no-key':
        return this.language.t('pack.noKey');
      case 'model-not-picked':
        return this.language.t('pack.keyNoModel');
      case 'model-not-vision':
        return this.language.t('pack.modelNoPictures');

      // The models failed and the local reader built the pack from the post text. One sentence, no status
      // codes: the provider's own words are in the log, not on a merchant's screen.
      case 'vision-failed':
        return this.language.t('pack.pictureReadFailed');
      case 'vision-some-posts-failed':
        return this.language.t('pack.modelPartial');
      default:
        return '';
    }
  });

  /** The pack's own build time, so a cached pack cannot pass for a fresh one. */
  protected readonly builtAt = computed(() => {
    const stamp = this.summary()?.builtAt;
    return stamp ? new Date(stamp).toLocaleString('ar-EG') : '';
  });

  /** A link can carry the request: ?channel=kidsworldstore&days=30&pictures=0 builds it on arrival. */
  /** The path is the API's decision, so the line here is the same answer the build acts on. */
  private loadPlan(): void {
    this.api.plan().subscribe({
      next: (plan) => this.plan.set(plan),
      error: () => this.plan.set(null),
    });
  }

  /** The local reader's own answer, so a machine that cannot read says so before the button is pressed. */
  private loadOcr(): void {
    this.api.ocr().subscribe({
      next: (readiness) => this.ocr.set(readiness),
      error: () => this.ocr.set(null),
    });
  }

  ngOnInit(): void {
    this.loadPlan();
    this.loadOcr();
    this.loadSettings();

    const params = this.route.snapshot.queryParamMap;
    const source = params.get('store') ?? params.get('channel');
    if (!source) {
      return;
    }

    this.source.set(source);
    const days = Number(params.get('days'));
    if (Number.isFinite(days) && days > 0) {
      this.days.set(days);
    }

    this.readPictures.set(params.get('pictures') !== '0');
    this.build();
  }

  /** A failure that earns a panel of its own, in the set's warning pattern. */
  protected readonly failure = signal<{ title: string; body: string } | null>(null);

  protected build(force = false): void {
    // A build is a new search: the screen starts empty, whatever the last one left behind.
    this.startOver();
    const typed = this.source().trim();
    if (!typed) {
      this.fail(this.language.t('pack.needInput'));
      return;
    }

    const buildId = crypto.randomUUID();
    const request = looksLikeStore(typed)
      ? { store: typed, days: this.days(), readPictures: this.readPictures(), force, buildId }
      : { channel: typed.replace(/^@/, ''), days: this.days(), readPictures: this.readPictures(), force, buildId };

    this.summary.set(null);
    this.failure.set(null);
    this.page.set(0);
    this.phase.set('building');
    this.watch(buildId);
    this.message.set(this.language.t('pack.preparing'));

    this.api.build(request).subscribe({
      next: (started) => {
        this.message.set(this.language.t('pack.buildStarted'));
        this.watch(started.buildId);
      },
      error: (error: { error?: ApiError; status?: number }) => {
        this.stopWatching();
        this.fail(
          error?.error?.error ??
            this.language.t('pack.buildFailed') + (error?.status ? ' (' + this.language.t('pack.serverSaid', { status: error.status }) + ')' : ''),
        );
      },
    });
  }

  /** Stops the build the screen is watching, so closing it does not leave work running. */
  protected stopBuild(): void {
    const running = this.buildId();
    if (!running) {
      return;
    }

    this.api.cancelBuild(running).subscribe({ next: () => undefined, error: () => undefined });
    this.stopWatching();
    this.phase.set('idle');
    this.message.set(this.language.t('pack.stopped'));
  }

  /** The id of the build this screen is watching, so it can be stopped or cancelled. */
  protected readonly buildId = signal<string | null>(null);

  /** True when the build finished but produced nothing worth a file. */
  protected readonly nothingUsable = computed(() => {
    const summary = this.summary();
    return summary !== null && summary.stats.products === 0;
  });

  /**
   * Downloads through a fetch, not a bare link, so a link that has expired says so on the screen
   * instead of failing silently in the browser.
   */
  protected download(path: string, filename?: string): void {
    this.expired.set(false);
    this.http.get(path, { responseType: 'blob' }).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        // The name the API sent: the source and the day. A file saved from a blob has no other name to take.
        anchor.download = filename || path.split('/').pop() || this.language.t('pack.fileFallback');
        anchor.click();
        URL.revokeObjectURL(url);
      },
      error: () => this.expired.set(true),
    });
  }

  /**
   * Watches the build. The server's own channel comes first and the poll stays behind it as the fallback:
   * the poll starts at once, so a build is never unwatched, and stops the moment the channel is up.
   */
  private watch(buildId: string): void {
    this.stopWatching();
    this.buildId.set(buildId);

    // The first line is ours and it is instant: a screen that says nothing for the first second reads as broken.
    this.progress.set({
      stage: 'Starting',
      stageLabel: this.language.t('pack.stageStart'),
      done: 0,
      total: 0,
      postsRead: 0,
      productsFound: 0,
      picturesRead: 0,
      picturesTotal: 0,
      finished: false,
      error: null,
      startedAt: new Date().toISOString(),
      log: [{ at: new Date().toISOString(), text: this.language.t('pack.logStart'), kind: 'info' }],
    });

    // The fallback runs from the first moment, and gives way to the channel as soon as it is up.
    this.startPolling(buildId);
    void this.hub
      .follow(
        buildId,
        (running) => this.applyProgress(running),
        () => {
          // The channel dropped: the screen asks again, and the build carries on regardless.
          if (this.buildId() === buildId) {
            this.startPolling(buildId);
          }
        },
      )
      .then((up) => {
        if (up && this.buildId() === buildId) {
          this.stopPolling();
        }
      });
  }

  /** One push or one poll answer, handled the same way: the screen has one path, not two. */
  private applyProgress(running: BuildProgress): void {
    this.progress.set(running);

    if (running.summary) {
      // The pack arrives through the channel or the poll, not through the request that started the build.
      this.summary.set(running.summary);
      this.phase.set('done');
      this.message.set(this.language.t('pack.done'));
      this.auth.load();
    } else if (running.finished) {
      // Two different facts get two different sentences: a build that failed says why in its own words, and a build that
      // stopped because the process it was running in went away says that, without inventing a reason for it.
      if (running.status === 'stopped') {
        this.fail(running.error ?? this.language.t('pack.buildStopped'));
      } else {
        this.fail(running.error ?? this.language.t('pack.buildNoFile'));
      }
    }

    this.canRestart.set(running.finished && running.canRestart === true);

    if (running.finished) {
      this.stopWatching();
    }
  }

  /** The fallback: ask every two seconds, until the channel takes over or the build ends. */
  private startPolling(buildId: string): void {
    if (this.poller !== null) {
      return;
    }

    this.poller = setInterval(() => {
      this.api.progress(buildId).subscribe({
        next: (running: BuildProgress) => this.applyProgress(running),
        error: (error: { status?: number }) => {
          // A 404 here means the build was never registered: the start call failed, and this id is a ghost.
          if (error?.status === 404) {
            this.stopWatching();
            this.phase.set('failed');
            this.fail(this.language.t('pack.neverStarted'));
            return;
          }

          this.appendLine(this.language.t('pack.noFollowUp', { status: String(error?.status ?? '?') }), 'warn');
        },
      });
    }, 2000);
  }

  private stopPolling(): void {
    if (this.poller !== null) {
      clearInterval(this.poller);
      this.poller = null;
    }
  }

  /** Adds one line to the panel, for something the server never got to say. */
  private appendLine(text: string, kind: 'info' | 'warn' | 'error' | 'done'): void {
    const running = this.progress();
    const line = { at: new Date().toISOString(), text, kind };
    if (!running) {
      return;
    }

    // The same line is not repeated on every poll.
    if (running.log.some((entry) => entry.text === text)) {
      return;
    }

    this.progress.set({ ...running, log: [...running.log, line] });
  }

  /** The panel keeps what the server said, so a finished or failed build can still be read afterwards. */
  private stopWatching(): void {
    this.stopPolling();
    void this.hub.stop();
  }

  /** A rebuild ignores the cache: the whole point is that the pack on screen may be an old one. */
  protected rebuild(): void {
    this.expired.set(false);
    this.canRestart.set(false);
    this.build(true);
  }

  private fail(message: string): void {
    this.phase.set('failed');
    this.failure.set(null);
    this.message.set(message);
  }
}
