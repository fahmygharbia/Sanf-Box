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
  ['/admin/cache', 'admin/cache'],
  ['/admin/orders', 'admin/orders'],
  ['/admin/directory', 'admin/directory'],
  ['/p/tok-abc123', 'buyer/published'],
];
(async () => {
  const b = await chromium.launch({ executablePath: process.env.SANF_CHROME ?? '/usr/bin/google-chrome', args: ['--no-sandbox'] });
  const p = await b.newPage();
  await p.setCacheEnabled(false);
  await p.setViewport({ width: 1440, height: 1200 });
  await p.evaluateOnNewDocument(() => localStorage.setItem('sanfbox-theme', 'light'));
  for (const [route, name] of screens) {
    await p.goto(`http://127.0.0.1:${process.env.SANF_STUB_PORT ?? 4400}${route}`, { waitUntil: 'networkidle0' });
    await new Promise((r) => setTimeout(r, 500));
    if (route.startsWith('/p/')) {
      const i = await p.$('input');
      if (i) { await i.type('123456'); await p.keyboard.press('Enter'); await new Promise((r) => setTimeout(r, 1000)); }
    }
    const res = await p.evaluate(() => {
      const isLatinish = (t) => /^[\x00-\x7F\s]*$/.test(t) && /[A-Za-z0-9]/.test(t);
      const hits = [];
      const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
      let node;
      while ((node = walker.nextNode())) {
        const t = node.textContent.trim();
        if (!t || t.length < 4 || !isLatinish(t)) continue;
        const el = node.parentElement;
        if (!el || !el.getClientRects().length) continue;
        const dirAttr = el.closest('[dir]')?.getAttribute('dir');
        if (dirAttr === 'ltr' || dirAttr === 'auto') continue;
        hits.push({ text: t.slice(0, 40), tag: el.tagName.toLowerCase(), cls: el.className?.toString().slice(0, 30) });
      }
      return hits.slice(0, 10);
    });
    console.log(name, JSON.stringify(res));
  }
  await b.close();
})();
