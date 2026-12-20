# SP-011 — the frontend inventory, before any change

Status: PARTIAL. This file is the evidence for the row; what it waits on is at the end of it.

The gate in `docs/commercial/UX-EXPERIENCE.md` ("Implementation and review gates") asks for the existing routes and
layout components to be inventoried and preserved before any SP-011 UI change. This file is that inventory, measured from
the branch, plus the gap against the binding documents. The documents themselves - `START-HERE.md`,
`UX-EXPERIENCE.md`, `UI-REFERENCE-v3.html` - are the requirements; nothing here restates their content, and where this
file names a token value or a route family it is pointing at the document that owns it.

## What exists now

Frontend: one Angular application, `frontend/`, Angular 20.3, standalone components, no UI library. Eleven routes, all
declared in `frontend/src/app/app.routes.ts`:

| Route | Guard | Component |
| --- | --- | --- |
| `/login` | none | `features/login/login-page` |
| `/` | `signedIn` | `features/pack/pack-page` |
| `/forgot`, `/reset` | none | `features/reset/*` |
| `/suppliers` | `signedIn` | `features/suppliers/suppliers-page` |
| `/admin` | `signedIn, adminOnly` | `features/admin/admin-page` |
| `/admin/suppliers`, `/admin/directory`, `/admin/access`, `/admin/email`, `/admin/email/template` | `signedIn, adminOnly` | `features/admin/*` |
| `**` | - | redirect to `/` |

One shell: `frontend/src/app/app.ts` holds the header, the navigation links, the active-route logic and the outlet, and
its own comment at line 109 states the rule the document replaces ("One bar on every screen, whatever the route"). There is
no Public shell and no separate Trader shell; the routes the document assigns to those surfaces do not exist yet.

Backend: 67 route registrations in `src/SanfBox.Api/Program.cs` (`grep -cE "app\.Map(Get|Post|Put|Delete|Patch)"`), every
one of them to keep working through the migration. SP-011 adds no API route and changes none.

Palette: named CSS custom properties in `frontend/src/styles.css` (lines 6-25), two blocks, light and dark. The brand token
is `#0f4c81` light and `#4f9bd6` dark; the document's palette is the approved green set, so the tokens are the wrong
identity rather than the wrong shade, and the semantic token names the document asks for are not all present.

Locale: `frontend/package.json` lists no localisation package (`@angular/localize` and every i18n library are absent), there
are no locale resource files under `frontend/src`, and `frontend/src/index.html` hard-codes `<html lang="ar" dir="rtl">`.
Arabic is the only language, and direction is fixed in the document shell rather than chosen per locale. English and
LTR/LTR switching do not exist.

Assets: `frontend/src/assets/fonts/` holds the Cairo woff2 faces and `fonts.css`. No brand mark beyond the `SB` glyph in the
header template, no product imagery, no reference-aligned asset set.

Browser evidence: none. `docs/` holds no screenshot, and `frontend/package.json` lists no browser automation package in its
dependencies or scripts, so nothing in this repository has ever rendered the app and looked at it.

## The gap, in the order the document asks for it

1. Shells: split the single `app.ts` header into the document's three shells with their own navigation and guards, keep
   `/suppliers` and the existing `/admin/*` paths reachable by the compatibility the document requires.
2. Palette: replace the blue brand tokens with the approved green set as named semantic tokens, light and dark, and keep
   contrast corrections to accessibility only.
3. Locale: add AR/EN resources and per-locale direction, with logical CSS and direction-isolated SKU/URL/date/currency.
4. Primitives: the shared components the document lists, replacing the per-page markup in `features/`.
5. Runtime evidence: screenshots at ~390, 768 and 1440 px, both languages, each explicit theme and the system preference,
   of the surfaces the document names. Sanitized captures only: no real supplier data, and nothing labelled as mock.

## Where the captures will come from: a CI job, against a real database

Decided by main, not by me: the captures are produced in CI, in a job that has the database, and kept as workflow run
artifacts. Never committed to the repository, sanitized seed data only - no real supplier handle, product, price or image.

What the workflow already has, and what it needs:

- Runners: `ubuntu-latest` for every job in `.github/workflows/ci.yml`, so a headless Chromium is available once Playwright
  installs it with its system dependencies (`npx playwright install --with-deps chromium`). Nothing in this repository needs
  a desktop or a display.
- Database: the `database` job already runs a SQL Server 2022 service (`.github/workflows/ci.yml:113-115`) and a PostgreSQL
  16 service, and passes their connection strings as `SANF_TEST_SQLSERVER` / `SANF_TEST_POSTGRES`. A capture job reuses that
  service definition, applies the migrations and starts the API against it with `Database:AutoMigrate` or an explicit
  `dotnet ef database update`.
- Two servers, not one: the API does not serve the screen - `Program.cs` maps `/` to a redirect to `/swagger` and registers no
  static files or fallback - so the job runs the API on 127.0.0.1:5210 and the frontend dev server on 4200, which proxies
  `/api` and `/hubs` to 5210 (`frontend/proxy.conf.json`). Both are loopback inside the runner.
- Sanitized seed: the job creates the owner account the API expects (`Accounts:OwnerEmail`, `Security:MasterKey`) and posts
  its own supplier and offers through the API, so the screens render data the repository invented and labelled as its own,
  never a real supplier's.

Two things to settle before the job is written, because they change what the captures prove:

1. A development build served by the dev server is not the built application. The document asks for evidence of the app as it
   ships, so the stronger form is `npm run build` and a static server for `dist/web/browser` with the same `/api` proxy, and
   the capture job should do that rather than `ng serve`.
2. Today the application has one language, hard-coded Arabic with `dir="rtl"`, and one shell. A capture run added now would
   record that, which is honest but is not the AR/EN x three-widths x themes grid the document requires. The grid is only
   completable as the SP-011 work itself lands, so the job should capture whatever surfaces exist at each commit and the
   evidence file should say which grid cells are still empty.

No capture exists yet and this file claims none.

## The capture job, as written

`.github/workflows/screens.yml` runs on `ubuntu-latest` with the SQL Server 2022 service the Database job uses, and it is
not part of the required checks: a new job should not be able to block the gate while it is still proving it can run. Its
steps are the ones this file argued for: build the API, start it against the service and wait until a route that needs the
database answers rather than until health does (health answers without a database), build the screen with `npm run build`,
serve `dist/web/browser` through `frontend/e2e/serve.mjs` with `/api` and `/hubs` forwarded to 5210, seed invented data
through the API with `frontend/e2e/seed.mjs`, install Playwright beside the capture script rather than in the app's package,
and upload `screens/` plus the two server logs as artifacts. Nothing is committed from it.

What is proven and what is not: `serve.mjs` was run here against the existing build and answered `/` and a deep link with
the app and forwarded `/api` to the API (502 with the reason when none was running). The three scripts parse. The job
itself has never run, so no capture exists, and the two things it can still fail on are named rather than assumed: whether
the seeded supplier address is accepted by `StoreAddress`, and whether the API's own migration at startup finishes before
the wait gives up. Both fail loudly in the job's log.

## What the first capture run proved, and what it changed

The Screens job's first run produced 42 captures - seven routes at 390, 768 and 1440 px in light and dark, Arabic only; the pass has grown since and photographs thirty entries, one hundred and eighty pictures - and
three of its findings are now fixed on the branch, not described:

- The light and dark halves were pixel-identical. `ThemeService` reads `localStorage['sanfbox-theme']` and defaults to dark,
  and the capture only set Playwright's `colorScheme`, so both passes were the app's dark default. The capture now seeds the
  stored preference before the app boots, and it hashes every file and fails if a light/dark pair is identical - a job that
  can quietly produce one theme twice will do it again.
- At 390 px the admin directory rendered an empty screen: `styles.css` hid `.table-wrap` below 900 px with no alternative,
  and that page is a table and nothing else. The rule now leaves the wrapper scrollable instead of hiding it, which covers
  all five places that use it. A card layout per table is SP-011's responsive work; this change only stops the screen from
  being blank.
- The customer's extract screen carried a paragraph about Tesseract and the UB Mannheim installer, plus a settings key. That
  is implementation text on a customer screen; it now says in one plain sentence that the local reader is unavailable on
  this machine and points to the cloud reader or an admin.

## What this row is waiting on

One answer, and it is the owner's: are the three shells, AR/EN with per-locale direction, and the shared primitives part of the
pilot or deliberately after it? The shells already exist, so the decision is about the other two and about the phone-width table layout
that follows from them. Nothing else in this row is open.

## What is in both languages now

The shell is bilingual and the screens are not yet. `LanguageService` holds `ar` or `en`, keeps the choice per browser, and sets
the document's own `lang` and `dir` - so one flip turns the whole page rather than one component: the direction, the browser's
own controls and the text flow all follow. The shared header carries the switch, naming the language it goes to, and its tag,
theme labels and sign-out read from the catalogue. Navigation is keyed rather than literal (`labelKey`), so a trader's or an
admin's list reads in whichever language is in use without a second list to keep in step.

Verified in the browser at 390 and 1440 by pressing the switch and reading the document: `lang` went ar to en, `dir` went rtl to
ltr, `body` direction followed, and the navigation read "Extract products / Results / Suppliers" with the tag in English. Both
pictures are in the batch that carries this change.

What that does not mean: every screen still carries its own Arabic strings, so switching to English gives an English shell around
an Arabic screen - and an Arabic paragraph inside a left-to-right page, which reads worse than either language alone until the
screen is translated. Screens move one at a time, each photographed in both languages at 390 and 1440 before it is called done.
Until then this milestone is PARTIAL, and the list below is the honest state rather than a percentage.

## The trader's workspace moved under /app

The public surface owns the root now, and the trader's three screens sit under `/app`. An address somebody bookmarked keeps
working through a full-match redirect, which the router answers before it chooses a shell:

| Old path | Where it lands now |
| --- | --- |
| `/` | `/app` |
| `/results` | `/app/results` |
| `/suppliers` | `/app/suppliers` |

Verified in the browser: each of the three old paths arrived at the path in the right-hand column. The language choice survives
a reload and a direct visit to an `/app` path - after switching to English, reloading `/app` kept `lang="en"` and `dir="ltr"`,
and a direct visit to `/app/results` in the same browser kept both, with the navigation reading in English.

The shell-coverage guard had a rule that the first shell claiming the empty path must have a screen for it. With the index
answered by a redirect, that rule was stated for the redirect instead of being dropped: the guard now requires the index
redirect to be a full match, to name a shell, and to name a path some screen answers. It failed on its first run because the
check looked for a screen whose own path was empty, and a screen's path here is the full one - which is the guard catching its
own mistake rather than a defect in the routes.

## The extract screen, in both languages

`/app` is the first screen fully in both languages. Its copy lives in the catalogue under `pack.*`, the component's own
sentences - the period estimate, the progress line, the provider notes, the refusals - go through the same lookup with their
numbers as placeholders, and the screen reads its digits from the interface language.

Verified in the browser at 390 and 1440, in both languages, by reading the document and the page: in Arabic `lang="ar"`,
`dir="rtl"`, the heading reads استخراج المنتجات; in English `lang="en"`, `dir="ltr"`, the heading reads "Extract products" and
the labels read "Channel name or store link", "Days", "Read the pictures (slower, but it takes names and codes from them)". The
only Arabic left on the page in English is the language switch, which names the language it will go to.

**Engineering decision: digits follow the interface language; identifiers do not.** A number a person reads - a count, a price,
a page number - prints Arabic-Indic digits in Arabic and Western digits in English, because the digits are part of the language
and an English screen printing ٤٢ would look wrong. A SKU, a version, an order reference and a source handle are strings, not
numbers, and stay Latin in both languages: they are names, and a name that changes shape with the interface is a different name.
`LanguageService.number` is the one place that rule lives, and the existing `arabicDigits` helper is now the Arabic branch of it
for the screens that have not moved yet.
