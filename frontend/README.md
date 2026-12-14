# Sanf Box screen

The browser screen for Sanf Box: type a Telegram channel, choose how many days back to read, and download
the supplier pack as a Word file and a PDF. Arabic right to left, dark and light, laid out for a phone
first.

## Run it

```
npm ci
npm run build
```

Then start the API from the repository root and open the URL it prints:

```
dotnet run --project src/SanfBox.Api --urls http://127.0.0.1:5210
```

The API serves `dist/web/browser` when it exists. If it does not, the API falls back to serving this
folder as it is, which is enough to look at the markup but not at the app.

## Work on it

Two terminals:

```
dotnet run --project src/SanfBox.Api --urls http://127.0.0.1:5210
npm start
```

`proxy.conf.json` forwards `/api` to the API on port 5210, so the dev server and the API talk to each
other without CORS.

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
