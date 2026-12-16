#!/usr/bin/env node
// Every bare import in the screen must be a dependency package.json declares. A package that is only
// present because something else pulled it in is a package that disappears the next time the tree is
// installed on another machine - which is how an import reached main with nothing to satisfy it.
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', 'frontend');
const declared = new Set(Object.keys(JSON.parse(readFileSync(join(root, 'package.json'), 'utf8')).dependencies ?? {}));

function walk(dir) {
  return readdirSync(dir).flatMap((entry) => {
    const path = join(dir, entry);
    if (statSync(path).isDirectory()) {
      return walk(path);
    }
    return /\.(ts|html)$/.test(entry) ? [path] : [];
  });
}

const pattern = /(?:from\s+|import\s*\(\s*)['"]([^'"]+)['"]/g;
const missing = new Map();
for (const file of walk(join(root, 'src'))) {
  const source = readFileSync(file, 'utf8');
  for (const match of source.matchAll(pattern)) {
    const specifier = match[1];
    if (specifier.startsWith('.') || specifier.startsWith('/')) {
      continue;
    }
    const name = specifier.startsWith('@') ? specifier.split('/').slice(0, 2).join('/') : specifier.split('/')[0];
    if (!declared.has(name)) {
      missing.set(name, file.slice(root.length + 1));
    }
  }
}

if (missing.size > 0) {
  for (const [name, file] of missing) {
    console.error(`${file}: imports ${name}, which package.json does not declare`);
  }
  process.exit(1);
}

console.log(`every import in the screen is a declared dependency (${declared.size} declared)`);
