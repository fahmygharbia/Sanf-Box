# Sanf Box

Turns a public Telegram channel, or a shop's link, into one file of products: one row per product, with
the picture, the name, the code, the prices and how many pieces fit in a carton, exported as a designed
`.docx` and `.pdf`, Arabic right to left.

A channel is read through its public preview (`t.me/s/<handle>`), so no Telegram account and no login are
involved. A private channel has no preview: it is reported as a private channel, costs nothing, and is
never joined or retried.

## What you need

1. **.NET 10 SDK.** `global.json` pins `10.0.405` with `rollForward: latestFeature`, so any `10.0.4xx`
   SDK works and anything older fails at restore.
2. **Node 20.19+, 22.12+ or 24** for the Angular 20 screen. This is Angular's own requirement; the
   repository does not pin a Node version.
3. **SQL Server** for the web app. The API wires the SQL Server context only. The PostgreSQL context
   exists for migrations but is not wired into the API host.
4. **Tesseract** on `PATH` with the English and Arabic traineddata (`eng`, `ara`), because
   `Images:Languages` defaults to `eng+ara`. On Windows the UB Mannheim installer ships both; on
   Debian/Ubuntu, `apt install tesseract-ocr tesseract-ocr-ara`.
5. Nothing else. Vision keys are optional and only needed for the model path.

## Run the web app

Two processes on two ports. The API answers on 5210 and serves no screen of its own; the screen is the
Angular dev server on 4200, and it reaches the API through `frontend/proxy.conf.json`.

One command for both:

```
dev
```

Either half on its own:

```
dev api
dev web
```

Then open http://localhost:4200.

`dev` starts the API on http://127.0.0.1:5210 and the dev server on http://localhost:4200, tags their
output `[api]` and `[web]`, and stops both when you press Ctrl+C or close the window. `dev api` is the API
alone on 5210 and `dev web` is the dev server alone on 4200, against an API that is already running. It
runs on the `node` and `dotnet` the two halves already need, so there is nothing extra to install; on macOS
or Linux the same three are `./dev.sh both|api|web`, or `node tools/dev.mjs both|api|web`.

What it does not do: no database, no migrations, no secrets, no settings check. If a port it needs is
already busy it says which and stops, rather than starting half of it and leaving you with a page that
cannot be reached. The first run needs the screen's packages once: `cd frontend && npm ci`.

F5 in Visual Studio offers the same three. `SanfBox.Api` is `api`: the API alone, under the debugger.
`SanfBox (API + web)` is `both`: it runs this same script, so both come up, but the debugger is not attached
to the API and Stop ends the script rather than the two processes it started, so for stepping through code
run `dev api` and start the screen with `dev web` in a terminal. There is no profile for `web`, because the
screen is not a Visual Studio project: Visual Studio's startup-project choice is per user, in the `.suo`,
and not part of the repository.

In Development the API publishes its own document at http://127.0.0.1:5210/swagger: every endpoint, the
cookie that sign-in sets, and the 503 that every `/api` route answers until the three settings exist.
Outside Development that page is not there, and `/` on the API redirects to it, because the API has no
screen to serve.

`launchSettings.json` and `frontend/proxy.conf.json` name the same port, so the two meet on 5210. `--urls`
overrides the launch profile if you want another port, and then the proxy has to move with it.

For a built screen instead of the dev server, `npm run build` writes `frontend/dist/web/browser`, a plain
folder to serve from any static host with one rule: any path that is not a file answers `index.html`,
because the routes belong to the app and not to the disk.

## Before it serves anything

The API refuses every `/api` route except `/api/health` until three settings exist:
`ConnectionStrings:SanfBox`, `Security:MasterKey` and `Accounts:OwnerEmail`. Until then the screen loads
and each call answers 503 with a message naming the three. Keep the values out of the repository with
user secrets:

```
dotnet user-secrets set "ConnectionStrings:SanfBox" "Server=localhost;Database=SanfBox;User Id=sa;Password=...;TrustServerCertificate=True" --project src/SanfBox.Api
dotnet user-secrets set "Security:MasterKey" "<base64 of exactly 32 bytes>" --project src/SanfBox.Api
dotnet user-secrets set "Accounts:OwnerEmail" "you@example.com" --project src/SanfBox.Api
```

The connection string can also come from the environment variable `SANF_DB_CONNECTION`. See
`docs/secrets.md` for the rest, and `dotnet run --project src/SanfBox.Cli -- --check-secrets` to see
which settings are present.

The owner is the email in `Accounts:OwnerEmail` and nothing else: there is no first-come owner, and the
owner account cannot be demoted, stopped or deleted.

### Create the tables

The API applies pending migrations at startup when `Database:AutoMigrate` is true. With the setting
absent, the environment decides: **on in Development, off everywhere else.** So a local run in
Development creates the tables by itself, and a production run stays explicit, because two instances
starting together and migrating at the same time is a real race.

```
dotnet user-secrets set "Database:AutoMigrate" "true" --project src/SanfBox.Api   # opt in anywhere
dotnet user-secrets set "Database:AutoMigrate" "false" --project src/SanfBox.Api  # opt out
```

The host logs the pending migrations it found, applies them, and logs the version it ended on. If a
migration fails, the host does not start and the error is in the log: nothing is served against a
database that is not up to date.

When the flag is off, apply them yourself with `dotnet-ef` installed as a global tool
(`dotnet tool install --global dotnet-ef`):

```
dotnet ef database update --project src/SanfBox.Infrastructure --context SqlServerSanfBoxDbContext
```

Without either, the tables do not exist and the first database call fails at runtime.

## Run the command line

A separate host for the same work, with no database and no web screen involved:

```
dotnet run --project src/SanfBox.Cli -- --channel kidsworldstore --out ./out --days 365
```

`--channel` takes what a person types: `kidsworldstore`, `@kidsworldstore`, `t.me/kidsworldstore` or
`https://t.me/s/kidsworldstore`. `--store https://shop.example` reads a shop instead. `--days` is the
history window (365 by default) and `--max-posts` caps the posts read. The command writes
`out/pack.docx` and `out/pack.pdf` and prints one summary line.

Reading pictures is the slow part: about one second per picture, so a year of a busy channel is a
several-minute run.

## What it produces

A cover page with the supplier's name and contacts taken from the channel bio, then one table row per
product: picture, name, code, category, unit price, carton price, pieces per carton, availability,
source link and a status.

The same eleven columns are used for every source, and a field a platform does not publish is printed
as `—`, never as zero. Every row links to its own post, and the picture links there too.

Three rules the file is built on, each of them measured on real channels rather than assumed:

- **A price only ever comes from the post's text.** A number printed on a product picture was never
  once the price in 44 checked posts; it is a carton count when the words beside it say so, and it is
  left for a person otherwise.
- **Names read off a picture are accepted only if they look like product text.** OCR noise is dropped,
  the row keeps its picture and the status says `يحتاج مراجعة`.
- **Duplicates are collapsed by the picture itself**, byte-identical first, then by a 64-bit perceptual
  hash, so a product reposted 98 times is one row.

## The screen

Arabic right to left, dark and light, laid out for a phone first. It covers the extraction itself, the
suppliers list with a download action per supplier, and an admin area for provider keys, the allowed
accounts with their trial counter, the system email and the reset-email template. Every admin endpoint
refuses a non-admin account server-side; hiding a link is never the control.

A try is spent only when a file actually comes out with products in it. A private channel, a channel
with no posts in the window, a shop that answered with nothing usable and a provider failure all cost
nothing.

## What it does not do yet

- Telegram channels must be public. A private channel is reported and costs nothing; nothing joins one.
- Salla is planned, not built. Shopify, WooCommerce, Zid, EasyOrders and a custom adapter are built.
- A channel publishes no stock and no category, so those columns print `—` for channel rows.
- WhatsApp is shown only where the channel's own bio says WhatsApp; otherwise the number is a plain
  phone link.

## Tests

```bash
dotnet test SanfBox.slnx
```

205 tests across six projects: the text parser, the duplicate clusterer, contact extraction, the channel
handle rules, the Telegram page parser against a page captured from the live channel, the
picture-name plausibility rule, both writers (a `.docx` Word can open and a `.pdf` with the Arabic font
embedded), the accounts and password rules, the trial counter, the refusal body the screen depends on,
and the layering of the assemblies.

CI runs on every push to `main` and on every pull request: format, build with warnings as errors, the
test suite with a floor on how many tests ran, a vulnerable-package check, gitleaks, trivy at HIGH and
CRITICAL, and CodeQL.
