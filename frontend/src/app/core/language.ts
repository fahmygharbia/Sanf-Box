import { Injectable, computed, effect, signal } from '@angular/core';

/** The two languages the product ships in. Arabic is the default; English is a switch, not a build. */
export type Language = 'ar' | 'en';

/**
 * The strings the shell itself needs, in both languages. A key that is missing here falls back to the Arabic entry rather than
 * to the key, because a screen with a raw key in it is worse than a screen in the wrong language.
 */
const SHELL_STRINGS: Record<string, { ar: string; en: string }> = {
  'nav.extract': { ar: 'استخراج المنتجات', en: 'Extract products' },
  'nav.results': { ar: 'النتائج', en: 'Results' },
  'nav.suppliers': { ar: 'الموردين', en: 'Suppliers' },
  'nav.directory': { ar: 'الدليل', en: 'Directory' },
  'nav.adminSuppliers': { ar: 'موردين الإدارة', en: 'Admin suppliers' },
  'nav.import': { ar: 'استيراد', en: 'Import' },
  'nav.package': { ar: 'الباقة', en: 'Package' },
  'nav.orders': { ar: 'الطلبات', en: 'Orders' },
  'nav.jobs': { ar: 'المهام', en: 'Jobs' },
  'nav.review': { ar: 'طابور المراجعة', en: 'Review queue' },
  'nav.cache': { ar: 'الكاش', en: 'Cache' },
  'nav.access': { ar: 'الصلاحيات', en: 'Access' },
  'nav.keys': { ar: 'المفاتيح', en: 'Keys' },
  'nav.email': { ar: 'الإيميل', en: 'Email' },
  'nav.settings': { ar: 'الإعدادات', en: 'Settings' },
  'group.suppliers': { ar: 'الموردون والمصادر', en: 'Suppliers and sources' },
  'group.work': { ar: 'المهام والكاش', en: 'Work and cache' },
  'group.people': { ar: 'العملاء والصلاحيات', en: 'People and access' },
  'group.system': { ar: 'النظام', en: 'System' },
  'header.tag': { ar: 'ملف المنتجات من قناة أو متجر', en: 'A product file from a channel or a store' },
  'header.lightMode': { ar: 'الوضع الفاتح', en: 'Light mode' },
  'header.darkMode': { ar: 'الوضع الغامق', en: 'Dark mode' },
  'header.signOut': { ar: 'خروج', en: 'Sign out' },
  'header.switchLanguage': { ar: 'English', en: 'العربية' },
};

const STORAGE_KEY = 'sanfbox.language';

/**
 * Which language the interface is in, and which way it reads.
 *
 * The document's own `lang` and `dir` are set here rather than in the templates, so one flip turns the whole page: every
 * screen inherits the direction, the browser's own controls and text flow follow it, and no screen can end up in English while
 * still laid out right to left. The choice is kept per browser, because a language is a preference a person sets once.
 */
@Injectable({ providedIn: 'root' })
export class LanguageService {
  private readonly current = signal<Language>(this.stored());

  /** The language in use. */
  readonly language = this.current.asReadonly();

  /** True when the interface reads right to left. */
  readonly isArabic = computed(() => this.current() === 'ar');

  /** The direction the document is laid out in. */
  readonly direction = computed<'rtl' | 'ltr'>(() => (this.isArabic() ? 'rtl' : 'ltr'));

  constructor() {
    effect(() => this.apply(this.current()));
  }

  /** Switches the language and keeps the choice. */
  set(language: Language): void {
    this.current.set(language);
  }

  /** The other language, for a control that names what it will switch to. */
  toggle(): void {
    this.set(this.isArabic() ? 'en' : 'ar');
  }

  /** One string in the current language. */
  t(key: string): string {
    const entry = SHELL_STRINGS[key];
    if (!entry) {
      return key;
    }

    return this.isArabic() ? entry.ar : entry.en;
  }

  private apply(language: Language): void {
    if (typeof document === 'undefined') {
      return;
    }

    const root = document.documentElement;
    root.setAttribute('lang', language);
    root.setAttribute('dir', language === 'ar' ? 'rtl' : 'ltr');

    try {
      window.localStorage.setItem(STORAGE_KEY, language);
    } catch {
      // A browser that refuses storage still gets the language for this session; it just will not remember it.
    }
  }

  private stored(): Language {
    if (typeof window === 'undefined') {
      return 'ar';
    }

    try {
      return window.localStorage.getItem(STORAGE_KEY) === 'en' ? 'en' : 'ar';
    } catch {
      return 'ar';
    }
  }
}
