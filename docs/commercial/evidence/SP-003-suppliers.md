# SP-003 — Supplier and source management

Recorded 2026-12-16 on branch `execution/commercial-launch`. State: PARTIAL. The persistence acceptance needs a
running SQL Server, which this machine does not have; it is recorded as BLOCKED with the command, not passed.

## What exists now

**One supplier, many sources.** A supplier owns any number of typed sources: a Telegram channel, a website, a
file the supplier sent, or a record an operator typed. A supplier with no online source at all is allowed,
which is the plan's manual vendor.

**A source is proposed, qualified, denied or paused.** Only a qualified source may be read, and a proposed one
only by the account that proposed it. Denied and paused sources are never read.

**Hiding is a real control.** A hidden supplier has no readable sources at all - the rule lives on the domain
object, so a build, the API and the screen all get the same answer. Hiding is not deletion.

**One address is one source.** Identity keys collapse the six ways a channel gets typed (`@x`, `x`, `t.me/x`,
`t.me/s/x`, a link to a post, any capitalisation) and the four ways a website does (`https://www.x.com/p?q`,
`http://x.com`, `x.com`, `WWW.X.COM`) into one key, and the table has a unique index on it. The directory
cannot list one shop twice because it was typed twice.

**Storage, added beside what exists.** Two additive tables - `SupplierProfiles` (visibility, category,
geography, who last changed it) and `SupplierSources` (kind, value, identity key, status, proposer, qualified
time). The existing `Suppliers` table is untouched, so the suppliers he already has keep working. Migrations
for both engines: `SupplierDirectory`.

**The store and the API.** `EfSupplierDirectory` loads and saves, and every decision stays in the domain object.
Admin routes: `GET /api/directory` (all or visible only), `POST /api/directory/{id}/sources` (add or propose,
deduplicated by identity key), `POST /api/directory/{id}/source-status` (qualify, deny, pause),
`POST /api/directory/{id}/visibility` (hide, show). All four are `Admin` only and all four refuse a source that
is not that supplier's.

## Verified by running

| Check | Result |
|---|---|
| Solution build | 0 errors |
| Full test suite | 302 tests, 0 failed |
| Identity rules | six channel spellings and four website spellings each collapse to one key; an empty value has no key |
| Read rules | qualified readable by anyone, proposed only by its proposer, denied and paused never, hidden supplier none |
| Manual vendor | allowed, and a hidden one still takes no part in a build |
| Migrations | `SupplierDirectory` generated for SQL Server and PostgreSQL |

## BLOCKED

Everything that needs the database: that the two tables actually create, that the unique identity index holds
under a real insert, that a duplicate source is answered rather than duplicated, that hiding removes a supplier
from a list and from a build, and that the four routes answer as described over HTTP. The command is the same
one recorded in the SP-001 evidence file:

```bash
docker run --rm -d --name sanf-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<local-password>' \
  -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
export SANF_DB_CONNECTION='Server=localhost,1433;Database=SanfBox;User Id=sa;Password=<local-password>;TrustServerCertificate=True'
dotnet ef database update --project src/SanfBox.Infrastructure --context SqlServerSanfBoxDbContext
dotnet run --project src/SanfBox.Api
```

## Not done in this milestone

- The admin screen for sources and visibility. The API and the rules are in place; the surface is not.
- The pack flow still reads suppliers through the existing `ISupplierStore`. Switching it to the directory -
  so a hidden supplier or a denied source cannot be built - is the next step, and it is the one that turns
  these rules into behaviour a merchant can see.

## State

- SP-003: PARTIAL. Domain rules, storage, migrations, store and admin API implemented; screen surface, the pack
  flow's switch to the directory, and every runtime check BLOCKED or outstanding. No acceptance claimed.
