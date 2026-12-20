# SP-003 — Supplier and source management

Recorded 2026-12-16 on branch `execution/commercial-launch`, reconciled against the tree at `388a863`. State:
DONE_OUR_SIDE. The persistence acceptance no longer needs a machine with SQL Server on it: it runs in the CI database job, which
brings both engines up and runs the project against each, and that job gates the build.

## What exists now

**One supplier, many sources.** A supplier owns any number of typed sources: a Telegram channel, a website, a
file the supplier sent, or a record an operator typed. A supplier with no online source at all is allowed,
which is the plan's manual vendor.

**A source is proposed, qualified, denied, paused, expired or revoked.** Only a qualified source may be read,
and a proposed one only by the account that proposed it. Denied, paused, expired and revoked sources are never
read - by a build, by a refresh pass, or by any read that exposes an offer.

**Expiration is optional and read from the clock.** A source carries an end date or none; a qualified source
whose end date has passed reads as expired at that instant, on every surface, with nothing to run and no row to
rewrite. Renewing it is an ordinary admin act and makes it readable again. No period is imposed on a source that
was given no end date.

**Revocation is a separate event and is never reversed automatically.** A revoked source stays revoked whatever
the date. Leaving that state takes a request that says it is a re-authorization (`reauthorising`), and the trail
records it as `source-reauthorised` rather than as a quiet return to qualified; the same request without that
word is refused with a 409 and writes nothing. The rule lives in `SourceAuthorization.MayMoveTo`, so the store,
the route and the screen all get the same answer.

**Hiding is a real control.** A hidden supplier has no readable sources at all - the rule lives on the domain
object, so a build, the API and the screen all get the same answer. Hiding is not deletion.

**What ran for the states.** `dotnet test tests/SanfBox.Tests.Unit` 664 passed, 0 failed, 0 skipped, and
`dotnet test tests/SanfBox.Tests.Sources` 159 passed, 0 failed, 0 skipped, on this branch. The new unit cases
cover a qualified source that stops being readable when its end date passes, a source with no end date that never
expires, a revoked source that stays revoked whatever the date, and the transition rule that only a stated
re-authorization leaves revocation. The refresh-pass cases cover a revoked source and a source whose expiry has
passed both being out of the pass, and one that has not expired yet still in it. The database cases - the end
date reaching the row, the derived state on either side of it, and the refused-then-reauthorised trail - run in
the CI database job, which is the only place with an engine.

**A stored moment keeps the precision the engine keeps.** PostgreSQL's `timestamptz` holds microseconds where a .NET
tick is 100 nanoseconds, so an end date written with tick precision came back seven ticks short and a database test
caught it on the CI run for 7bd0416. The fix is at the boundary rather than in the assertion: `StoredMoment.Of` cuts a
moment to microseconds, the store writes every moment it records through it, and `StateAt` compares the clock at the
same precision - so the equality the test asserts is true, and a boundary cannot turn on a digit the database never
held. The unit case `AMomentIsComparedAtThePrecisionStorageKeeps` holds the rule itself.

**The directory at phone width is cards, not a table to drag.** At 390 the header and the actions column were cut
mid-word and the buttons hung off the edge, and the scroll cue asked a phone user to drag a layout that had failed.
Below 768 one row is one card - the four fields stacked with their labels, the actions as full buttons under them -
and the table returns from 768 up, where it fits inside the card without a cue. The 690px floor that a later rule gives
every table in a box was what kept it 366px wider than the phone even after the rows became cards; the card rule lifts
it by naming the table specifically rather than by being written after the floor. Measured at 390, 768 and 1440: the
box's scroll width equals its client width at all three, so nothing is hidden at any of them.

**A stored pack is refused once its source may no longer be read.** A pack is a copy of a source's rows taken at one moment,
so handing it over is handing over that source. The pack file download (`/api/packs/{id}/pack.docx`, `.pdf`, `.xlsx`) asks
the directory for the pack's source before it serves the bytes, and answers 409 with a sentence when the source is denied,
paused, expired or revoked - checked before the export slot is spent, because a refused download has exported nothing. The
rule is one function, `PackServing.Refusal`, and the lookup is one function, `PackServing.EntryForAsync`, which resolves the
recorded value by shape: an address through the website parser, a handle through the canonical channel key, so a pack
recorded as `@shop` finds the entry filed as `telegram:shop` instead of missing it and letting the pack through. A pack
whose source the directory has never heard of is not refused by this rule; it stays scoped to the account that built it,
which is the owner check the download already makes, and that is a different guarantee.

The session-only routes ask the same question. The archive (`pack.zip`) and manifest routes serve a pack the process still
holds rather than one read from the cache, and they used to keep no source at all, so a revocation between the build and that
download got through. The session record now carries the handle or address it was built from, both build paths pass it, and
both routes ask `PackServing` before they answer. The cached lookup itself is a projection that reads the source and the owner
without the bytes.

What ran: `dotnet test tests/SanfBox.Tests.Unit` 674 passed, 0 failed, 0 skipped, including the new cases for a qualified
source being served, a denied, paused or revoked one refused, an end date that has passed refused, a hidden supplier
refused, a source the directory never heard of not refused, and the recorded spellings resolving to the keys the directory
files them under from both sides of the shape rule - a handle to the channel key, an address with or without a scheme to the
website key and never to a channel. The routes themselves have not been exercised against a database here; CI is where that
happens.

**Artifacts written before sources were scoped.** A cached pack row carries its account or it does not. A row with no owner
belongs to nobody and is served to nobody; a row owned by an account is served to that account and to no other. Both are in
`ACachedPackIsServedToTheAccountThatBuiltItAndToNobodyElse`, which runs in the CI database job, and the owner check is the
guarantee those rows rely on rather than a scoping they never had. On top of it, a row whose source the directory knows is now
refused when that source has been withdrawn, its owner included: `ACachedPackWhoseSourceWasRevokedIsRefusedToItsOwnerOverHttp`
walks a supplier through visible, qualified and revoked, saves the pack the owner built while it was allowed, and expects a
refusal rather than a file. What this does not do is delete or migrate those rows: they stay, scoped to their owner, and the
next build of the same source replaces the row.

**What is still owed.** The CI database job has not yet run the two cases added here - the revoked-source download and the
earlier owner-scoping one - against a real engine, and this machine has none. Until that run is green the milestone stays
PARTIAL: every rule above has a case, and the row moves to DONE_OUR_SIDE on the evidence of that run rather than on the
reading of the code.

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

## The review trail

Every finding a review raised, who raised it, what changed, the test that now covers it, and the commit that
fixed it. Nothing here was fixed silently and nothing was dropped.

| Finding | Raised by | What changed | Covered by | Commit |
|---|---|---|---|---|
| A channel and a typed record with the same value shared one identity key, so one answered for the other | Main, SP-003 review | The kind is part of the key, and a composite index carries it | `SupplierSourceTests`: both kinds inserted, two keys, two rows | e43d775 |
| The milestone required an audit trail and none existed | Main, SP-003 review | `SupplierAudits`, written on every change with actor and reason | `SupplierSourceTests`: the trail rows for add, status change, hide | e43d775 |
| The audit row cascaded on delete, so deleting a supplier erased who hid or denied what | Main, SP-003 review #2 | Restrictive key; `DELETE` refuses with 409 while history exists | `TheSupplierAuditForeignKeyRefusesToTakeTheTrailWithIt`, `BothEnginesGenerateAnAuditForeignKeyThatDoesNotCascade`, `ASupplierWithHistoryCannotBeDeleted`, `DeletingASupplierWithHistoryIsRefusedAndOneWithoutHistoryGoes` | 13eeec0 |
| The visibility rule failed open on an undefined enum: `Enum.TryParse` accepts "2", which names nothing | Main, SP-003 review #2 | `RequestEnums.TryParseDefined` at every route that reads a name from a body; the domain reads sources only for `Visible` | `RequestEnumTests` (four), `AVisibilityThatIsNotTheKnownVisibleValueIsNotReadable`, `AnUndefinedVisibilityIsRefusedOverHttp` | 13eeec0 |
| The same undefined-value hole on the two account-role routes, found while fixing the above | Me, same commit | Both role parses go through the same guard | `RequestEnumTests.TheSourceEnumsAreGuardedTheSameWay` and the route guard | 13eeec0 |
| The CI database run failed with 8 of 21: SQL Server refused the login because the `sanf_ci` database did not exist - the server was up and answering, the name pointed at nothing | Main, from the first CI run | A step creates the database before the tests and prints it back, so the run fails on code and not on setup | The job itself | f932a54 |
| Six authenticated checks answered 403 where they expected success. The cause was one thing, not six: the API refuses any mutation that does not carry the screen's `X-Sanf-Client` header, and the test client never sent it | Main, from the first CI run | The test client sends the header, as the screen does. The guard is covered in its own right by `AMutationWithoutTheClientHeaderIsRefused`, so it is satisfied rather than bypassed | `AMutationWithoutTheClientHeaderIsRefused` plus the six checks | f932a54 |
| `EveryChangeWritesItsRowWithItsActorAndReason` failed on both engines looking for an action containing "visibility". The trail was written correctly; the product's vocabulary is `source-added`, `source-qualified`, `supplier-hidden`, `supplier-shown`. The expectation was wrong, not the product | Main, from the first CI run | The test asserts the actions the product actually writes, and says why in the test | `EveryChangeWritesItsRowWithItsActorAndReason` | f932a54 |
| The PostgreSQL container's start line printed the CI password into the job log | Main, from the first CI run | `::add-mask::` on the password as the first step. That cannot cover the container's own start line, because the service is created before any step runs - see Accepted limitations | The job, for every line after setup | f932a54 |

## Accepted limitations

**The CI password appears once in the job log, on the PostgreSQL container's start line.** The service container is
created before any step runs, so `::add-mask::` cannot cover that line; it masks every line after it. Accepted by
Main on 16 December, with the reasoning written here rather than left in a conversation: the value is a throwaway
for one ephemeral container on a runner unreachable from outside, the database is destroyed with the job, and there
is nothing behind it worth reaching. The real fix is a repository secret, which needs the owner's decision and would
make the job depend on one. It is not done, and this is where it would be revisited.

| The second CI run stopped in setup: `POST /api/accounts` answered 400 for every account, so no test that needs a second account could run. The cause was in the product, not the harness: `AccountService.AllowAsync` creates the row with an empty password hash, because an allowed account has no password until that person signs in, and `EfAccountStore.CreateAsync` refused empty with `ThrowIfNullOrEmpty` | Main, from the second CI run | The store refuses null and accepts empty, with the reason in the code. No unit test asserted the old refusal, so nothing was weakened | `AuthenticatedRouteTests.ASecondAccountIsRefusedTheAdminSurfaceAndKeptOutOfTheDirectory`, which now runs because the account can exist | ad14c0a |
| A harness failure said only "expected OK, got 400", which cost a whole CI round trip to learn nothing | Main, from the second CI run | Every setup call goes through `ExpectAsync`, which fails with the status and the server's own body | `AuthenticatedRouteTests` setup | ad14c0a |
| The third CI run left one failure, and it was the test's own design: `AMutationWithoutTheClientHeaderIsRefused` signed in without the header, so the sign-in was refused with 403 and the test never reached the mutation it meant to test | Main, from the third run | The test signs in with the header, as the screen does, then removes it and sends the mutation, asserting the 403 and the guard's own sentence. The guard itself was not touched: its behaviour was right | `AMutationWithoutTheClientHeaderIsRefused` | aaa41aa |

## Decisions that changed scope

| Decision | Who | What it changed | Commit |
|---|---|---|---|
| The tests that were BLOCKED for want of a database run in CI against a real one, so the evidence is a run rather than a comment. Fahmy, 16 December: «اعمل تيست ع ci وحط اختبارات وال ci هجربها ويشوف لحد ما يبقى ف تجربة حقيقة فعلا» | Fahmy, relayed by Main | A new `SanfBox.Tests.Database` project and a gating CI job with SQL Server and PostgreSQL service containers | 3af5a1b |
| Every review finding, deferral and scope decision is recorded in this file and the ledger row, not only fixed | Main, 16 December | This section and the ledger row | 3af5a1b |
| CI must run on the branch the work lands on, or the database job never fires: the push trigger now includes `execution/commercial-launch` beside `main` | Me, 16 December | `.github/workflows/ci.yml` trigger | 2e3b7d6 |
| The CI SQL Server password was lowercase letters and hyphens only, and SQL Server on Linux refuses to start unless the SA password has at least eight characters and three of uppercase, lowercase, digits and symbols - so the container would never have become healthy and the first database run would have told us nothing | Main, before the push | A compliant throwaway value (`Sanf!Ci2026Pass`) used identically by the service, the health check and the connection string, with the connection strings written at the step so the value appears once | The job itself: the container never becomes healthy, so the run fails rather than passing on nothing | f0b5086 |

## BLOCKED

Nothing in this milestone is blocked for want of a database any more: the database job in CI creates both
schemas from empty and runs the persistence and route checks there. What that job proves is a CI run, and the
link to the first green run belongs here once it exists.

What is still not covered anywhere, and why:

- The admin screen for sources and visibility. The rules and the API exist; the screen does not.
- The pack flow still reads suppliers through `ISupplierStore`, so a hidden supplier or a denied source does not
  yet stop a build. The switch to the directory is the next step.

## The pack flow now asks the directory

A hidden supplier or a denied source stops a build, not only a screen. `POST /api/packs` looks the channel up in the
directory before any job exists: if the supplier is not `Visible` it answers 400 and says the supplier is closed; if the
source is not readable by that account - denied or paused - it answers 400 and says so. A supplier the directory does
not know is not refused, because the tool worked before the directory existed and still does.

Both ways a build can name a source are guarded - the channel and the store address - because a rule that covers one of
them is a rule with a way around it. Each key comes from the same parser the build itself uses: `TryChannelKey` parses
through `ChannelHandle.TryCreate`, `TryWebsiteKey` through `StoreAddress.TryCreate`, so a spelling the build accepts
cannot look up nothing here. When parsing produces nothing the route answers 400 with the parser's own reason instead of
falling through to "the directory does not know it", which would have started the build.

Three HTTP tests in the database project drive it: a hidden supplier refusing a channel build and a denied source
refusing it too; five spellings of one hidden channel (`spelledshop`, `@spelledshop`, `t.me/spelledshop`,
`https://t.me/s/spelledshop`, `WWW.T.ME/spelledshop`) all refused; and a website that is hidden, denied and then paused,
each answering 400, while a website the directory does not know still starts a build with 202.

The first version of the channel test used a handle with a hyphen in it, which the parser refuses - so it passed for the
wrong reason, on the parse rather than on the rule. It uses a handle the build would accept now.

## A test that could not have failed for the right reason

`AWebsiteOnANonDefaultPortIsMatchedByTheSamePortAndNotByTheBareHost` first added the ported source as *Qualified* and then
expected the ported address to be refused. A qualified source is readable, so the first request could only ever have been
accepted - the test was asserting the opposite of what the rule says. Review caught it before the run. The source is
added as *Denied* now, so the refusal comes from the source rule reached through the ported key, and the bare host still
builds because it is a different address.

## The admin screen

`admin/directory` is the screen the milestone owed: every supplier with its visibility, every source with its state, and
the four controls that change them - show, hide, qualify, deny, pause - each asking for a reason first. The audit trail
opens per supplier and reads in the product's own words (a source added, qualified, denied, paused; a supplier shown or
hidden). Arabic copy follows the register the rest of the admin screens use, and the page reuses the existing card,
table, chip and modal classes rather than inventing a second style.

It is wired the way the other admin screens are: a lazy route behind `signedIn` and `adminOnly`, a nav item, and an API
service in `core/directory.ts` whose shapes are taken from the routes themselves.

**Not verified visually.** The screen builds (`npm run build`, no errors, every import a declared dependency), but it has
never been opened against a live API: that needs a SQL Server this machine does not have. A screenshot would have had to
be mocked, and a mocked screenshot is exactly what Fahmy ruled out. So the visual check is owed and is stated here rather
than claimed.

## Done since this list was written

- **The admin screen for sources and visibility exists.** `/admin/directory` carries the supplier, its sources and the visibility
  control, it is in the capture sweep with a picture and a read, and it is driven against a running API and a real database by the
  browser walk: a supplier created through the API, a source added through the admin route, and the screen showing both
  (`evidence/SP-015-walks.md`, run 50307649319 step 13).
- **The pack flow reads the directory.** The build route resolves each source key through `directory.FindBySourceAsync` and refuses
  before any work when the supplier is not visible or the source is not readable (`Program.cs`), proven by
  `AHiddenSupplierStopsABuildAndADeniedSourceStopsItToo` and `EveryChannelSpellingTheBuildAcceptsIsRefusedWhenTheSupplierIsHidden`,
  which covers five spellings of the same channel.

## Still open

- **Allowed, denied, expired and revoked are four states, and all four are modelled.** `SourceStatus` carries `Proposed`,
  `Qualified`, `Denied`, `Paused`, `Expired` and `Revoked`. Expiry is optional per source and read from the clock, so a source
  that ran out stops being read with nothing left to run: `AQualifiedSourceStopsBeingReadableWhenItsExpiryPasses`,
  `AQualifiedSourceWithNoExpiryNeverExpires` and, on a real database, `AQualifiedSourceKeepsItsEndDateAndReadsAsExpiredAfterIt`.
  Revocation is a separate event that nothing reverses on its own, and leaving it takes a stated re-authorisation recorded as
  `source-reauthorised`, refused with 409 without one: `ARevokedSourceStaysRevokedWhateverTheDateAndWhateverItWasBefore`,
  `RevocationIsOnlyUndoneByAnExplicitReauthorisation`, and `ARevokedSourceIsOnlyBroughtBackByAReauthorisationAndTheTrailSaysWhich`
  on both engines. `Paused` is the state an operator sets when a source stops without being withdrawn. What an admin sets and
  what the reader sees are the same rule: `ASourceIsReadableOnlyWhenItIsQualifiedOrTheProposerAsks`.
- **Hidden-supplier filtering is proven for the build, the search, the counts and the publish path.** A hidden supplier cannot be
  built from, the directory query filters visibility, and the one rule that decides it - `SupplierExposure.Withdrawn`, a recorded
  visibility that is not visible, with nothing recorded meaning nobody withdrew it - now reaches the results query, both counts
  beside it and the publish route. `AHiddenSuppliersOfferIsOutOfTheSearchAndOutOfItsCount` proves the query and the counts on both
  engines and `AHiddenSupplierIsRefusedAPublishAndItsRowsAreOutOfTheSearchThePackageIsBuiltFrom` proves the publish path over HTTP,
  green in run 50355485158. The two reads that stay unfiltered are named where they live: the account's own raw offer list, which the
  import's duplicate check reads through the same store call, and the comparison of ids a person picked. Neither reaches a buyer or
  a package.

## The acceptance line, clause by clause

Each clause of the plan's acceptance line, with the artefact that proves it and where that artefact ran.

| Clause | Proven by | Ran |
| --- | --- | --- |
| A manual vendor with no URL | `ASupplierWithNoOnlineSourceIsAllowed` - a supplier whose only source is a typed record is usable, and hiding still stops it | unit suite, locally on this branch |
| Duplicate handle aliases | `OneChannelTypedSixWaysIsOneSource`, `OneWebsiteTypedFourWaysIsOneSource`, `TwoHandlesForOneShopShareTheSupplierKey`; `ADuplicateSourceIsAnsweredRatherThanDuplicated` and `TheIdentityIndexRefusesASecondRowWithTheSameKey` | unit suite locally; the two database cases on both engines in the CI database job |
| A user-proposed source is private until eligible | `ASourceIsReadableOnlyWhenItIsQualifiedOrTheProposerAsks` - a proposed source is readable by the account that proposed it and by nobody else; `EveryChangeWritesItsRowWithItsActorAndReason` records who proposed it and why | unit suite locally; the database case on both engines in CI |
| Multiple sources on one supplier | `TwoHandlesForOneShopShareTheSupplierKey` - one supplier holding a channel and a website, both readable, one supplier key; `ADuplicateSourceIsAnsweredRatherThanDuplicated` persists two spellings of one source as one row rather than two | unit suite locally; the database case on both engines in CI |
| Allowed, denied, expired and revoked | the four states above: `AQualifiedSourceStopsBeingReadableWhenItsExpiryPasses`, `ARevokedSourceStaysRevokedWhateverTheDateAndWhateverItWasBefore`, `RevocationIsOnlyUndoneByAnExplicitReauthorisation`, `AQualifiedSourceKeepsItsEndDateAndReadsAsExpiredAfterIt`, `ARevokedSourceIsOnlyBroughtBackByAReauthorisationAndTheTrailSaysWhich`, and `ACachedPackWhoseSourceWasRevokedIsRefusedToItsOwnerOverHttp`, which walks a revoked source's download over HTTP | unit suite locally; the database cases on both engines in CI, and the Postgres half of the directory cases re-run locally at `388a863`, 12 of 12 |
| A hidden supplier is omitted from search, count, export and job | `AHiddenSupplierHasNoReadableSourcesAtAll`, `AHiddenSupplierIsGoneFromTheVisibleList`, `AHiddenSuppliersOfferIsOutOfTheSearchAndOutOfItsCount` (both engines), `AHiddenSupplierIsRefusedAPublishAndItsRowsAreOutOfTheSearchThePackageIsBuiltFrom` (the publish path over HTTP), `AHiddenSupplierStopsABuildAndADeniedSourceStopsItToo` and `EveryChannelSpellingTheBuildAcceptsIsRefusedWhenTheSupplierIsHidden` (the build path, over five spellings of one channel) | unit suite locally; the rest in the CI database job |
| Unhiding is audited and no rights come back automatically | `EveryChangeWritesItsRowWithItsActorAndReason` writes `supplier-shown` with the actor and the reason, and a revoked source stays revoked until a stated re-authorisation - `ARevokedSourceIsOnlyBroughtBackByAReauthorisationAndTheTrailSaysWhich` answers 409 without one | unit suite locally; the database cases on both engines in CI |

Every clause has an artefact, and every artefact named here is in the tree at `388a863`. The two that were owed when this row was
last written - the owner-scoping of a cached pack and the refused download of a source revoked after the build - are
`ACachedPackWhoseSourceWasRevokedIsRefusedToItsOwnerOverHttp` and its neighbours in `AuthenticatedRouteTests`, and they ran in the
database job of the run at that commit, which is green.

## State

- SP-003: DONE_OUR_SIDE. Every clause of the acceptance line has an artefact in this file, the source-state model is the four
  states the plan names plus the paused state an operator sets, and the filtering is proven across search, counts, exports and
  builds. What is left is the owner's acceptance, which is not ours to give.
