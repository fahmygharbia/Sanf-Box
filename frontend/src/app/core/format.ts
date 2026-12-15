/** Display helpers, kept out of the components so the same rule is used everywhere. */

const ARABIC_INDIC = ['٠', '١', '٢', '٣', '٤', '٥', '٦', '٧', '٨', '٩'];

/** Numbers on this screen are read in Arabic, so the digits are Arabic-Indic. Links stay as they are. */
export const arabicDigits = (value: string | number | null | undefined): string =>
  String(value ?? '').replace(/[0-9]/g, (digit) => ARABIC_INDIC[Number(digit)]);
export const orDash = (value: string | number | null | undefined): string =>
  value === null || value === undefined || value === '' ? '—' : String(value);

export const statsLine = (products: number, posts: number, duplicates: number): string =>
  `${arabicDigits(products)} منتج · ${arabicDigits(posts)} بوست اتقرأ · ${arabicDigits(duplicates)} بوست اتلم كتكرار`;

/** A timestamp as the screen says it: Arabic date, then the time. Null means it never happened. */
export const when = (value: string | null | undefined): string => {
  if (!value) {
    return '';
  }

  const date = new Date(value);
  if (Number.isNaN(date.getTime())) {
    return '';
  }

  return new Intl.DateTimeFormat('ar-EG', {
    day: 'numeric',
    month: 'long',
    hour: 'numeric',
    minute: '2-digit',
  }).format(date);
};
