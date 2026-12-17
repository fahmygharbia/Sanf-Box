#!/usr/bin/env node
// Captures the running screen at the widths and themes the design gate asks for. It signs in through the API on the same
// browser context the pages load in, so the captures are of signed-in screens without depending on the sign-in form's
// markup, and it writes one PNG per route, width and colour scheme.
//
//   node frontend/e2e/capture.mjs [--base http://127.0.0.1:4300] [--out screens]
//
// Playwright is installed by the workflow, not by this package: the capture tooling is a job's business, not the app's.
import { mkdir } from 'node:fs/promises';
import path from 'node:path';
import process from 'node:process';
import { chromium } from 'playwright';

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const index = args.indexOf(`--${name}`);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
};

const base = option('base', process.env.SANF_CAPTURE_BASE ?? 'http://127.0.0.1:4300');
const out = path.resolve(option('out', 'screens'));
const email = process.env.SANF_SEED_EMAIL ?? 'owner@example.com';
const password = process.env.SANF_SEED_PASSWORD ?? 'owner-password-1';

/** The screens that exist today. As SP-011 adds shells and locales, this list grows with them. */
const routes = [
  { name: 'pack', path: '/' },
  { name: 'suppliers', path: '/suppliers' },
  { name: 'admin', path: '/admin' },
  { name: 'admin-directory', path: '/admin/directory' },
  { name: 'admin-access', path: '/admin/access' },
  { name: 'admin-email', path: '/admin/email' },
  { name: 'login', path: '/login', anonymous: true },
];

const widths = [390, 768, 1440];
const schemes = ['light', 'dark'];

const main = async () => {
  await mkdir(out, { recursive: true });
  const browser = await chromium.launch();
  let written = 0;

  try {
    for (const scheme of schemes) {
      for (const width of widths) {
        const context = await browser.newContext({ viewport: { width, height: 900 }, colorScheme: scheme, locale: 'ar-EG' });

        // One sign-in per context, through the API, on the context's own cookie jar.
        const answer = await context.request.post(`${base}/api/auth/sign-in`, {
          headers: { 'x-sanf-client': 'web' },
          data: { email, password },
        });
        if (!answer.ok()) {
          throw new Error(`sign-in answered ${answer.status()}: ${await answer.text()}`);
        }

        const page = await context.newPage();
        for (const route of routes) {
          await page.goto(`${base}${route.path}`, { waitUntil: 'networkidle' });
          await page.waitForTimeout(300);
          const file = path.join(out, `${route.name}-${width}-${scheme}.png`);
          await page.screenshot({ path: file, fullPage: true });
          written++;
          process.stdout.write(`${file}\n`);
        }

        await context.close();
      }
    }
  } finally {
    await browser.close();
  }

  process.stdout.write(`captured ${written} screens into ${out}\n`);
};

await main();
