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
  ['/admin/directory', 'admin/directory'],
  ['/admin/cache', 'admin/cache'],
  ['/results', 'results'],
  ['/login', 'login'],
  ['/o/tok-def456', 'buyer/order'],
];
(async () => {
  const b = await chromium.launch({ executablePath: process.env.SANF_CHROME ?? '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const p = await b.newPage();
  await p.setCacheEnabled(false);
  await p.setViewport({ width: 1440, height: 1400 });
  await p.evaluateOnNewDocument(() => localStorage.setItem('sanfbox-theme', 'light'));
  for (const [route, name] of screens) {
    await p.goto(`http://127.0.0.1:${process.env.SANF_STUB_PORT ?? 4400}${route}`, { waitUntil: 'networkidle0' });
    await new Promise((r) => setTimeout(r, 600));
    const seq = [];
    for (let i = 0; i < 40; i++) {
      await p.keyboard.press('Tab');
      const info = await p.evaluate(() => {
        const el = document.activeElement;
        if (!el || el === document.body) return null;
        const r = el.getBoundingClientRect();
        return {
          tag: el.tagName.toLowerCase(),
          label: (el.getAttribute('aria-label') || el.textContent || el.value || el.placeholder || '').trim().slice(0, 24),
          x: Math.round(r.x), y: Math.round(r.y),
        };
      });
      if (!info) break;
      const last = seq[seq.length - 1];
      if (last && last.tag === info.tag && last.label === info.label && last.y === info.y && last.x === info.x) break;
      seq.push(info);
    }
    const problems = [];
    for (let i = 1; i < seq.length; i++) {
      const a = seq[i - 1], c = seq[i];
      if (c.y < a.y - 4) problems.push(`step ${i}: "${c.label}" is above "${a.label}"`);
      else if (Math.abs(c.y - a.y) <= 4 && c.x > a.x + 4) problems.push(`step ${i}: "${c.label}" is right of "${a.label}" in the same row`);
    }
    console.log(name, 'stops=' + seq.length, problems.length ? JSON.stringify(problems.slice(0, 3)) : 'order ok');
  }
  await b.close();
})();
