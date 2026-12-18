// The directory screen, against a running API rather than a stub.
//
// The capture sweep proved the screen's layout against a stub. This proves the screen against the real thing: a supplier created through the API,
// then the page opened in a browser, signed in the way a person signs in, showing that supplier with the source it was created with.
//
//   SANF_APP=http://127.0.0.1:4200 SANF_API=http://127.0.0.1:5080 SANF_OWNER_EMAIL=... SANF_OWNER_PASSWORD=... \
//     SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=/path/to/puppeteer-core node tools/e2e/directory-walk.mjs
//
// It exits non-zero with the reason on stderr. A walk that cannot tell "the screen is wrong" from "the API is not there" is not worth running, so
// every step says which one it was.

import { mkdir } from 'node:fs/promises';
import { createRequire } from 'node:module';

const app = process.env.SANF_APP ?? 'http://127.0.0.1:4200';
const api = process.env.SANF_API ?? 'http://127.0.0.1:5080';
const email = process.env.SANF_OWNER_EMAIL ?? 'owner@example.com';
const password = process.env.SANF_OWNER_PASSWORD ?? 'owner-password-1';
const shots = process.env.SANF_SHOTS ?? '/tmp/sanfbox-e2e';

// require rather than import: a package name resolves either way, but a path to an installed copy is a directory, and an ESM import of a directory
// fails. This walk is pointed at an installed copy often enough that the difference matters.
const require = createRequire(import.meta.url);
const puppeteer = require(process.env.SANF_PUPPETEER ?? 'puppeteer-core');
const chrome = process.env.SANF_CHROME ?? '/usr/bin/google-chrome';

// A GitHub workflow command, because a job's log is not readable through the API and an annotation is. One line, newlines escaped the way the
// runner expects, so the next run says what happened instead of "exited with code 1".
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

// What the browser was looking at when something went wrong: the URL, the title and the start of the text. Without this the annotation can only say
// that the screen was not what the walk expected, which is not a fact anybody can act on.
let livePage = null;

async function describePage() {
  if (!livePage) return 'no page was open';
  try {
    const [url, title, text] = await Promise.all([
      Promise.resolve(livePage.url()),
      livePage.title().catch(() => ''),
      livePage.evaluate(() => document.body?.innerText ?? '').catch(() => ''),
    ]);
    return `page ${url} title "${title}" said: ${text.replace(/\s+/g, ' ').slice(0, 400)}`;
  } catch (error) {
    return `the page could not be read: ${error.message}`;
  }
}

process.on('unhandledRejection', async (error) => {
  annotate(`the walk threw: ${error?.message ?? error}. ${await describePage()}`);
  process.exit(1);
});

// Sign-in answers with a cookie, and every route after it is authorized by that cookie rather than by a token in the body. The walk keeps it here
// and sends it on every call; without this the supplier create comes back 401 and the walk never reaches the browser.
let cookie = '';

async function apiFetch(path, init = {}) {
  let response;
  try {
    response = await fetch(new URL(path, api), {
      ...init,
      headers: {
        'content-type': 'application/json',
        'X-Sanf-Client': 'web',
        ...(cookie ? { cookie } : {}),
        ...(init.headers ?? {}),
      },
    });
  } catch (error) {
    // A refusal and an absent API are different faults and the report has to say which: this one means nothing is listening at all.
    fail(`the API at ${api}`, `no answer at all: ${error.message}`);
  }

  // Keep the session cookie, and keep it current: a later response may rotate it.
  const set = response.headers.getSetCookie?.() ?? [];
  for (const line of set) {
    const pair = line.split(';')[0];
    if (!pair) continue;
    const [name] = pair.split('=');
    const others = cookie.split('; ').filter((entry) => entry && !entry.startsWith(`${name}=`));
    cookie = [...others, pair].join('; ');
  }

  const text = await response.text();
  let body = null;
  try { body = text ? JSON.parse(text) : null; } catch { body = text; }
  return { status: response.status, body };
}

// The supplier this walk will look for on the screen. The handle is fixed so a re-run against the same database finds the row it made rather than
// adding a second one with the same name.
const supplierTitle = 'مورد التجربة الآلية';
const supplierValue = 'https://e2e-walk.example';

await mkdir(shots, { recursive: true });

const signIn = await apiFetch('/api/auth/sign-in', { method: 'POST', body: JSON.stringify({ email, password }) });
if (signIn.status !== 200) {
  fail('API sign-in', `${signIn.status} ${JSON.stringify(signIn.body)} - the API is up but would not sign this owner in`);
}

const created = await apiFetch('/api/suppliers', {
  method: 'POST',
  body: JSON.stringify({ kind: 'website', value: supplierValue, title: supplierTitle, tags: ['جملة'] }),
});
// 200 on the first run and 400 on a re-run that finds the same address already there: both leave a supplier the screen can show.
if (created.status !== 200 && created.status !== 400) {
  fail('API supplier create', `${created.status} ${JSON.stringify(created.body)}`);
}

const directory = await apiFetch('/api/directory?visible=false');
if (directory.status !== 200) {
  fail('API directory read', `${directory.status} ${JSON.stringify(directory.body)}`);
}
const listed = Array.isArray(directory.body) ? directory.body : [];
if (!listed.some((entry) => entry.title === supplierTitle || (entry.sources ?? []).some((source) => source.value === supplierValue))) {
  fail('API directory read', `the supplier created a moment ago is not in the directory: ${JSON.stringify(listed).slice(0, 300)}`);
}

const browser = await puppeteer.launch({ executablePath: chrome, args: ['--no-sandbox'] });
try {
  const page = await browser.newPage();
  livePage = page;
  await page.setViewport({ width: 1440, height: 1200, deviceScaleFactor: 1 });

  await page.goto(new URL('/login', app).href, { waitUntil: 'networkidle0' });
  const fields = await page.$$('input');
  if (fields.length < 2) fail('the sign-in screen', `expected two fields, found ${fields.length}`);
  await fields[0].type(email);
  await fields[1].type(password);
  await Promise.all([
    page.waitForNavigation({ waitUntil: 'networkidle0' }).catch(() => {}),
    page.keyboard.press('Enter'),
  ]);

  await page.goto(new URL('/admin/directory', app).href, { waitUntil: 'networkidle0' });
  await new Promise((resolve) => setTimeout(resolve, 800));

  const text = await page.evaluate(() => document.body.innerText);
  if (text.includes('ادخل على حسابك')) fail('the directory screen', `the sign-in screen is still showing, so the browser did not sign in. ${await describePage()}`);
  if (!text.includes(supplierTitle)) fail('the directory screen', `the supplier the API holds is not on the screen. ${await describePage()}`);
  if (!text.includes(supplierValue)) fail('the directory screen', `the supplier is listed without its source ${supplierValue}. ${await describePage()}`);

  const shot = `${shots}/directory-live.png`;
  await page.screenshot({ path: shot, fullPage: false });
  console.log(`the directory screen shows ${supplierTitle} and ${supplierValue}; picture at ${shot}`);
} finally {
  await browser.close();
}
