// One check of the accessibility pass, run against the built app with the capture stub behind it.
//
// It needs puppeteer-core and a Chrome binary, neither of which this repository carries: install them somewhere and point these two variables at
// them, then run the stub (tools/capture/ordersstub.mjs) and the script in one shell, as the capture rig does. The numbers this printed are
// written down in docs/commercial/evidence/SP-016-accessibility.md with the date and the build they came from.
//
//   SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=/path/to/node_modules/puppeteer-core node tools/a11y/a11y.mjs
//
const puppeteer = require(process.env.SANF_PUPPETEER ?? 'puppeteer-core');
const chromium = puppeteer.chromium ?? puppeteer.default?.chromium ?? puppeteer;
const screens = [
  ['/admin/access', 'admin/access'],
  ['/admin/cache', 'admin/cache'],
  ['/results', 'results'],
  ['/o/tok-def456', 'buyer/order'],
];
(async () => {
  const b = await chromium.launch({ executablePath: process.env.SANF_CHROME ?? '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const p = await b.newPage();
  await p.setCacheEnabled(false);
  await p.setViewport({ width: 1440, height: 1200 });
  const rows = [];
  for (const theme of ['light', 'dark']) {
    await p.evaluateOnNewDocument((t) => localStorage.setItem('sanfbox-theme', t), theme);
    for (const [route, name] of screens) {
      await p.goto(`http://127.0.0.1:${process.env.SANF_STUB_PORT ?? 4400}${route}`, { waitUntil: 'networkidle0' });
      await new Promise((r) => setTimeout(r, 500));
      const res = await p.evaluate(() => {
        const parse = (c) => {
          const m = c.match(/rgba?\(([^)]+)\)/);
          if (!m) return null;
          const parts = m[1].split(',').map((x) => parseFloat(x));
          return { r: parts[0], g: parts[1], b: parts[2], a: parts[3] === undefined ? 1 : parts[3] };
        };
        const bgOf = (el) => {
          let node = el;
          while (node) {
            const c = parse(getComputedStyle(node).backgroundColor);
            if (c && c.a > 0.9) return c;
            node = node.parentElement;
          }
          return { r: 255, g: 255, b: 255, a: 1 };
        };
        const lum = (c) => {
          const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
          return 0.2126 * f(c.r) + 0.7152 * f(c.g) + 0.0722 * f(c.b);
        };
        const ratio = (a, b) => { const l1 = lum(a), l2 = lum(b); const hi = Math.max(l1, l2), lo = Math.min(l1, l2); return (hi + 0.05) / (lo + 0.05); };
        const out = [];
        for (const cls of ['.muted', '.hint', '.stamp', 'th', 'td']) {
          const el = document.querySelector(cls);
          if (!el) { out.push({ cls, missing: true }); continue; }
          const fg = parse(getComputedStyle(el).color);
          const bg = bgOf(el);
          const size = parseFloat(getComputedStyle(el).fontSize);
          out.push({ cls, size, ratio: Math.round(ratio(fg, bg) * 100) / 100 });
        }
        return out;
      });
      rows.push({ theme, screen: name, res });
    }
  }
  for (const r of rows) console.log(r.theme.padEnd(5), r.screen.padEnd(14), JSON.stringify(r.res));
  await b.close();
})();
