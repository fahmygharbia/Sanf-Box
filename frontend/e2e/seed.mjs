#!/usr/bin/env node
// Puts sanitized data into the API the capture job starts, so the screens render rows nobody could mistake for a real
// supplier's: every name, SKU and price here is invented, and the supplier's address is on the reserved .example domain.
//
//   node frontend/e2e/seed.mjs [--api http://127.0.0.1:5210]
import process from 'node:process';

const args = process.argv.slice(2);
const index = args.indexOf('--api');
const api = (index >= 0 && args[index + 1]) || process.env.SANF_CAPTURE_API || 'http://127.0.0.1:5210';
const email = process.env.SANF_SEED_EMAIL ?? 'owner@example.com';
const password = process.env.SANF_SEED_PASSWORD ?? 'owner-password-1';

/** The client header the API asks of a browser mutation, and the cookie jar the sign-in fills. */
let cookie = '';

const call = async (path, body, method = 'POST') => {
  const answer = await fetch(`${api}${path}`, {
    method,
    headers: {
      'content-type': 'application/json',
      'x-sanf-client': 'web',
      ...(cookie ? { cookie } : {}),
    },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  const setCookie = answer.headers.getSetCookie?.() ?? [];
  if (setCookie.length > 0) {
    cookie = setCookie.map((one) => one.split(';')[0]).join('; ');
  }

  const text = await answer.text();
  if (!answer.ok) {
    throw new Error(`${method} ${path} answered ${answer.status}: ${text}`);
  }

  return text ? JSON.parse(text) : null;
};

const main = async () => {
  await call('/api/auth/sign-in', { email, password });

  const supplier = await call('/api/suppliers', {
    kind: 'website',
    value: 'https://sample-supplier.example/',
    title: 'مورد تجريبي للعرض',
    tags: ['capture'],
  });

  const supplierId = supplier?.id ?? supplier?.Id;
  if (!supplierId) {
    throw new Error(`the supplier route answered without an id: ${JSON.stringify(supplier)}`);
  }

  const offers = [
    { sku: 'SB-1001', saleUnit: 'كرتونة', unitsPerCarton: 12, minimumOrder: 12, stock: 'Known', stockQuantity: 40 },
    { sku: 'SB-1002', saleUnit: 'كرتونة', unitsPerCarton: 24, minimumOrder: 6, stock: 'Known', stockQuantity: 18 },
    { sku: 'SB-1003', saleUnit: 'قطعة', unitsPerCarton: 1, minimumOrder: 1, stock: 'OutOfStock' },
    { sku: 'SB-1004', saleUnit: 'كرتونة', unitsPerCarton: 6, stock: 'Unknown' },
  ];

  for (const offer of offers) {
    await call('/api/catalogue/offers', { supplierId, ...offer });
  }

  process.stdout.write(`seeded supplier ${supplierId} with ${offers.length} offers\n`);
};

await main();
