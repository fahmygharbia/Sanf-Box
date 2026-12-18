#!/usr/bin/env node
// Every bare import in the screen must be a dependency package.json declares. A package that is only
// present because something else pulled it in is a package that disappears the next time the tree is
// installed on another machine - which is how an import reached main with nothing to satisfy it.
//
// The first version matched `from '...'` anywhere in a file's text, so a JSDoc line that said the queue keeps
// "not decided" from "decided no" was read as an import of a package called `decided no`. It failed on prose,
// which teaches people to reword comments instead of declaring dependencies. This version reads real import
// declarations only: comments are stripped first, and the match is anchored to the start of a statement.
//
//   node tools/check-frontend-imports.mjs
//
// It checks itself before it checks the tree: a deliberately undeclared import must be reported, and prose that
// looks like one must not. Both run on every invocation, so a rule that stops catching real imports fails here
// rather than after somebody's import reaches main.
import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = join(dirname(fileURLToPath(import.meta.url)), '..', 'frontend');
const declared = new Set(Object.keys(JSON.parse(readFileSync(join(root, 'package.json'), 'utf8')).dependencies ?? {}));

/**
 * The source with its comments removed and its string literals kept. Written as a small scanner rather than a
 * regex because a comment is only a comment outside a string: `'https://shop.example'` carries two slashes that
 * must not start one, and a template literal carries the same.
 */
function stripComments(source) {
  let out = '';
  let index = 0;

  while (index < source.length) {
    const character = source[index];
    const next = source[index + 1];

    if (character === '/' && next === '/') {
      while (index < source.length && source[index] !== '\n') {
        index++;
      }
      continue;
    }

    if (character === '/' && next === '*') {
      index += 2;
      while (index < source.length && !(source[index] === '*' && source[index + 1] === '/')) {
        index++;
      }
      index += 2;
      continue;
    }

    if (character === "'" || character === '"' || character === '`') {
      const quote = character;
      out += character;
      index++;
      while (index < source.length) {
        out += source[index];
        if (source[index] === '\\') {
          index++;
          out += source[index] ?? '';
          index++;
          continue;
        }
        if (source[index] === quote) {
          index++;
          break;
        }
        index++;
      }
      continue;
    }

    out += character;
    index++;
  }

  return out;
}

/**
 * The module specifiers a file actually imports: `import ... from 'x'` and `export ... from 'x'` at the start of a
 * statement, plus a dynamic `import('x')` anywhere. A bare `from 'x'` inside a sentence is not one of them.
 */
const statementImport = /^[ \t]*(?:import|export)\b[^;'"`]*?\bfrom\s*['"]([^'"]+)['"]/gm;
const sideEffectImport = /^[ \t]*import\s*['"]([^'"]+)['"]/gm;
const dynamicImport = /\bimport\s*\(\s*['"]([^'"]+)['"]\s*\)/g;

function specifiersOf(source) {
  const text = stripComments(source);
  const found = [];

  for (const pattern of [statementImport, sideEffectImport, dynamicImport]) {
    pattern.lastIndex = 0;
    for (const match of text.matchAll(pattern)) {
      found.push(match[1]);
    }
  }

  return found;
}

/** The package a specifier belongs to: `@scope/name/deep` is `@scope/name`, `name/deep` is `name`. */
function packageOf(specifier) {
  if (specifier.startsWith('.') || specifier.startsWith('/')) {
    return null;
  }

  return specifier.startsWith('@') ? specifier.split('/').slice(0, 2).join('/') : specifier.split('/')[0];
}

/** What is wrong with one file's imports: the bare specifiers its package.json does not declare. */
function undeclaredIn(source) {
  const missing = new Set();

  for (const specifier of specifiersOf(source)) {
    const name = packageOf(specifier);
    if (name !== null && !declared.has(name)) {
      missing.add(name);
    }
  }

  return [...missing];
}

function walk(dir) {
  return readdirSync(dir).flatMap((entry) => {
    const path = join(dir, entry);
    if (statSync(path).isDirectory()) {
      return walk(path);
    }
    return /\.(ts|html)$/.test(entry) ? [path] : [];
  });
}

// The two cases this check exists for, run before the tree: one that must be caught, one that must not.
const selfTest = [
  {
    name: 'an undeclared import is reported',
    source: "import { chromium } from 'playwright-core';\nexport const x = 1;\n",
    expected: ['playwright-core'],
  },
  {
    name: 'prose that reads like an import is not an import',
    source: '/**\n * The queue keeps "not decided" from "decided no".\n * A comment: import { nope } from "not-a-package";\n */\nexport const x = 1;\n',
    expected: [],
  },
  {
    name: 'a real import after a comment is still caught',
    source: '// a note\nimport x from "left-pad";\n',
    expected: ['left-pad'],
  },
  {
    name: 'a relative import is not a package',
    source: "import { ApiError } from '../../core/models';\nimport './local.css';\n",
    expected: [],
  },
];

let selfTestFailed = false;
for (const test of selfTest) {
  const actual = undeclaredIn(test.source);
  const same = actual.length === test.expected.length && actual.every((name, index) => name === test.expected[index]);
  if (!same) {
    selfTestFailed = true;
    console.error(`the check's own case failed: ${test.name} - expected [${test.expected.join(', ')}], got [${actual.join(', ')}]`);
  }
}

if (selfTestFailed) {
  console.error('the import check is not working, so its answer about the tree would mean nothing');
  process.exit(1);
}

const missing = new Map();
for (const file of walk(join(root, 'src'))) {
  for (const name of undeclaredIn(readFileSync(file, 'utf8'))) {
    missing.set(name, file.slice(root.length + 1));
  }
}

if (missing.size > 0) {
  for (const [name, file] of missing) {
    console.error(`${file}: imports ${name}, which package.json does not declare`);
  }
  process.exit(1);
}

console.log(`every import in the screen is a declared dependency (${declared.size} declared), and the check's own cases pass`);
