// Lints the capture tooling, and only the capture tooling.
//
// `node --check` parses a file and proves nothing about whether the names in it exist. capture.mjs has failed four times on a name or a
// method that nothing defines - publishedCode used without a declaration, a Playwright call that does not exist - and every one of them
// cost a CI cycle to discover. no-undef is the rule that would have caught all four on this box, in a second.
import js from '@eslint/js';

export default [
  js.configs.recommended,
  {
    files: ['e2e/**/*.mjs'],
    languageOptions: {
      ecmaVersion: 'latest',
      sourceType: 'module',
      globals: {
        // Node, for the scripts themselves.
        process: 'readonly',
        console: 'readonly',
        fetch: 'readonly',
        FormData: 'readonly',
        Blob: 'readonly',
        URL: 'readonly',
        Buffer: 'readonly',
        setTimeout: 'readonly',
        // The browser, for the callbacks that run inside page.evaluate.
        document: 'readonly',
        window: 'readonly',
        localStorage: 'readonly',
      },
    },
    rules: {
      'no-undef': 'error',
      'no-unused-vars': ['error', { args: 'none', caughtErrors: 'none' }],
    },
  },
];
