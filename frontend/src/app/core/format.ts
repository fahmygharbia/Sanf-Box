/** Display helpers, kept out of the components so the same rule is used everywhere. */

const ARABIC_INDIC = ['٠', '١', '٢', '٣', '٤', '٥', '٦', '٧', '٨', '٩'];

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
export const money = (value: number | null | undefined, currency: string | null | undefined): string => {
  if (value === null || value === undefined) {
    return '—';
  }

  const amount = new Intl.NumberFormat('ar-EG', { minimumFractionDigits: 0, maximumFractionDigits: 2 }).format(value);
  const marks: Record<string, string> = { EGP: 'ج.م', USD: 'دولار', SAR: 'ر.س', AED: 'د.إ', EUR: 'يورو' };
  const mark = currency ? marks[currency.toUpperCase()] ?? currency : '';
  return mark ? `${amount} ${mark}` : amount;
};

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
  return date ? new Intl.DateTimeFormat('ar-EG', { day: 'numeric', month: 'long' }).format(date) : '';
};

/** The clock alone, for the lines that pair it with a day. */
export const timeOnly = (value: string | null | undefined): string => {
  const date = asDate(value);
  return date ? new Intl.DateTimeFormat('ar-EG', { hour: 'numeric', minute: '2-digit' }).format(date) : '';
};

/** A day and a clock, with nothing between them: the frames never put a word there. */
export const stamp = (value: string | null | undefined): string => {
  const day = dateOnly(value);
  return day ? `${day} ${timeOnly(value)}` : '';
};
