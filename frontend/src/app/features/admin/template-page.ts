import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

import { ApiError } from '../../core/models';
import { ResetTemplate, TemplateApi } from '../../core/template';

/**
 * The reset email, editable: subject, body and button, with the placeholders spelled out and the result
 * previewed beside the form. Plain text in, a rendered email out - not a rich text editor.
 */
@Component({
  selector: 'app-template-page',
  imports: [FormsModule],
  templateUrl: './template-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TemplatePage implements OnInit {
  private readonly api = inject(TemplateApi);

  protected readonly subject = signal('');
  protected readonly body = signal('');
  protected readonly button = signal('');
  protected readonly placeholders = signal<string[]>([]);
  protected readonly note = signal('');
  protected readonly error = signal('');

  /** What each placeholder becomes, so nobody has to guess what to type. */
  protected readonly meanings: Record<string, string> = {
    '{{name}}': 'اسم اللي هيوصله الإيميل',
    '{{email}}': 'إيميله',
    '{{link}}': 'لينك إعادة التعيين',
    '{{expires}}': 'مدة صلاحية اللينك',
  };

  protected readonly sample = computed(() => ({
    name: 'سارة',
    email: 'sara@sanfbox.com',
    link: 'https://sanfbox.com/reset?token=…',
    expires: 'ساعتين',
  }));

  protected readonly previewBody = computed(() =>
    this.body()
      .replaceAll('{{name}}', this.sample().name)
      .replaceAll('{{email}}', this.sample().email)
      .replaceAll('{{link}}', this.sample().link)
      .replaceAll('{{expires}}', this.sample().expires),
  );

  ngOnInit(): void {
    this.api.get().subscribe({
      next: (template: ResetTemplate) => {
        this.subject.set(template.subject);
        this.body.set(template.body);
        this.button.set(template.buttonLabel);
        this.placeholders.set(template.placeholders);
      },
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'مقدرتش أقرأ القالب.'),
    });
  }

  protected insert(placeholder: string): void {
    this.body.update((body) => body + placeholder);
  }

  protected save(): void {
    this.note.set('');
    this.error.set('');
    this.api.save({ subject: this.subject(), body: this.body(), buttonLabel: this.button() }).subscribe({
      next: () => this.note.set('القالب اتحفظ. الإيميلات اللي هتتبعت بعد كده هتستخدمه.'),
      error: (error: { error?: ApiError }) => this.error.set(error?.error?.error ?? 'القالب ماتحفظش.'),
    });
  }
}
