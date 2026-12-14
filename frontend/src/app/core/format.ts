/** Display helpers, kept out of the components so the same rule is used everywhere. */
export const orDash = (value: string | number | null | undefined): string =>
  value === null || value === undefined || value === '' ? '—' : String(value);

export const statsLine = (products: number, posts: number, duplicates: number): string =>
  `${products} منتج · ${posts} بوست اتقرأ · ${duplicates} بوست اتلم كتكرار`;
