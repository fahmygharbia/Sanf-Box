/** A destination in a shell's navigation. */
export interface NavLink {
  path: string;
  /** The catalogue key for this destination's name, so the list reads in whichever language is in use. */
  labelKey: string;
  /** The glyph the frames put before the label. */
  glyph: 'extract' | 'results' | 'suppliers' | 'keys' | 'access' | 'email' | 'jobs' | 'cache' | 'quality';
  /** Every route this item stands for, so a sub-screen never leaves the bar with nothing active. */
  matches: string[];
}

/** A titled group of destinations in a sidebar. A group with no screens in it is never rendered. */
export interface NavGroup {
  /** The catalogue key for the heading above the group, or null for a single ungrouped list. */
  labelKey: string | null;
  links: NavLink[];
}

/**
 * What a trader's own workspace offers. Only screens that exist: a sidebar of six destinations that lead nowhere is worse
 * than a short one that does, and the reference's other items arrive with SP-011's screens.
 */
export function traderGroups(): NavGroup[] {
  return [
    {
      labelKey: null,
      links: [
        { path: '/app', labelKey: 'nav.extract', glyph: 'extract', matches: ['/app'] },
        { path: '/app/results', labelKey: 'nav.results', glyph: 'results', matches: ['/app/results'] },
        { path: '/app/suppliers', labelKey: 'nav.suppliers', glyph: 'suppliers', matches: ['/app/suppliers'] },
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
      labelKey: 'group.suppliers',
      links: [
        { path: '/admin/directory', labelKey: 'nav.directory', glyph: 'suppliers', matches: ['/admin/directory'] },
        { path: '/admin/suppliers', labelKey: 'nav.adminSuppliers', glyph: 'suppliers', matches: ['/admin/suppliers'] },
        { path: '/admin/import', labelKey: 'nav.import', glyph: 'jobs', matches: ['/admin/import'] },
        { path: '/admin/package', labelKey: 'nav.package', glyph: 'cache', matches: ['/admin/package'] },
        { path: '/admin/orders', labelKey: 'nav.orders', glyph: 'cache', matches: ['/admin/orders'] },
      ],
    },
    {
      labelKey: 'group.work',
      links: [
        { path: '/admin/jobs', labelKey: 'nav.jobs', glyph: 'jobs', matches: ['/admin/jobs'] },
        { path: '/admin/quality', labelKey: 'nav.review', glyph: 'quality', matches: ['/admin/quality'] },
        { path: '/admin/cache', labelKey: 'nav.cache', glyph: 'cache', matches: ['/admin/cache'] },
      ],
    },
    {
      labelKey: 'group.people',
      links: [
        { path: '/admin/access', labelKey: 'nav.access', glyph: 'access', matches: ['/admin/access'] },
      ],
    },
    {
      // Not "الإعدادات": the group holds a screen of that name, and two identical words in one column read as a duplicate entry rather
      // than as a heading and the thing under it. The group is the console's system side - keys, the mail it sends, and its settings.
      labelKey: 'group.system',
      links: [
        { path: '/admin', labelKey: 'nav.keys', glyph: 'keys', matches: ['/admin'] },
        { path: '/admin/email', labelKey: 'nav.email', glyph: 'email', matches: ['/admin/email', '/admin/email/template'] },
        { path: '/admin/settings', labelKey: 'nav.settings', glyph: 'cache', matches: ['/admin/settings'] },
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
