// Serves the built screen and passes /api through to the API, so a browser sees one origin.
//
// The screen calls /api on its own origin, which is why the capture rig does the same thing with a stub behind it. This is that arrangement for
// the real thing: the static files from frontend/dist, and everything under /api forwarded to the API the CI job started.
//
//   SANF_API=http://127.0.0.1:5080 SANF_DIST=frontend/dist/web SANF_PORT=4200 node tools/e2e/serve.mjs
//
// It answers /api/health itself only if the API does not, which never happens in a run that is set up correctly; that path exists so a broken
// start says "the API is not there" rather than showing a blank page.

import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, join, normalize } from 'node:path';

const api = process.env.SANF_API ?? 'http://127.0.0.1:5080';
// Angular writes the browser bundle under dist/<project>/browser, so the default points there; SANF_DIST overrides it for any other layout.
const dist = process.env.SANF_DIST ?? 'frontend/dist/web/browser';
const port = Number(process.env.SANF_PORT ?? 4200);

const types = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.webp': 'image/webp',
  '.woff': 'font/woff',
  '.woff2': 'font/woff2',
  '.ico': 'image/x-icon',
};

const server = createServer(async (request, response) => {
  const url = new URL(request.url ?? '/', `http://127.0.0.1:${port}`);

  if (url.pathname.startsWith('/api/')) {
    const target = new URL(url.pathname + url.search, api);
    const headers = { ...request.headers, host: target.host };
    delete headers.connection;

    const body = [];
    for await (const chunk of request) body.push(chunk);

    try {
      const upstream = await fetch(target, {
        method: request.method,
        headers,
        body: request.method === 'GET' || request.method === 'HEAD' ? undefined : Buffer.concat(body),
        redirect: 'manual',
      });

      const out = {};
      upstream.headers.forEach((value, key) => {
        // The API sets cookies for its own host; the browser is on this one, so the attributes that pin a host are dropped.
        if (key === 'set-cookie') return;
        out[key] = value;
      });
      const cookies = upstream.headers.getSetCookie?.() ?? [];
      if (cookies.length) out['set-cookie'] = cookies.map((cookie) => cookie.replace(/;\s*Domain=[^;]+/i, ''));

      response.writeHead(upstream.status, out);
      response.end(Buffer.from(await upstream.arrayBuffer()));
    } catch (error) {
      response.writeHead(502, { 'content-type': 'application/json; charset=utf-8' });
      response.end(JSON.stringify({ error: `the API at ${api} did not answer: ${error.message}` }));
    }
    return;
  }

  const path = url.pathname === '/' ? '/index.html' : url.pathname;
  const file = join(dist, normalize(path).replace(/^(\.\.[/\\])+/, ''));
  try {
    const bytes = await readFile(file);
    response.writeHead(200, { 'content-type': types[extname(file)] ?? 'application/octet-stream' });
    response.end(bytes);
  } catch {
    // The routes are client-side, so anything the file system does not hold is the app's entry point.
    try {
      const index = await readFile(join(dist, 'index.html'));
      response.writeHead(200, { 'content-type': types['.html'] });
      response.end(index);
    } catch {
      response.writeHead(500, { 'content-type': 'text/plain; charset=utf-8' });
      response.end(`nothing to serve: ${dist} has no index.html`);
    }
  }
});

server.listen(port, '127.0.0.1', () => {
  console.log(`serving ${dist} on http://127.0.0.1:${port}, /api -> ${api}`);
});
