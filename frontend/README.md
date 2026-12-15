# Sanf Box screen

The browser screen for Sanf Box: type a Telegram channel, choose how many days back to read, and download
the supplier pack as a Word file and a PDF. Arabic right to left, dark and light, laid out for a phone
first.

## Run it

The screen is its own process; the API is a separate one on 5210. From the repository root, `dev` starts
both, and `dev web` starts this half alone against an API that is already running:

```
npm ci
npm start
```

Then open http://localhost:4200. `proxy.conf.json` forwards `/api` to the API on port 5210, so the two
talk to each other without CORS.

`npm run build` writes `dist/web/browser`. That folder is the whole screen and can be served from any
static host, with one rule: every path that is not a file answers `index.html`, because the routes
(`/login`, `/forgot`, `/reset?token=...`) belong to the app and not to the disk. `ng serve` already does
this for you; the API does not serve the screen at all.

A link can carry the request: `/?channel=kidsworldstore&days=30&pictures=0` builds that pack on arrival.

## How it is organised

```
src/app/
  core/            the API client, the models, config, the theme and the display helpers
  features/pack/   the pack screen: the component and its template
  app.ts           the shell: brand bar and the theme switch
  app.config.ts    providers
  app.routes.ts    routes
src/assets/fonts/  Noto Naskh Arabic (body) and Noto Sans Arabic (headings and numbers), self-hosted woff2
```

One concern per file: nothing but `core/api.ts` talks to the API, and the screen component holds only the
state it shows.

## Checks

```
npm run build      # production build, must be clean
```
