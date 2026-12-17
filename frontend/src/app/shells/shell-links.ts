/** A destination in a shell's navigation. */
export interface NavLink {
  path: string;
  label: string;
  /** The glyph the frames put before the label. */
  glyph: 'extract' | 'suppliers' | 'keys' | 'access' | 'email' | 'jobs' | 'cache';
  /** Every route this item stands for, so a sub-screen never leaves the bar with nothing active. */
  matches: string[];
}

/**
 * What a trader's own workspace offers. Only screens that exist: a sidebar of six destinations that lead nowhere is worse
 * than a short one that does, and the reference's other items arrive with SP-011's screens.
 */
export function traderLinks(): NavLink[] {
  return [
    { path: '/', label: 'استخراج المنتجات', glyph: 'extract', matches: ['/'] },
    { path: '/suppliers', label: 'الموردين', glyph: 'suppliers', matches: ['/suppliers'] },
  ];
}

/** The admin console's own screens. Never shown to a trader, and never appended to a trader's navigation. */
export function adminLinks(): NavLink[] {
  return [
    { path: '/admin', label: 'المفاتيح', glyph: 'keys', matches: ['/admin'] },
    { path: '/admin/directory', label: 'الدليل', glyph: 'suppliers', matches: ['/admin/directory'] },
    { path: '/admin/suppliers', label: 'موردين الإدارة', glyph: 'suppliers', matches: ['/admin/suppliers'] },
    { path: '/admin/access', label: 'الصلاحيات', glyph: 'access', matches: ['/admin/access'] },
    { path: '/admin/email', label: 'الإيميل', glyph: 'email', matches: ['/admin/email', '/admin/email/template'] },
    { path: '/admin/jobs', label: 'المهام', glyph: 'jobs', matches: ['/admin/jobs'] },
    { path: '/admin/cache', label: 'الكاش', glyph: 'cache', matches: ['/admin/cache'] },
  ];
}

/**
 * Exactly one item is active. The longest match wins, so /admin/access lights الصلاحيات and not المفاتيح, whose path is a
 * prefix of every admin screen.
 */
export function activePath(links: NavLink[], url: string): string | null {
  const clean = url.split('?')[0];
  const matching = links.filter((link) =>
    link.matches.some((match) => (match === '/' ? clean === '/' : clean === match || clean.startsWith(match + '/'))));

  const longest = matching.reduce<NavLink | null>(
    (best, candidate) => (best === null || longestMatch(candidate) > longestMatch(best) ? candidate : best),
    null,
  );

  return longest?.path ?? null;
}

function longestMatch(link: NavLink): number {
  return Math.max(...link.matches.map((match) => match.length));
}
