# Runbook — configuration, backup, restore and upgrade

Written for SP-015's acceptance list. Every statement below names the file it comes from, so a person can check it rather
than trust it. Nothing in this document has been performed against a real host: no deployment, no restore, no backup. It
is the procedure, not a record of one.

## What holds state

Two things, and they must be backed up together or a restored system looks healthy and serves nothing.

| What | Where | Why it matters |
| --- | --- | --- |
| The database | `ConnectionStrings:SanfBox`, or `SANF_DB_CONNECTION` in the environment, which wins when both are set | Everything the migrations create, which is most of what the product knows: accounts, suppliers and their sources and contacts, offers and their revisions, the catalogue, jobs, the content cache, provider usage and credentials, drafts, publications, orders and the files buyers were delivered |
| The pack files | the `packs` folder beside the application (`PackFileStore.BesideApp`, `src/SanfBox.Infrastructure/Storage/PackFileStore.cs`) | The built Word, PDF and workbook files the downloads hand over |

The tables the app creates are the migrations, not a list copied into this file: thirty of them in
`src/SanfBox.Infrastructure/Migrations/SqlServer` and the same set in `…/Postgres`, each with its designer beside it. A list written
here went stale once already - it named eight tables and the schema had grown to suppliers, sources, contacts, offers and their
revisions, catalogue products and variants, jobs, import runs, the content cache, provider usage and calls, operator actions,
package drafts, publications, orders and account usage. When in doubt, read the migrations directory; it cannot disagree with the
schema.

Pack files are addressed by their own content hash: a file is named `<sha256>.<ext>`, written to a `.part` name and moved into
place, so a half-written file is never served, and the same bytes saved twice land on the same path. That has one consequence
worth knowing before a restore: a missing pack file is not corruption the app notices, it is a download that answers 404 for a
cached row until the pack is built again. The row survives the file, never the other way round.

Provider credentials live in `ProviderCredentials` in the database, not in the environment, and the file a buyer is delivered is
kept with the order rather than rebuilt on demand. A restored database therefore carries the provider keys and every delivered
buyer document with it — which is a reason to treat a database dump as a secret, not a reason to keep a second copy of the keys in
a settings file.

The master key is the exception in the other direction: it is never in the database. A dump restored onto a host with a different
`Security:MasterKey` starts, serves, and fails to read any stored provider credential. Keep the key with the deployment's other
secrets, not with the dump.

## Which engine the API runs on

SQL Server, and only SQL Server. The host registers one context and one provider - `AddDbContextFactory<SqlServerSanfBoxDbContext>(options =>
options.UseSqlServer(connectionString))` in `src/SanfBox.Api/Program.cs` - so a deployment's connection string has to point at SQL Server,
and pointing `SANF_DB_CONNECTION` at a PostgreSQL database does not make the API run on it.

PostgreSQL exists in the repository and is not wired to the host: `PostgresSanfBoxDbContext`, its own migrations under
`src/SanfBox.Infrastructure/Migrations/Postgres`, its own design-time factory, and database tests that run against it in CI. That is a
working path for the migration tools and for the tests, and it is not a supported runtime. An earlier version of this file said "both
engines are supported" without that distinction, which reads as a promise the host does not keep.

## Configuration

| Setting | Read from | Default when unset | What it changes |
| --- | --- | --- | --- |
| Database | `SANF_DB_CONNECTION`, else `ConnectionStrings:SanfBox` | none. Two different states, and the second is the one that misleads: while the three required settings are missing, the middleware answers 503 on every `/api` route except the health ones, naming all three; once they are set but the database does not answer, `/api/health` is the only route that says so - other routes fail on their own terms, and an authorization-protected route answers 401 before it touches the database, so a 401 is not evidence that the database is fine | Everything that reads or writes |
| Export time zone | `SANF_EXPORT_TIMEZONE` | `Africa/Cairo` | The zone every exported date is printed in, through `ExportDates` |
| Master key | `Security:MasterKey` | none: readiness fails without it | Encrypts provider credentials at rest. It is not in the database, so a restore without it leaves the stored keys unreadable and they have to be entered again |
| Owner account | `Accounts:OwnerEmail` | none: readiness fails without it | The one address that signs in as the owner. There is no first-come owner, and the owner cannot be demoted, stopped or deleted |
| Migrations at startup | `Database:AutoMigrate` | on in Development, off everywhere else | Set `true` to apply pending migrations when the API starts, or `false` and run `dotnet ef database update` yourself. Production stays explicit because two instances migrating together is a real race |
| Password-reset link | `Accounts:ResetLinkBase` | `http://localhost:4200/reset` | The address the reset email links to. It is the screen's address, not the API's, because the API has no reset page |
| Imported files | `Importing:Files:Root` | an `imports` folder beside the program | Where an uploaded file is kept between preview and commit |
| PDF reader | `Importing:PdfWorker:AssemblyPath` | the API's own assembly beside the running program (`SanfBox.Api.dll`) | Which program reads a PDF's text, in a child process rather than in the API. If the setting names a file that is not there, or neither candidate sits beside the program, a PDF import is refused with `pdf-worker-missing` and asks for XLSX or CSV - it does not fall back to reading the PDF in-process |
| Upload ceiling | `Importing:MaxUploadBytes` | the configured default | The largest file an import accepts |
| Per-account ceilings | `Quotas:Sources`, `Quotas:Rows`, `Quotas:Images`, `Quotas:ExportsPerHour`, `Quotas:ParallelBuilds` | finite defaults, never unlimited | Each is clamped to a range rather than accepted as given, so an absent value means the default and an absurd one means the nearest end |
| Provider keys | the `ProviderCredentials` table | none: the vision path is off until a key is stored | Which reader a pack build uses |
| Vision limits | `vision.MaxCallsPerDay`, `vision.MaxConcurrentCalls` in configuration | 200 calls a day, 2 at once | The provider budget a build may spend |
| Buyer page settings | `Pilot:MoneyDestination`, `Pilot:SupportAddress` | none | A buyer's link is not issued while either is unset: the route refuses with a conflict naming the missing setting rather than showing a placeholder a buyer might act on. Set both before the first link |
| Fixture seeding | `Pilot:FixtureSeeding` | off | Opens a route that can backdate an order's payment, for the capture environment only. It must stay unset on any host a buyer can reach, and the route answers 404 - not 403 - when it is off, so it does not announce itself |

Both import keys are optional and neither has to be set on a normal host: an unset `Importing:Files:Root` keeps uploads in
`imports` beside the program, and an unset `Importing:PdfWorker:AssemblyPath` looks for the API's own assembly in that same
folder. Set them when the working folder has to live on another volume, or when the PDF reader is a separately built
assembly; leave them out and the defaults above apply.

Two health routes, and they answer different questions (`src/SanfBox.Api/Program.cs`, `src/SanfBox.Api/Readiness.cs`):

- `/api/health/live` answers `{"status":"ok"}` whenever the process is up. It checks nothing else, so it is the route for a
  supervisor deciding whether to restart, and it is useless as a deployment check.
- `/api/health` is readiness. It answers 200 only when all three of these hold: the settings are configured
  (`ConnectionStrings:SanfBox`, `Security:MasterKey` and `Accounts:OwnerEmail`), the database answers, and the pack folder can be
  written. When one is missing it answers 503 and names every missing part in order, so one restart fixes all of them rather than
  one per attempt.

An earlier version of this file said `/api/health` was a liveness answer that called a database-less instance healthy. That was
true of an older build and is wrong now: the readiness route is the one a deployment checks, and a 503 from it names the reason.

## Backup

1. Dump the database with the engine's own tool: `BACKUP DATABASE` for SQL Server, which is what the API runs on, or `pg_dump` for a
   PostgreSQL database you are working with through the migration tools or the tests. Each engine has its own migration set
   (`src/SanfBox.Infrastructure/Migrations/README.md`).
2. Copy the `packs` folder. It is not inside the database and nothing regenerates it on demand.
3. Store the two together, with the same timestamp in both names. A pack file without its `PackCache` row is unreachable; a
   row without its file is a 404.

## Restore

1. Stop the application. A restore under a running instance leaves the cache pointing at files that are being replaced.
2. Restore the database dump into an empty database.
3. Restore the `packs` folder to the path the application will read — beside the executable unless it has been moved.
4. Apply migrations, naming the context:

   ```
   dotnet ef database update --project src/SanfBox.Infrastructure --context SqlServerSanfBoxDbContext
   dotnet ef database update --project src/SanfBox.Infrastructure --context PostgresSanfBoxDbContext
   ```

   The context is what selects the engine: the project holds two design-time factories, so a command without `--context` either
   refuses or picks one. The `-- --provider postgres` form this file used to print is not a selector - the factories ignore their
   arguments - and the connection string comes from `SANF_DB_CONNECTION` or the API's own configuration, so the environment has to
   point at the database being migrated. A dump from an older build is brought forward by this step, not by the application
   starting.
5. Start the application and check, in this order: `/api/health`, then a route that touches the database, then one download
   of a pack the cache claims to hold. The third check is the one that catches a restored database with no pack files.

## Upgrade

1. Take a backup as above. Every migration carries a `Down` method, so `dotnet ef database update <the-previous-migration>` can step back one - but stepping a schema back on a database with rows in it is a change nobody has run here, and the backup is the undo that does not depend on a migration being reversible in practice.
2. Apply migrations, naming the context as the restore step does. Fresh and upgrade paths are both part of SP-015's acceptance; the upgrade path
   is the one that runs against a database that already has rows.
3. Deploy the new build with the `packs` folder left in place. Its contents are addressed by hash, so a new build reads the
   files the old one wrote without a migration of its own.
4. Run the checks in the restore step.

## After a deploy: the journey, not a route

A health check proves the process can reach its dependencies. It does not prove a merchant can buy anything. The two browser walks
are the check that does, and they run against any address rather than only in CI
(`tools/e2e/directory-walk.mjs`, `tools/e2e/order-walk.mjs`):

```
SANF_API=https://api.example SANF_APP=https://app.example \
SANF_OWNER_EMAIL=... SANF_OWNER_PASSWORD=... \
SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=puppeteer-core \
  node tools/e2e/directory-walk.mjs

SANF_API=https://api.example SANF_APP=https://app.example \
SANF_OWNER_EMAIL=... SANF_OWNER_PASSWORD=... \
SANF_CHROME=/usr/bin/google-chrome SANF_PUPPETEER=puppeteer-core \
  node tools/e2e/order-walk.mjs
```

The first creates a supplier and its source and checks the directory screen shows them. The second imports one product, publishes a
package with an approved price, opens the link with its code, places and confirms an order, delivers the file, spends the download
and checks the second attempt is refused. Both leave rows behind - a supplier, an import, a draft, a publication, an order - so run
them against a host you are willing to have test data on, and note that the order walk needs `Pilot:MoneyDestination` and
`Pilot:SupportAddress` set or it stops at the grant with the API's own sentence saying so.

`evidence/SP-015-walks.md` says what each asserts and what neither covers.

## Tests against a real database

The database suite skips when no database is configured, which is what makes it green on a machine without one. Two
environment variables change that (`tests/SanfBox.Tests.Database/LiveDatabase.cs`):

- `SANF_TEST_SQLSERVER` and `SANF_TEST_POSTGRES` name the connection strings the tests use.
- `SANF_REQUIRE_LIVE_DB=1` turns a missing database from a skip into a failure, so a run that is supposed to have one cannot
  pass by skipping.

## What this runbook does not cover

Hosting, DNS, TLS, the payment destination, the refund policy and the terms are owner decisions and are recorded separately
from this repository. No step above has been executed against a real host as part of writing it, and this repository contains no
pipeline that would deploy one: the CI jobs build, test and walk the branch, and stop there.

What has been executed, and where: the migrations apply against a real SQL Server on every CI run, the API starts against a fresh
database and answers its readiness check, and both walks pass in the same job (`evidence/SP-015-walks.md`, run 50307649319). What
has not: a backup, a restore, an upgrade of a database with rows in it under load, and any of it on a host with a name.
