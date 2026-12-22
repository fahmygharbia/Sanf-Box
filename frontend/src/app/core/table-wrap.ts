import { LanguageService } from './language';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  NgZone,
  OnDestroy,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';

/**
 * How much of a table's width its box may hide before the screen asks a person to scroll.
 *
 * The fade below is 32px wide, so a strip that narrow is already shown as cut rather than hidden: a sentence on top of it
 * sends someone dragging for something they can almost see. Above it a column's worth of content is out of sight and the
 * sentence earns its line. The number is taken from the fade rather than picked as a round one, so the two cues cannot
 * disagree about what counts as hidden.
 */
export const TABLE_CUE_MIN_HIDDEN = 32;

/** How much of a table its box is not showing. A table narrower than its box hides nothing, whatever the arithmetic says. */
export function hiddenWidth(box: { clientWidth: number; scrollWidth: number }): number {
  return Math.max(0, box.scrollWidth - box.clientWidth);
}

/** Whether what is hidden is worth a sentence, as opposed to the fade that always marks a cut edge. */
export function asksToScroll(hidden: number): boolean {
  return hidden > TABLE_CUE_MIN_HIDDEN;
}

/**
 * The one table container in the app. Every table sits in it, so every table that overflows gets the same treatment wherever
 * it appears: the box scrolls sideways, the edge that is hiding content fades, and once enough is hidden the screen says so
 * in words. It lives here rather than on a screen because a cue that depends on which screen you are on is not a cue - the
 * directory, the queue, the cache and the pack hide columns exactly like the results table does, and the results table used to
 * be the only one that said anything.
 *
 * The measurement is read back from the box rather than guessed from the viewport: a table that fits says nothing, and one
 * that does not cannot be silent.
 */
@Component({
  selector: 'app-table-wrap',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="table-wrap" #box [class.scrollable]="hidden() > 0">
      <ng-content />
    </div>
    @if (asks()) {
      <p class="hint table-cue" role="status">{{ language.t('table.widerThanScreen') }}</p>
    }
  `,
  styles: `
    :host {
      display: block;
    }
  `,
})
export class TableWrap implements AfterViewInit, OnDestroy {
  private readonly box = viewChild.required<ElementRef<HTMLElement>>('box');
  private readonly zone = inject(NgZone);

  /** The cue's words come from the interface language, like every other word on the page. */
  protected readonly language = inject(LanguageService);

  protected readonly hidden = signal(0);
  protected readonly asks = computed(() => asksToScroll(this.hidden()));

  private readonly onResize = new ResizeObserver(() => this.measure());
  private readonly onRows = new MutationObserver(() => this.measure());

  ngAfterViewInit(): void {
    const box = this.box().nativeElement;
    this.onResize.observe(box);
    this.onRows.observe(box, { childList: true, subtree: true });
    this.measure();
  }

  ngOnDestroy(): void {
    this.onResize.disconnect();
    this.onRows.disconnect();
  }

  /**
   * Reads the box back and keeps the answer current. The table is observed as well as the box, because rows arriving can make
   * a table wider without the box changing at all.
   */
  private measure(): void {
    const box = this.box().nativeElement;
    const table = box.querySelector('table');
    if (table) {
      this.onResize.observe(table);
    }

    const hidden = hiddenWidth(box);
    if (hidden !== this.hidden()) {
      this.zone.run(() => this.hidden.set(hidden));
    }
  }
}
