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
  ['/admin/orders', 'admin/orders'],
  ['/admin/access', 'admin/access'],
  ['/admin/directory', 'admin/directory'],
  ['/admin/cache', 'admin/cache'],
  ['/results', 'results'],
  ['/suppliers', 'suppliers'],
  ['/login', 'login'],
];

(async () => {
  const b = await chromium.launch({ executablePath: process.env.SANF_CHROME ?? '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const p = await b.newPage();
  await p.setCacheEnabled(false);
  await p.setViewport({ width: 1440, height: 1200 });

  const out = [];
  for (const theme of ['light', 'dark']) {
    await p.evaluateOnNewDocument((t) => localStorage.setItem('sanfbox-theme', t), theme);
    for (const [route, name] of screens) {
      await p.goto(`http://127.0.0.1:${process.env.SANF_STUB_PORT ?? 4400}${route}`, { waitUntil: 'networkidle0' });
      await new Promise((r) => setTimeout(r, 500));
      const res = await p.evaluate(() => {
        const name = (el) => {
          const aria = el.getAttribute('aria-label');
          if (aria) return aria.trim();
          const labelled = el.getAttribute('aria-labelledby');
          if (labelled) return (document.getElementById(labelled)?.textContent || '').trim();
          const wrapLabel = el.closest('label');
          if (wrapLabel) return (wrapLabel.textContent || '').trim().slice(0, 40);
          const id = el.id;
          if (id) { const l = document.querySelector(`label[for="${CSS.escape(id)}"]`); if (l) return (l.textContent || '').trim(); }
          return (el.textContent || '').trim().slice(0, 40) || el.getAttribute('placeholder') || '';
        };
        const controls = [...document.querySelectorAll('input, select, textarea, button')].filter((el) => el.getClientRects().length);
        const unnamed = controls.filter((el) => !name(el)).map((el) => `${el.tagName.toLowerCase()}${el.type ? `[${el.type}]` : ''} in ${el.closest('[class]')?.className?.toString().slice(0, 30) || '?'}`);
        const focusables = [...document.querySelectorAll('a[href], button, input, select, textarea, [tabindex]:not([tabindex="-1"])')].filter((el) => el.getClientRects().length);
        const rings = [];
        for (const el of focusables.slice(0, 8)) {
          el.focus();
          const cs = getComputedStyle(el);
          if (cs.outlineStyle === 'none' || parseFloat(cs.outlineWidth) === 0) {
            if (!cs.boxShadow || cs.boxShadow === 'none') rings.push(`${el.tagName.toLowerCase()}${el.className ? '.' + el.className.toString().split(' ')[0] : ''}: no visible focus`);
          }
        }
        return { controls: controls.length, unnamedCount: unnamed.length, unnamed: unnamed.slice(0, 5), focusWithoutRing: rings.slice(0, 4) };
      });
      out.push({ theme, screen: name, ...res });
    }
  }
  console.log(JSON.stringify(out, null, 1));
  await b.close();
})();
