# Runbook — configuration, backup, restore and upgrade

Written for SP-015's acceptance list. Every statement below names the file it comes from, so a person can check it rather
than trust it. Nothing in this document has been performed against a real host: no deployment, no restore, no backup. It
is the procedure, not a record of one.

## What holds state

Two things, and they must be backed up together or a restored system looks healthy and serves nothing.

| What | Where | Why it matters |
| --- | --- | --- |
| The database | `ConnectionStrings:SanfBox`, or `SANF_DB_CONNECTION` in the environment, which wins when both are set | Accounts, suppliers, the pack cache rows, provider credentials, email templates and reset tokens |
| The pack files | the `packs` folder beside the application (`PackFileStore.BesideApp`, `src/SanfBox.Infrastructure/Storage/PackFileStore.cs`) | The built Word, PDF and workbook files the downloads hand over |

The database tables the app creates, from the migration designer (`src/SanfBox.Infrastructure/Migrations/Postgres/…PackCache.Designer.cs`):
`Accounts`, `EmailProviders`, `EmailTemplates`, `PackCache`, `Packs`, `PasswordResetTokens`, `ProviderCredentials`, `Suppliers`.

Pack files are addressed by their own content hash: a file is named `<sha256>.<ext>`, written to a `.part` name and moved into
place, so a half-written file is never served, and the same bytes saved twice land on the same path. That has one consequence
worth knowing before a restore: a missing pack file is not corruption the app notices, it is a download that answers 404 for a
cached row until the pack is built again. The row survives the file, never the other way round.

Provider credentials live in `ProviderCredentials` in the database, not in the environment. A restored database therefore
carries the keys with it — which is a reason to treat a database dump as a secret, not a reason to keep a second copy of the
keys in a settings file.

## Configuration

| Setting | Read from | Default when unset | What it changes |
| --- | --- | --- | --- |
| Database | `SANF_DB_CONNECTION`, else `ConnectionStrings:SanfBox` | none: every `/api` route except `/api/health` answers 503 and says which two places to set it (`src/SanfBox.Api/Program.cs`) | Everything that reads or writes |
| Export time zone | `SANF_EXPORT_TIMEZONE` | `Africa/Cairo` | The zone every exported date is printed in, through `ExportDates` |
| Provider keys | the `ProviderCredentials` table | none: the vision path is off until a key is stored | Which reader a pack build uses |
| Vision limits | `vision.MaxCallsPerDay`, `vision.MaxConcurrentCalls` in configuration | the configured defaults | The provider budget a build may spend |

`/api/health` answers `{"status":"ok"}` with no database configured. That is deliberate — it is a liveness answer, not a
readiness one — so a deployment check that only calls `/api/health` will call a database-less instance healthy. Call
`/api/auth/me` (which needs a session) or any other `/api` route to prove the database is wired.

## Backup

1. Dump the database with the provider's own tool — `pg_dump` for PostgreSQL, `BACKUP DATABASE` for SQL Server. Both engines
   are supported and each has its own migration set (`src/SanfBox.Infrastructure/Migrations/README.md`).
2. Copy the `packs` folder. It is not inside the database and nothing regenerates it on demand.
3. Store the two together, with the same timestamp in both names. A pack file without its `PackCache` row is unreachable; a
   row without its file is a 404.

## Restore

1. Stop the application. A restore under a running instance leaves the cache pointing at files that are being replaced.
2. Restore the database dump into an empty database.
3. Restore the `packs` folder to the path the application will read — beside the executable unless it has been moved.
4. Apply migrations (`dotnet ef database update --project src/SanfBox.Infrastructure -- --provider postgres`, or
   `--provider sqlserver`). A dump from an older build is brought forward by this step, not by the application starting.
5. Start the application and check, in this order: `/api/health`, then a route that touches the database, then one download
   of a pack the cache claims to hold. The third check is the one that catches a restored database with no pack files.

## Upgrade

1. Take a backup as above. The migrations are additive where the code intends them to be, but a backup is the only undo.
2. Apply migrations for the provider in use. Fresh and upgrade paths are both part of SP-015's acceptance; the upgrade path
   is the one that runs against a database that already has rows.
3. Deploy the new build with the `packs` folder left in place. Its contents are addressed by hash, so a new build reads the
   files the old one wrote without a migration of its own.
4. Run the checks in the restore step.

## Tests against a real database

The database suite skips when no database is configured, which is what makes it green on a machine without one. Two
environment variables change that (`tests/SanfBox.Tests.Database/LiveDatabase.cs`):

- `SANF_TEST_SQLSERVER` and `SANF_TEST_POSTGRES` name the connection strings the tests use.
- `SANF_REQUIRE_LIVE_DB=1` turns a missing database from a skip into a failure, so a run that is supposed to have one cannot
  pass by skipping.

## What this runbook does not cover

Hosting, DNS, TLS, the payment destination, the refund policy and the terms are owner decisions and are recorded separately
from this repository. No step above has been executed against a real host as part of writing it.
