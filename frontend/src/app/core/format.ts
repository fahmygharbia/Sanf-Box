/** Display helpers, kept out of the components so the same rule is used everywhere. */

const ARABIC_INDIC = ['٠', '١', '٢', '٣', '٤', '٥', '٦', '٧', '٨', '٩'];

/**
 * The interface's language, for the helpers that print a number or a date.
 *
 * Digits and month names are part of the language a person reads, so a price on an English screen prints Western digits and an
 * English month. The language service sets this once when the language changes rather than every call site passing it, because a
 * formatter that has to be told the language is one a screen can forget to tell - which is how the results table printed
 * Arabic-Indic prices beside English headings. Arabic stays the default, so a screen that has not moved yet is unchanged.
 */
let interfaceLanguage: 'ar' | 'en' = 'ar';

/** Called by the language service, and only by it: one place decides what language the page is in. */
export const setFormatLanguage = (language: 'ar' | 'en'): void => {
  interfaceLanguage = language;
};

/** The locale the formatters print in. */
const locale = (): string => (interfaceLanguage === 'en' ? 'en-GB' : 'ar-EG');

/** Numbers on this screen are read in Arabic, so the digits are Arabic-Indic. Links stay as they are. */
export const arabicDigits = (value: string | number | null | undefined): string =>
  String(value ?? '').replace(/[0-9]/g, (digit) => ARABIC_INDIC[Number(digit)]);

/** The way back from a typed Arabic-Indic number to a value the API accepts. */
export const latinDigits = (value: string | null | undefined): string =>
  String(value ?? '').replace(/[٠-٩]/g, (digit) => String(ARABIC_INDIC.indexOf(digit)));

/**
 * A price as a merchant reads it: the digits in Arabic-Indic like every other number on these screens, and the currency as
 * its Arabic mark rather than its ISO code - EGP is a code for a system, ج.م is what a person writes. An unknown code is left
 * as it came rather than guessed at.
 */
const currencyMarks: Record<string, string> = { EGP: 'ج.م', USD: 'دولار', SAR: 'ر.س', AED: 'د.إ', EUR: 'يورو' };

export const money = (value: number | null | undefined, currency: string | null | undefined): string => {
  if (value === null || value === undefined) {
    return '—';
  }

  const amount = new Intl.NumberFormat(locale(), { minimumFractionDigits: 0, maximumFractionDigits: 2 }).format(value);
  const code = currency?.toUpperCase();
  const mark = code ? (interfaceLanguage === 'en' ? code : currencyMarks[code] ?? code) : '';
  return mark ? `${amount} ${mark}` : amount;
};

/**
 * The mark a currency is written with, for a field a person types in. The orders screen's currency field printed EGP - the code a system
 * passes around - where every price beside it printed ج.م, so one currency had two names on one screen. This is the same map `money` uses,
 * exported so a form field cannot hold a second copy of it.
 */
export const currencyMark = (code: string | null | undefined): string =>
  code ? (interfaceLanguage === 'en' ? code.toUpperCase() : currencyMarks[code.toUpperCase()] ?? code) : '';

/** The code behind a mark, so a person can type either and the API still receives EGP. An unknown value is passed through unchanged. */
export const currencyCode = (typed: string | null | undefined): string => {
  const text = String(typed ?? '').trim();
  const found = Object.entries(currencyMarks).find(([, mark]) => mark === text);
  if (found) {
    return found[0];
  }

  // An English screen shows the code rather than the Arabic mark, so a person typing it back is typing a code the map knows.
  const upper = text.toUpperCase();
  return upper in currencyMarks ? upper : upper;
};

/**
 * A source address as a narrow table cell can hold it. A URL is one value, so it may only break where it already has a boundary -
 * after a slash or a dot - and never inside a host: with the cell free to break anywhere, the 768px capture printed one address
 * as "https://sampl" / "e-" / "supplier.exa" / "mple/p/1", which is confetti rather than a source. A zero-width space at those
 * boundaries gives the browser exactly those chances and no others, so the column can stay narrow and the address still reads.
 */
export const breakableSource = (value: string | null | undefined): string =>
  String(value ?? '').replace(/([/.])/g, '$1\u200b');

export const orDash = (value: string | number | null | undefined): string =>
  value === null || value === undefined || value === '' ? '—' : String(value);

export const statsLine = (products: number, posts: number, duplicates: number): string =>
  `${arabicDigits(products)} منتج · ${arabicDigits(posts)} بوست اتقرأ · ${arabicDigits(duplicates)} بوست اتلم كتكرار`;

const asDate = (value: string | null | undefined): Date | null => {
  if (!value) {
    return null;
  }

  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? null : date;
};

/** The day alone, the way the tables in frames 05 and 27 print it. */
export const dateOnly = (value: string | null | undefined): string => {
  const date = asDate(value);
  return date ? new Intl.DateTimeFormat(locale(), { day: 'numeric', month: 'long' }).format(date) : '';
};

/** The clock alone, for the lines that pair it with a day. */
export const timeOnly = (value: string | null | undefined): string => {
  const date = asDate(value);
  return date ? new Intl.DateTimeFormat(locale(), { hour: 'numeric', minute: '2-digit' }).format(date) : '';
};

/** A day and a clock, with nothing between them: the frames never put a word there. */
export const stamp = (value: string | null | undefined): string => {
  const day = dateOnly(value);
  return day ? `${day} ${timeOnly(value)}` : '';
};

/** A job's state as the queue words it, said the way the screen says it. The queue's own words are identifiers, and an identifier
 *  inside Arabic copy is a defect the sweep found on this very screen: "Running 1 Done 1 Failed 1" above a table of Arabic. */
/** A word in the interface's language: the Arabic one is what the product has always said, the English one its translation. */
const said = (arabic: string, english: string): string => (interfaceLanguage === 'en' ? english : arabic);

export const jobState = (value: string | null | undefined): string => {
  switch (value) {
    case 'Queued':
      return said('في الطابور', 'Queued');
    case 'Running':
      return said('شغال', 'Running');
    case 'Done':
      return said('خلص', 'Done');
    case 'Failed':
      return said('وقف', 'Failed');
    case 'Cancelled':
      return said('اتلغى', 'Cancelled');
    default:
      return orDash(value);
  }
};

/** What a job is doing, in the same words: the queue's kind is an identifier too. */
export const jobKind = (value: string | null | undefined): string => {
  switch (value) {
    case 'build':
      return said('بناء', 'Build');
    default:
      return orDash(value);
  }
};

/** What a cached pack came from, in the screen's words: the store's kind is an identifier and identifiers do not belong in Arabic copy. */
export const cacheKind = (value: string | null | undefined): string => {
  switch (value) {
    case 'TelegramChannel':
      return said('تليجرام', 'Telegram');
    case 'Website':
      return said('موقع', 'Website');
    default:
      return orDash(value);
  }
};

/** Which reader built it, in the same words: vision and ocr are the product's own names for two readers, not words a merchant reads. */
export const cacheReader = (value: string | null | undefined): string => {
  switch (value) {
    case 'vision':
      return said('قراءة صور', 'Picture reading');
    case 'ocr':
      return said('قراءة نص', 'Text reading');
    default:
      return orDash(value);
  }
};

/** A size in megabytes as this product prints one: Arabic-Indic digits, one decimal, and the short unit the column uses. */
export const megabytes = (bytes: number | null | undefined): string => {
  if (bytes === null || bytes === undefined) {
    return '—';
  }

  const size = (bytes / 1048576).toFixed(1);
  return interfaceLanguage === 'en' ? `${size} MB` : `${arabicDigits(size)} م.ب`;
};

/** A range as this product prints one: two Arabic-Indic numbers and the words between them. A range written by hand is a range that
 *  disagrees with the API the day the API's limits change, which is what happened on two screens at once. */
export const rangeText = (min: number | null | undefined, max: number | null | undefined): string =>
  interfaceLanguage === 'en'
    ? `from ${min ?? 0} to ${max ?? 0}`
    : `من ${arabicDigits(min ?? 0)} إلى ${arabicDigits(max ?? 0)}`;
