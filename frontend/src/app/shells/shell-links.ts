/** A destination in a shell's navigation. */
export interface NavLink {
  path: string;
  label: string;
  /** The glyph the frames put before the label. */
  glyph: 'extract' | 'results' | 'suppliers' | 'keys' | 'access' | 'email' | 'jobs' | 'cache' | 'quality';
  /** Every route this item stands for, so a sub-screen never leaves the bar with nothing active. */
  matches: string[];
}

/** A titled group of destinations in a sidebar. A group with no screens in it is never rendered. */
export interface NavGroup {
  /** The heading above the group, or null for a single ungrouped list. */
  label: string | null;
  links: NavLink[];
}

/**
 * What a trader's own workspace offers. Only screens that exist: a sidebar of six destinations that lead nowhere is worse
 * than a short one that does, and the reference's other items arrive with SP-011's screens.
 */
export function traderGroups(): NavGroup[] {
  return [
    {
      label: null,
      links: [
        { path: '/', label: 'استخراج المنتجات', glyph: 'extract', matches: ['/'] },
        { path: '/results', label: 'النتائج', glyph: 'results', matches: ['/results'] },
        { path: '/suppliers', label: 'الموردين', glyph: 'suppliers', matches: ['/suppliers'] },
      ],
    },
  ];
}

/**
 * The admin console, grouped the way UX-EXPERIENCE.md names it: the supplier side, the work queue and the cache, the people,
 * and the settings. A group holds only screens that exist, so the console is honest about how much of it is built.
 */
export function adminGroups(): NavGroup[] {
  return [
    {
      label: 'الموردون والمصادر',
      links: [
        { path: '/admin/directory', label: 'الدليل', glyph: 'suppliers', matches: ['/admin/directory'] },
        { path: '/admin/suppliers', label: 'موردين الإدارة', glyph: 'suppliers', matches: ['/admin/suppliers'] },
        { path: '/admin/import', label: 'استيراد', glyph: 'jobs', matches: ['/admin/import'] },
        { path: '/admin/package', label: 'الباقة', glyph: 'cache', matches: ['/admin/package'] },
        { path: '/admin/orders', label: 'الطلبات', glyph: 'cache', matches: ['/admin/orders'] },
      ],
    },
    {
      label: 'المهام والكاش',
      links: [
        { path: '/admin/jobs', label: 'المهام', glyph: 'jobs', matches: ['/admin/jobs'] },
        { path: '/admin/quality', label: 'طابور المراجعة', glyph: 'quality', matches: ['/admin/quality'] },
        { path: '/admin/cache', label: 'الكاش', glyph: 'cache', matches: ['/admin/cache'] },
      ],
    },
    {
      label: 'العملاء والصلاحيات',
      links: [
        { path: '/admin/access', label: 'الصلاحيات', glyph: 'access', matches: ['/admin/access'] },
      ],
    },
    {
      // Not "الإعدادات": the group holds a screen of that name, and two identical words in one column read as a duplicate entry rather
      // than as a heading and the thing under it. The group is the console's system side - keys, the mail it sends, and its settings.
      label: 'النظام',
      links: [
        { path: '/admin', label: 'المفاتيح', glyph: 'keys', matches: ['/admin'] },
        { path: '/admin/email', label: 'الإيميل', glyph: 'email', matches: ['/admin/email', '/admin/email/template'] },
        { path: '/admin/settings', label: 'الإعدادات', glyph: 'cache', matches: ['/admin/settings'] },
      ],
    },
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
