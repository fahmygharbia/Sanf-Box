# SP-011 — the frontend inventory, before any change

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

Browser evidence: none. `docs/` holds no screenshot, and `frontend/node_modules` has no Playwright or Puppeteer, so nothing
in this repository has ever rendered the app and looked at it.

## The gap, in the order the document asks for it

1. Shells: split the single `app.ts` header into the document's three shells with their own navigation and guards, keep
   `/suppliers` and the existing `/admin/*` paths reachable by the compatibility the document requires.
2. Palette: replace the blue brand tokens with the approved green set as named semantic tokens, light and dark, and keep
   contrast corrections to accessibility only.
3. Locale: add AR/EN resources and per-locale direction, with logical CSS and direction-isolated SKU/URL/date/currency.
4. Primitives: the shared components the document lists, replacing the per-page markup in `features/`.
5. Runtime evidence: screenshots at ~390, 768 and 1440 px, both languages, each explicit theme and the system preference,
   of the surfaces the document names. Sanitized captures only: no real supplier data, and nothing labelled as mock.

## What the screenshots need that this machine does not have

Rendering the app for evidence needs two things this box lacks: a browser automation package (none installed) and a
running API, which needs a database (`src/SanfBox.Api/Program.cs` answers 503 without `ConnectionStrings:SanfBox` and the
master key). There is no database and no container runtime here, so the runtime-evidence step cannot be completed on this
machine as it stands. The options, for the owner's or main's decision rather than mine:

- render against the API in the CI Database job, which does have a database, and publish the captures as build artifacts;
- or install a browser automation package in `frontend/` and serve a sanitized, realistic fixture through the app's own
  data layer for the captures, keeping every screen's real components and styling.

Either way the captures are evidence of a rendered screen, not of a passing Angular build, which is what the document
requires. No capture exists yet and this file claims none.
