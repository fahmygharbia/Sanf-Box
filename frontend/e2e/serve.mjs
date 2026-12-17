#!/usr/bin/env node
// Serves the built screen and forwards the API to the running API process, so a capture sees the app as it ships
// rather than a development server. Loopback only, no cache, no dependencies beyond node itself.
//
//   node frontend/e2e/serve.mjs [--port 4300] [--api http://127.0.0.1:5210] [--root frontend/dist/web/browser]
//
// Every path that is not /api or /hubs is answered from the build, and an unknown path inside the app is answered with
// index.html because the router owns it - the same fallback a static host does for a single-page app.
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer, request } from 'node:http';
import path from 'node:path';

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const index = args.indexOf(`--${name}`);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
};

const port = Number(option('port', '4300'));
const api = new URL(option('api', 'http://127.0.0.1:5210'));
const root = path.resolve(option('root', 'frontend/dist/web/browser'));

const types = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.mjs': 'text/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.woff2': 'font/woff2',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.jpeg': 'image/jpeg',
  '.webp': 'image/webp',
  '.ico': 'image/x-icon',
};

/** The file a request names, or null when it names none - the caller then answers with the app's own index. */
const fileFor = (urlPath) => {
  const clean = path.normalize(decodeURIComponent(urlPath.split('?')[0])).replace(/^(\.\.[/\\])+/, '');
  const candidate = path.join(root, clean);
  if (!candidate.startsWith(root)) {
    return null;
  }

  if (existsSync(candidate) && statSync(candidate).isFile()) {
    return candidate;
  }

  return null;
};

const proxy = (incoming, outgoing) => {
  const target = request(
    {
      hostname: api.hostname,
      port: api.port || 80,
      path: incoming.url,
      method: incoming.method,
      headers: { ...incoming.headers, host: `${api.hostname}:${api.port || 80}` },
    },
    (answer) => {
      outgoing.writeHead(answer.statusCode ?? 502, answer.headers);
      answer.pipe(outgoing);
    },
  );

  target.on('error', (error) => {
    outgoing.writeHead(502, { 'content-type': 'application/json; charset=utf-8' });
    outgoing.end(JSON.stringify({ error: `the API did not answer: ${error.message}` }));
  });

  incoming.pipe(target);
};

createServer((incoming, outgoing) => {
  const url = incoming.url ?? '/';

  if (url.startsWith('/api') || url.startsWith('/hubs')) {
    proxy(incoming, outgoing);
    return;
  }

  const file = fileFor(url) ?? path.join(root, 'index.html');
  if (!existsSync(file)) {
    outgoing.writeHead(404, { 'content-type': 'text/plain; charset=utf-8' });
    outgoing.end(`no build at ${root}: run npm run build first`);
    return;
  }

  outgoing.writeHead(200, {
    'content-type': types[path.extname(file).toLowerCase()] ?? 'application/octet-stream',
    'cache-control': 'no-store',
  });
  createReadStream(file).pipe(outgoing);
}).listen(port, '127.0.0.1', () => {
  process.stdout.write(`screen on http://127.0.0.1:${port}, API forwarded to ${api.origin}, build at ${root}\n`);
});
