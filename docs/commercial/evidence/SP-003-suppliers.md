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

**One address of one kind is one source.** Identity keys collapse the six ways a channel gets typed (`@x`, `x`,
`t.me/x`, `t.me/s/x`, a link to a post, any capitalisation) and the four ways a website does
(`https://www.x.com/p?q`, `http://x.com`, `x.com`, `WWW.X.COM`) into one key, and the table has a unique index
on it. The key carries the kind, so a channel called "shop" and a typed record called "shop" are two sources
and never answer for each other - review caught that collision before it shipped, and there is a test for it.

**The trail exists.** `SupplierAudits` is append-only: one row per change with the action, the supplier, the
source it was about, the actor, the reason and the time. It is written on adding a source, on qualifying,
denying or pausing one, and on hiding and showing a supplier - the last of which the plan names explicitly. The
actor is never empty: a change with nobody attached is recorded as `system` rather than left blank.
`GET /api/directory/{id}/audit` reads the newest two hundred rows for one supplier.

**Storage, added beside what exists.** Two additive tables - `SupplierProfiles` (visibility, category,
geography, who last changed it) and `SupplierSources` (kind, value, identity key, status, proposer, qualified
time). The existing `Suppliers` table is untouched, so the suppliers he already has keep working. Migrations
for both engines: `SupplierDirectory`.

**The store and the API.** `EfSupplierDirectory` loads and saves, and every decision stays in the domain object.
Admin routes: `GET /api/directory` (all or visible only), `POST /api/directory/{id}/sources` (add or propose,
deduplicated by identity key), `POST /api/directory/{id}/source-status` (qualify, deny, pause),
`POST /api/directory/{id}/visibility` (hide, show). All four are `Admin` only and all four refuse a source that
is not that supplier's.

**The trail survives the supplier.** Review found the audit row cascading on delete, so deleting a supplier
would have taken its history with it. The foreign key is now `Restrict`, and `DELETE /api/suppliers/{id}` refuses
with `409` and a plain refusal while any audit row exists: hiding is the reversible way to take a supplier out of
the way, and it leaves the record of who did what. The database holds the same rule, so a row that appears between
the check and the delete is refused rather than erased. Migration: `SupplierAuditRestrict`, both engines.

**An undefined value is refused, and reads nothing if it exists anyway.** `Enum.TryParse` answers true for a
number no member carries, so a body saying `"2"` used to reach the domain as a visibility nobody named, and the
visibility rule read it as allowed. Two changes: every route that reads a name from a body now goes through
`RequestEnums.TryParseDefined` (parses, then requires `Enum.IsDefined`) and answers `400`; and the domain rule
fails closed - `ReadableSources` returns sources only for `Visible`, so anything else, named or not, reads
nothing. A posted `"2"` is refused at the door, and a row already holding it still reads nothing.

## Verified by running

| Check | Result |
|---|---|
| Solution build | 0 errors |
| Full test suite | 310 tests, 0 failed |
| Identity rules | six channel spellings and four website spellings each collapse to one key; the same value under two kinds gives two different keys; an empty value has no key |
| Read rules | qualified readable by anyone, proposed only by its proposer, denied and paused never, hidden supplier none |
| Manual vendor | allowed, and a hidden one still takes no part in a build |
| Migrations | `SupplierDirectory`, `SupplierAudit` and `SupplierAuditRestrict` generated for SQL Server and PostgreSQL |
| Undefined values | `"2"` and `"-1"` are refused for visibility, source kind, source status and account role; the known names and numbers still parse; an undefined visibility already in a row reads nothing and is not in the directory |
| Audit survives delete | the model's audit foreign key is `Restrict`, and the generated schema for both engines creates it with `NO ACTION` / `RESTRICT` and no `CASCADE` |

## BLOCKED

Everything that needs the database: that the tables actually create, that the unique identity index holds under
a real insert, that a channel and a typed record with the same value produce two rows rather than one, that a
duplicate source is answered rather than duplicated, that every audited change writes its row with its actor
and reason, that hiding removes a supplier from a list and from a build, that the five routes answer as
described over HTTP, and that `DELETE /api/suppliers/{id}` answers `409` for a supplier with history and
`200` for one without. The command is the same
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

- SP-003: PARTIAL. Domain rules, storage, migrations, store and admin API implemented, including the two review
  corrections above; screen surface, the pack flow's switch to the directory, and every runtime check BLOCKED or
  outstanding. No acceptance claimed.
