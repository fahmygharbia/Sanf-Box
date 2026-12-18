// The order journey, against a running API and a real browser.
//
// The capture sweep photographed the buyer's page against a stub. This walks it: a package is published with an approved price, the
// link is opened the way a merchant opens it (a code in a second message), an order is placed and confirmed by hand, the file is
// delivered, and the buyer's link is used once - the first download served, the second refused. Every step is the real route.
//
//   SANF_APP=http://127.0.0.1:4200 SANF_API=http://127.0.0.1:5080 SANF_OWNER_EMAIL=... SANF_OWNER_PASSWORD=... \
//     SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=/path/to/puppeteer-core node tools/e2e/order-walk.mjs
//
// The API must have Pilot:MoneyDestination and Pilot:SupportAddress set, because a buyer's page is not issued while either is
// unset - the route refuses and names them, which is what a failure here will say.

import { mkdir, readdir, stat } from 'node:fs/promises';
import { createRequire } from 'node:module';

const app = process.env.SANF_APP ?? 'http://127.0.0.1:4200';
const api = process.env.SANF_API ?? 'http://127.0.0.1:5080';
const email = process.env.SANF_OWNER_EMAIL ?? 'owner@example.com';
const password = process.env.SANF_OWNER_PASSWORD ?? 'owner-password-1';
const shots = process.env.SANF_SHOTS ?? '/tmp/sanfbox-e2e';

const require = createRequire(import.meta.url);
const puppeteer = require(process.env.SANF_PUPPETEER ?? 'puppeteer-core');
const chrome = process.env.SANF_CHROME ?? '/usr/bin/google-chrome';

function annotate(message) {
  const oneLine = String(message).replace(/\r?\n/g, '%0A');
  process.stdout.write(`::error::${oneLine}\n`);
}

function fail(step, detail) {
  const message = `FAILED at ${step}: ${detail}`;
  console.error(message);
  annotate(message);
  process.exit(1);
}

let livePage = null;

async function describePage() {
  if (!livePage) return 'no page was open';
  try {
    const [url, title, text] = await Promise.all([
      Promise.resolve(livePage.url()),
      livePage.title().catch(() => ''),
      livePage.evaluate(() => document.body?.innerText ?? '').catch(() => ''),
    ]);
    return `page ${url} title "${title}" said: ${text.replace(/\s+/g, ' ').slice(0, 500)}`;
  } catch (error) {
    return `the page could not be read: ${error.message}`;
  }
}

process.on('unhandledRejection', async (error) => {
  annotate(`the walk threw: ${error?.message ?? error}. ${await describePage()}`);
  process.exit(1);
});

let cookie = '';

async function send(path, init = {}) {
  let response;
  try {
    response = await fetch(new URL(path, api), {
      ...init,
      headers: { ...(cookie ? { cookie } : {}), ...(init.headers ?? {}) },
    });
  } catch (error) {
    fail(`the API at ${api}`, `no answer at all: ${error.message}`);
  }

  const set = response.headers.getSetCookie?.() ?? [];
  for (const line of set) {
    const pair = line.split(';')[0];
    if (!pair) continue;
    const [name] = pair.split('=');
    const others = cookie.split('; ').filter((entry) => entry && !entry.startsWith(`${name}=`));
    cookie = [...others, pair].join('; ');
  }
  return response;
}

async function apiJson(path, method, body) {
  const response = await send(path, {
    method,
    headers: { 'content-type': 'application/json', 'X-Sanf-Client': 'web' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let parsed = null;
  try { parsed = text ? JSON.parse(text) : null; } catch { parsed = text; }
  return { status: response.status, body: parsed };
}

async function apiForm(path, form) {
  const response = await send(path, { method: 'POST', headers: { 'X-Sanf-Client': 'web' }, body: form });
  const text = await response.text();
  let parsed = null;
  try { parsed = text ? JSON.parse(text) : null; } catch { parsed = text; }
  return { status: response.status, body: parsed };
}

// The supplier this walk sells from. A fixed title so a re-run finds the row it made rather than adding a second.
const supplierTitle = 'مورد الأوردر الآلي';
const supplierValue = 'https://order-walk.example';
const productName = 'شامبو الأوردر الآلي';
const approvedAmount = 4500;
const currency = 'EGP';

await mkdir(shots, { recursive: true });

const signIn = await apiJson('/api/auth/sign-in', 'POST', { email, password });
if (signIn.status !== 200) {
  fail('API sign-in', `${signIn.status} ${JSON.stringify(signIn.body)} - the API is up but would not sign this owner in`);
}

const created = await apiJson('/api/suppliers', 'POST', {
  kind: 'website',
  value: supplierValue,
  title: supplierTitle,
  tags: [],
});
if (created.status !== 200 && created.status !== 409) {
  fail('API supplier create', `${created.status} ${JSON.stringify(created.body)}`);
}

let supplierId = created.body?.id;
if (!supplierId) {
  const found = await apiJson('/api/directory?visible=false', 'GET');
  supplierId = (Array.isArray(found.body) ? found.body : []).find((row) => row.title === supplierTitle)?.id;
}
if (!supplierId) fail('API supplier create', `no supplier id came back and none is in the directory: ${JSON.stringify(created.body).slice(0, 200)}`);

// One product from a CSV, through the same import a merchant's file goes through, so the package has a row to show. The bytes are
// the same every run, so a second run answers AlreadyImported with the first run's id - that import is already committed, and the
// offer it made is what the package needs.
const csv = `اسم المنتج,السعر\n${productName},40\n`;
const preview = await apiForm('/api/imports', (() => {
  const form = new FormData();
  form.append('file', new Blob([csv], { type: 'text/csv' }), 'order-walk.csv');
  form.append('supplierId', supplierId);
  return form;
})());
if (preview.status !== 200) fail('API import preview', `${preview.status} ${JSON.stringify(preview.body).slice(0, 300)}`);
if (!preview.body?.alreadyImported) {
  const commit = await apiJson(`/api/imports/${encodeURIComponent(preview.body.id)}/commit`, 'POST');
  if (commit.status !== 200) fail('API import commit', `${commit.status} ${JSON.stringify(commit.body).slice(0, 300)}`);
}

const draft = await apiJson('/api/packages/drafts', 'POST', { formats: ['xlsx'], rowCap: 200, supplierId });
if (draft.status !== 200) fail('API draft create', `${draft.status} ${JSON.stringify(draft.body).slice(0, 300)}`);
const draftId = draft.body?.id;
if (!draftId) fail('API draft create', `no draft id came back: ${JSON.stringify(draft.body).slice(0, 200)}`);

const priced = await apiJson(`/api/packages/drafts/${encodeURIComponent(draftId)}/price`, 'POST', { amount: approvedAmount, currency });
if (priced.status !== 200) fail('API approved price', `${priced.status} ${JSON.stringify(priced.body).slice(0, 300)}`);

// A package with no approved price is not a sale, so publishing refuses until the price is set; setting it first is the order an
// operator works in, and the walk does the same rather than reaching the publish route a shortcut.
const published = await apiJson(`/api/packages/drafts/${encodeURIComponent(draftId)}/publish`, 'POST');
if (published.status !== 200) fail('API publish', `${published.status} ${JSON.stringify(published.body).slice(0, 300)}`);
const publicationToken = published.body?.token;
const accessCode = published.body?.code;
if (!publicationToken || !accessCode) fail('API publish', `publish answered without a token and a code: ${JSON.stringify(published.body).slice(0, 300)}`);

const browser = await puppeteer.launch({ executablePath: chrome, args: ['--no-sandbox'] });
try {
  const page = await browser.newPage();
  livePage = page;
  await page.setViewport({ width: 1440, height: 1200, deviceScaleFactor: 1 });

  // 1. The link alone opens nothing: the page asks for the code before it asks the server for anything.
  await page.goto(new URL(`/p/${publicationToken}`, app).href, { waitUntil: 'networkidle0' });
  const gateText = await page.evaluate(() => document.body.innerText);
  if (!gateText.includes('محتاجة كود')) {
    fail('the published link', `the link opened without asking for its code. ${await describePage()}`);
  }

  const codeField = await page.$('#published-code');
  if (!codeField) fail('the published link', `the code box is not on the page. ${await describePage()}`);
  await codeField.type(accessCode);
  await Promise.all([
    page.waitForNavigation({ waitUntil: 'networkidle0' }).catch(() => {}),
    page.evaluate(() => document.querySelector('form.code-form')?.requestSubmit()),
  ]);
  await new Promise((resolve) => setTimeout(resolve, 800));

  const packageText = await page.evaluate(() => document.body.innerText);
  if (!packageText.includes(supplierTitle)) {
    fail('the published package', `the code did not open the package: the supplier title is not on the page. ${await describePage()}`);
  }
  if (!packageText.includes(productName)) {
    fail('the published package', `the package opened without its row ${productName}. ${await describePage()}`);
  }
  if (!packageText.includes('٤٬٥٠٠') && !packageText.includes('4500') && !packageText.includes('4,500')) {
    fail('the published package', `the approved price ${approvedAmount} ${currency} is not on the page. ${await describePage()}`);
  }
  const packageShot = `${shots}/order-published.png`;
  await page.screenshot({ path: packageShot, fullPage: false });

  // 2. An order for that package, confirmed by hand the way an operator confirms a transfer they saw on a statement.
  const placed = await apiJson('/api/orders', 'POST', { draftId, amount: approvedAmount, currency });
  if (placed.status !== 200) fail('API order place', `${placed.status} ${JSON.stringify(placed.body).slice(0, 300)}`);
  const reference = placed.body?.reference;
  if (!reference) fail('API order place', `no reference came back: ${JSON.stringify(placed.body).slice(0, 200)}`);

  const confirmed = await apiJson(`/api/orders/${encodeURIComponent(reference)}/confirm`, 'POST', {
    settlementReference: 'E2E-WALK-0001',
    amount: approvedAmount,
    verifiedBy: 'the browser walk',
  });
  if (confirmed.status !== 200) fail('API order confirm', `${confirmed.status} ${JSON.stringify(confirmed.body).slice(0, 300)}`);

  // 3. The file the buyer receives. A small PDF: the route keeps the artefact as it arrived and only checks the extension.
  const pdf = Buffer.from(
    '%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n' +
    '3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n',
    'utf8');
  const uploaded = await apiForm(`/api/orders/${encodeURIComponent(reference)}/file`, (() => {
    const form = new FormData();
    form.append('file', new Blob([pdf], { type: 'application/pdf' }), 'order-walk.pdf');
    return form;
  })());
  if (uploaded.status !== 200) fail('API order file', `${uploaded.status} ${JSON.stringify(uploaded.body).slice(0, 300)}`);

  // 4. The buyer's link. Its page must say the amount and offer the one download.
  const granted = await apiJson(`/api/orders/${encodeURIComponent(reference)}/grant`, 'POST');
  if (granted.status !== 200) fail('API order grant', `${granted.status} ${JSON.stringify(granted.body).slice(0, 400)}`);
  const downloadUrl = granted.body?.downloadUrl;
  if (!downloadUrl) fail('API order grant', `no download url came back: ${JSON.stringify(granted.body).slice(0, 200)}`);
  const grantToken = decodeURIComponent(downloadUrl.split('/').pop());

  await page.goto(new URL(`/o/${grantToken}`, app).href, { waitUntil: 'networkidle0' });
  await new Promise((resolve) => setTimeout(resolve, 500));
  const buyerText = await page.evaluate(() => document.body.innerText);
  if (!buyerText.includes(reference)) fail("the buyer's page", `the order reference is not on the page. ${await describePage()}`);
  if (!buyerText.includes('نزّل الباقة')) fail("the buyer's page", `there is no download link on a paid order. ${await describePage()}`);
  const buyerShot = `${shots}/order-buyer.png`;
  await page.screenshot({ path: buyerShot, fullPage: false });

  // 5. The download, clicked in the browser rather than fetched: the buyer's own gesture, and the file the browser receives.
  const downloadDir = `${shots}/downloads`;
  await mkdir(downloadDir, { recursive: true });
  const client = await page.createCDPSession();
  await client.send('Page.setDownloadBehavior', { behavior: 'allow', downloadPath: downloadDir });

  const before = new Set(await readdir(downloadDir));
  await page.evaluate(() => document.querySelector('a.download-button')?.click());
  let arrived = null;
  for (let attempt = 0; attempt < 40; attempt += 1) {
    await new Promise((resolve) => setTimeout(resolve, 500));
    const now = (await readdir(downloadDir)).filter((name) => !name.endsWith('.crdownload'));
    const fresh = now.find((name) => !before.has(name));
    if (fresh) {
      const info = await stat(`${downloadDir}/${fresh}`);
      if (info.size > 0) { arrived = { name: fresh, size: info.size }; break; }
    }
  }
  if (!arrived) fail('the download', `the first download never arrived in ${downloadDir}. ${await describePage()}`);

  // 6. The same link again: the page says it was used, and the route itself refuses. A buyer who reloads must not be told the
  // download is still open, and a second request must not hand the file over.
  await page.goto(new URL(`/o/${grantToken}`, app).href, { waitUntil: 'networkidle0' });
  await new Promise((resolve) => setTimeout(resolve, 500));
  const secondText = await page.evaluate(() => document.body.innerText);
  if (!secondText.includes('اتستخدم قبل كده')) {
    fail("the buyer's page", `after the download the page does not say the link was used. ${await describePage()}`);
  }
  if (secondText.includes('نزّل الباقة')) {
    fail("the buyer's page", `after the download the page still offers the download. ${await describePage()}`);
  }

  const second = await send(downloadUrl, { method: 'GET', headers: { 'X-Sanf-Client': 'web' } });
  const secondBody = await second.text();
  if (second.status !== 410) {
    fail('the download', `a second download answered ${second.status} instead of 410: ${secondBody.slice(0, 200)}`);
  }

  const usedShot = `${shots}/order-used.png`;
  await page.screenshot({ path: usedShot, fullPage: false });
  console.log(
    `the order journey ran: ${reference}, package ${publicationToken} opened with its code, ` +
    `${arrived.name} (${arrived.size} bytes) delivered once, the second attempt answered ${second.status}. ` +
    `pictures at ${packageShot}, ${buyerShot}, ${usedShot}`);
} finally {
  await browser.close();
}
