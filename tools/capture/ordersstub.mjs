// The capture stub: what the SP-015 screenshots are drawn from.
//
// It serves the built Angular app and answers the routes those screens read, with the payload shape each route actually sends. The keys
// each answer carries are recorded in docs/commercial/evidence/capture-fixtures.json, and tests/SanfBox.Tests.Unit/RouteShapeTests.cs
// compares that fixture to the answer the route builds - so a route that gains a field, or a stub that invents one, fails the unit suite
// rather than photographing a screen nobody will see. That has happened twice; see docs/commercial/evidence/SP-015-sweep.md.
//
// Run it from the repository root after `npx ng build` in frontend/: `node tools/capture/ordersstub.mjs`, then point a browser at
// http://127.0.0.1:4400.

// A stub of the four answers the pilot order screen reads, serving the built app. Every payload is the shape the real route sends:
// GET /api/orders -> { orders }, GET /api/packages/drafts -> an array, GET /api/packs/recent -> { packs }, GET /api/auth/me -> Me.
// A stub that answered a shape the API never sends would photograph a screen nobody will see.
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join } from 'node:path';

const root = '/workspace/sanfbox2/frontend/dist/web/browser';
const port = 4400;

const orders = [
  {
    reference: 'ORD-2026-0007',
    state: 'Confirmed',
    draftId: 'draft-4f2a',
    version: 3,
    amount: 4500,
    currency: 'EGP',
    placedAt: '2026-12-17T20:15:00+02:00',
    confirmedAt: '2026-12-17T21:02:00+02:00',
    rejectedAt: null,
    rejectionReason: null,
    downloadExpiresAt: '2026-12-24T21:02:00+02:00',
    canDownload: true,
    settlement: null,
    refund: null,
  },
  {
    reference: 'ORD-2026-0006',
    state: 'Placed',
    draftId: 'draft-4f2a',
    version: 2,
    amount: 3000,
    currency: 'EGP',
    placedAt: '2026-12-16T11:40:00+02:00',
    confirmedAt: null,
    rejectedAt: null,
    rejectionReason: null,
    downloadExpiresAt: null,
    canDownload: false,
    settlement: null,
    refund: null,
  },
  {
    reference: 'ORD-2026-0005',
    state: 'Refunded',
    draftId: 'draft-11b0',
    version: 1,
    amount: 1200,
    currency: 'EGP',
    placedAt: '2026-12-12T09:05:00+02:00',
    confirmedAt: '2026-12-12T10:00:00+02:00',
    rejectedAt: null,
    rejectionReason: null,
    downloadExpiresAt: '2026-12-19T10:00:00+02:00',
    canDownload: false,
    settlement: { reference: 'BANK-2026-0091', amount: 1200, verifiedBy: 'owner@example.com', verifiedAt: '2026-12-15T10:05:00+02:00' },
    refund: { amount: 1200, reason: 'الملف نزل ناقص صفين، رجّعنا المبلغ كامل.', refundedBy: 'owner@example.com', refundedAt: '2026-12-15T12:30:00+02:00' },
  },
];

const drafts = [
  { id: 'draft-4f2a', supplierId: 'supplier-1', formats: ['pdf', 'docx'], rowCap: 2000, version: 3, createdAt: '2026-12-17T19:00:00+02:00', approvedPrice: 4500, approvedPriceCurrency: 'EGP', hasApprovedPrice: true },
  { id: 'draft-11b0', supplierId: 'supplier-2', formats: ['pdf'], rowCap: 500, version: 1, createdAt: '2026-12-11T12:00:00+02:00', approvedPrice: null, approvedPriceCurrency: null, hasApprovedPrice: false },
];

const packs = [
  { id: 'pack-9c31', kind: 'TelegramChannel', value: '@tarek-wholesale', builtAt: '2026-12-17T18:40:00+02:00', productCount: 128, docxBytes: 48211, pdfBytes: 91230 },
  { id: 'pack-71ad', kind: 'Website', value: 'https://elmasry-market.example', builtAt: '2026-12-16T13:20:00+02:00', productCount: 42, docxBytes: 20114, pdfBytes: 38890 },
];

const json = (response, body) => {
  response.writeHead(200, { 'content-type': 'application/json; charset=utf-8' });
  response.end(JSON.stringify(body));
};

const types = { '.js': 'text/javascript', '.css': 'text/css', '.html': 'text/html; charset=utf-8', '.ico': 'image/x-icon', '.woff2': 'font/woff2', '.svg': 'image/svg+xml', '.png': 'image/png' };

createServer(async (request, response) => {
  const url = new URL(request.url, `http://127.0.0.1:${port}`);
  const path = url.pathname;

  if (path === '/api/auth/me') {
    // The route sends five keys and no others: email, role, and the account's allowance, used and remaining. An earlier version of
    // this stub sent an id and a name the route never sends and left the three numbers out, so a picture of a screen that shows an
    // allowance would have shown a blank the product does not have.
    return json(response, { email: 'owner@example.com', role: 'Owner', allowance: 40, used: 12, remaining: 28 });
  }

  if (path === '/api/orders' && request.method === 'GET') {
    return json(response, { orders });
  }

  if (path === '/api/packages/drafts') {
    return json(response, drafts);
  }

  if (path === '/api/suppliers' && request.method === 'GET') {
    // The screen asks twice, once per kind, and the route filters on it. A stub that ignored the filter answered both calls
    // with every supplier, which photographed four rows where the product shows two - a defect the product does not have.
    // The value carries no at-sign: the route stores what the channel parser names, and the screen adds the at-sign back.
    const kind = url.searchParams.get('kind');
    const all = [
      { id: 'supplier-1', kind: 'telegram', value: 'tarekwholesale', title: 'توريد طارق', tags: ['مواد غذائية'], createdAt: '2026-12-10T09:00:00+02:00' },
      { id: 'supplier-2', kind: 'website', value: 'https://elmasry-market.example', title: 'المصري ماركت', tags: [], createdAt: '2026-12-09T09:00:00+02:00' },
    ];
    return json(response, kind ? all.filter((row) => row.kind === kind) : all);
  }

  if (path === '/api/suppliers/supplier-1/contacts') {
    return json(response, {
      supplierId: 'supplier-1',
      state: 'read',
      readAt: '2026-12-17T18:40:00+02:00',
      source: '@tarek-wholesale',
      contacts: [
        { kind: 'WhatsApp', value: '+201001234567', origin: 'published', recordedBy: null, recordedAt: null, link: 'https://wa.me/201001234567', compose: 'مساء الخير، بخصوص أسعار الشاي الأبيض ٢٥٠ جرام: متاح عندكم الكرتونة بكام؟' },
        { kind: 'Phone', value: '+20223456789', origin: 'typed', recordedBy: 'owner@example.com', recordedAt: '2026-12-18T01:20:00+02:00', link: 'tel:+20223456789', compose: 'مساء الخير، بخصوص أسعار الشاي الأبيض ٢٥٠ جرام: متاح عندكم الكرتونة بكام؟' },
        { kind: 'Username', value: '@tarek_sales', origin: 'published', recordedBy: null, recordedAt: null, link: 'https://t.me/tarek_sales', compose: 'مساء الخير، بخصوص أسعار الشاي الأبيض ٢٥٠ جرام: متاح عندكم الكرتونة بكام؟' },
      ],
    });
  }

  if (path === '/api/suppliers/supplier-2/contacts') {
    return json(response, { supplierId: 'supplier-2', state: 'never-read', readAt: null, source: null, contacts: [] });
  }

  if (path === '/api/catalogue/results') {
    return json(response, {
      cap: 500,
      more: false,
      unlinked: 0,
      rows: [
        { offerId: 'offer-1', supplierId: 'supplier-1', supplier: 'توريد طارق', productId: 'product-1', title: 'شاي كشري ٢٥٠ جرام', category: 'مواد غذائية', sku: 'TEA-250', variant: null, unit: 'كرتونة', price: 576, currency: 'EGP', stock: 'متاح', stockQuantity: 40, readAt: '2026-12-17T18:40:00+02:00', source: 'https://elmasry-market.example/tea' },
        { offerId: 'offer-2', supplierId: 'supplier-1', supplier: 'توريد طارق', productId: 'product-2', title: 'سكر ١ كيلو', category: 'مواد غذائية', sku: 'SUG-1', variant: null, unit: 'كرتونة', price: 420, currency: 'EGP', stock: 'متاح', stockQuantity: 12, readAt: '2026-12-17T18:40:00+02:00', source: '@tarek-wholesale' },
      ],
    });
  }

  if (path === '/api/packs/recent') {
    return json(response, { packs });
  }

  if (path === '/api/cache' && request.method === 'GET') {
    // An array, because the route answers an array. Two entries, because one row cannot show whether a table sorts, and a reader name and a
    // size that differ between them, because those are the columns a person scans.
    return json(response, [
      { id: 'cache-1', kind: 'TelegramChannel', source: 'tarekwholesale', builtAt: '2026-12-18T05:40:00+02:00', products: 41, reader: 'vision', docxBytes: 180000, pdfBytes: 240000, bytes: 420000 },
      { id: 'cache-2', kind: 'Website', source: 'https://elmasry-market.example', builtAt: '2026-12-17T21:10:00+02:00', products: 12, reader: 'ocr', docxBytes: 62000, pdfBytes: 88000, bytes: 150000 },
    ]);
  }

  if (path === '/api/accounts' && request.method === 'GET') {
    // The route answers an array, so this answers an array. Two accounts, one with an allowance left and one spent, because the numbers the
    // screen prints - used, remaining, attempts - are the reason the screen exists and one row cannot show the difference.
    return json(response, [
      { id: 'account-owner', email: 'owner@example.com', role: 'Owner', allowance: 40, used: 12, remaining: 28, hasPassword: true, isActive: true, lastSignInAt: '2026-12-18T06:02:00+02:00', createdAt: '2026-12-01T09:00:00+02:00' },
      { id: 'account-2', email: 'buyer@example.com', role: 'User', allowance: 10, used: 10, remaining: 0, hasPassword: true, isActive: true, lastSignInAt: null, createdAt: '2026-12-10T11:30:00+02:00' },
    ]);
  }

  if (path === '/api/imports' && request.method === 'GET') {
    // The route answers an array. Two runs, one previewed and one committed, because the screen draws the two states differently and one
    // row cannot show both.
    return json(response, [
      { id: 'run-1', source: 'Xlsx', fileName: 'stock-december.xlsx', state: 'Previewed', rows: 41, faults: 2, committed: 0, createdAt: '2026-12-18T05:10:00+02:00', committedAt: null },
      { id: 'run-2', source: 'Csv', fileName: 'stock-november.csv', state: 'Committed', rows: 38, faults: 0, committed: 38, createdAt: '2026-12-15T10:00:00+02:00', committedAt: '2026-12-15T10:04:00+02:00' },
    ]);
  }

  if (path === '/api/email/providers' && request.method === 'GET') {
    return json(response, [
      { id: 'provider-1', kind: 'smtp', name: 'الجيميل بتاع المحل', host: 'smtp.gmail.com', port: 587, userName: 'owner@example.com', fromAddress: 'owner@example.com', hasSecret: true, maskedTail: '1a2b', isActive: true, updatedAt: '2026-12-17T20:00:00+02:00' },
    ]);
  }

  if (path === '/api/email/last-sent' && request.method === 'GET') {
    return json(response, { recipient: 'buyer@example.com', subject: 'ملف الشهر', sentAt: '2026-12-18T04:30:00+02:00' });
  }

  if (path === '/api/settings') {
    // Three cache-hours numbers, not one: what he set (null - nobody chose), the deployment's default, and the one the build obeys. A stub
    // that sent only the last would photograph a screen that cannot show the difference, which is the whole reason the screen exists.
    return json(response, {
      tableSampleSize: 20,
      countEmptySearches: true,
      localOnly: false,
      geminiEnabled: true,
      cloudflareEnabled: true,
      quotas: {
        exportsUsedThisHour: 3,
        sources: 50,
        rows: 2000,
        images: 200,
        exportsPerHour: 60,
        parallelBuilds: 2,
        areDefaults: true,
        ranges: {
          sources: { min: 1, max: 5000 },
          rows: { min: 1, max: 100000 },
          images: { min: 1, max: 5000 },
          exportsPerHour: { min: 1, max: 600 },
          parallelBuilds: { min: 1, max: 16 },
        },
      },
      supplierCacheHours: null,
      supplierCacheHoursDefault: 24,
      supplierCacheHoursInForce: 24,
      cacheHoursRange: { min: 1, max: 720 },
      sampleSizeRange: { min: 1, max: 500 },
    });
  }

  if (path === '/api/jobs' && request.method === 'GET') {
    // The queue's own answer: a count and the jobs, each with every field the route sends. The jobs screen shows the failure text in full,
    // so the failed job here carries a real one rather than null - a picture of a queue with no reason in it is a picture of the one thing
    // this screen exists to show. The states are the queue's own words: Queued, Running, Done, Failed, Cancelled.
    return json(response, {
      count: 3,
      jobs: [
        { id: 'job-8f21', kind: 'build', source: 'tarekwholesale', status: 'Running', leaseOwner: 'worker-1', leaseExpiresAt: '2026-12-18T06:55:00+02:00', attempts: 1, progress: 40, lastError: null },
        { id: 'job-8f20', kind: 'build', source: 'kidsworldstore', status: 'Done', leaseOwner: null, leaseExpiresAt: null, attempts: 1, progress: 100, lastError: null },
        { id: 'job-8f19', kind: 'build', source: 'elmasry-market', status: 'Failed', leaseOwner: null, leaseExpiresAt: null, attempts: 3, progress: 70, lastError: 'الصفحة مردتش بعد ٣ محاولات' },
      ],
    });
  }

  if (path === '/api/directory' && request.method === 'GET') {
    // The directory's own shape, field for field: id, title, visibility, category, geography, tags and every source with its kind, value,
    // status and identity key. Two suppliers, one hidden, so the screen shows both a visible row and the state the visible-only filter hides.
    const all = [
      {
        id: 'supplier-1',
        title: 'توريد طارق',
        visibility: 'Visible',
        category: 'مواد غذائية',
        geography: 'القاهرة',
        tags: ['جملة', 'مخبوزات'],
        sources: [
          { kind: 'TelegramChannel', value: 'tarekwholesale', status: 'Qualified', identityKey: 'tg:tarekwholesale' },
          { kind: 'Website', value: 'https://tarekwholesale.example', status: 'Proposed', identityKey: 'web:tarekwholesale.example' },
        ],
      },
      {
        id: 'supplier-2',
        title: 'المصري ماركت',
        visibility: 'Hidden',
        category: null,
        geography: null,
        tags: [],
        sources: [
          { kind: 'Website', value: 'https://elmasry-market.example', status: 'Denied', identityKey: 'web:elmasry-market.example' },
        ],
      },
    ];
    const onlyVisible = url.searchParams.get('visible') === 'true';
    return json(response, onlyVisible ? all.filter((entry) => entry.visibility === 'Visible') : all);
  }

  if (path === '/api/email/template' && request.method === 'GET') {
    // The reset email as the store holds it, with the placeholders the route publishes - the four the template understands, spelled the way
    // the API spells them, because the screen prints them verbatim as the words a merchant may use.
    return json(response, {
      subject: 'باسورد جديد لـ {{name}}',
      body: 'أهلاً {{name}}،\n\nعملنا لك باسورد جديد على سانف بوكس. اضغط اللينك ده عشان تدخل: {{link}}\n\nاللينك شغال لحد {{expires}}.',
      buttonLabel: 'ادخل على حسابك',
      placeholders: ['{{name}}', '{{email}}', '{{link}}', '{{expires}}'],
    });
  }

  if (path.startsWith('/api/published/') && request.method === 'GET') {
    // The publication's payload exactly as it was stored at publish time - the shape the buyer's page renders, with the version as a number
    // because that is what the payload holds. Rows carry a price, a carton price, a currency and an availability, and none of them carries a
    // source address or a contact detail, because the published payload never held one.
    return json(response, {
      supplierTitle: 'توريد طارق',
      version: 7,
      publishedAt: '2026-12-17T18:40:00+02:00',
      expiresAt: '2026-12-24T18:40:00+02:00',
      approvedPrice: 1250,
      approvedPriceCurrency: 'EGP',
      rows: [
        { name: 'شاي كشري ٥٠ جرام', code: 'TEA-250', category: 'مشروبات', unitPrice: 6.75, cartonPrice: 402, currency: 'EGP', availability: 'متوفر', publishedAt: '2026-12-17T18:40:00+02:00' },
        { name: 'سكر ١ كيلو', code: 'SUG-1', category: 'بقالة', unitPrice: 4.5, cartonPrice: 270, currency: 'EGP', availability: 'متوفر', publishedAt: '2026-12-17T18:40:00+02:00' },
      ],
    });
  }

  if (path.startsWith('/api/orders/page/') && request.method === 'GET') {
    // The buyer's own page: the order's reference, its state, what it cost, the one file and the window on it, and the two answers the owner
    // configured - where the money goes and who to ask. Every value here is the server's; the page computes none of it.
    return json(response, {
      reference: 'SB-2026-0041',
      state: 'Confirmed',
      amount: 1250,
      currency: 'EGP',
      fileName: 'tarekwholesale-7.xlsx',
      ready: true,
      canDownload: true,
      downloadUsedAt: null,
      downloadExpiresAt: '2026-12-21T18:40:00+02:00',
      moneyDestination: 'إنستاباي على 01000000000',
      supportAddress: 'owner@example.com',
    });
  }

  if (path.startsWith('/api/')) {
    response.writeHead(200, { 'content-type': 'application/json' });
    return response.end('{}');
  }

  // The app: a file when it exists, index.html otherwise, because the routes are client-side.
  const file = join(root, path === '/' ? 'index.html' : path);
  try {
    const body = await readFile(file);
    response.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' });
    return response.end(body);
  } catch {
    const body = await readFile(join(root, 'index.html'));
    response.writeHead(200, { 'content-type': 'text/html; charset=utf-8' });
    return response.end(body);
  }
}).listen(port, '127.0.0.1', () => process.stdout.write(`stub on ${port}\n`));
