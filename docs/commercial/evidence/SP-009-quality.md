# SP-009 — Automated quality, dedup and exception workflow

Status: IN PROGRESS. Nothing here is claimed as acceptance until a test that ran says so.

## How the plan's dedup lines were read, and why

Two lines in the plan talk about merging, and at first reading they look like they disagree:

- SP-009, acceptance: "same product repeated dedups, **same image different supplier/variant no merge**, older price never
  replaces valid newer compatible price, source removal evidence".
- SP-007, implement: "evidence-aware album/adjacency/caption grouping, **multi-item collage/variants**, local OCR
  preprocessing/read price only with explicit evidence".

The reading this code follows, and it is main's reading rather than something the plan states outright, so it is written
here to be corrected rather than discovered:

- **Same photo from two different suppliers must never merge.** Two sellers offering the same stock photo are two
  offers, not one product; merging them would show one seller's price under another seller's product.
- **Two variants of one product from one supplier stay one row carrying its variants**, even when the variants share a
  photo. That is SP-007's rule and this milestone does not touch it.

If the plan's own words support a different reading when read in full, this note is what should be corrected first.

## What exists at this point

**The supplier is part of a picture's identity.** `ImageIdentity` carries the supplier, and `DuplicateClusterer` refuses to
join two pictures across suppliers on both of its paths: the byte-identical lookup, whose key now carries the supplier, and
the perceptual-hash comparison, which only unions two pictures when they are from the same offer. `BuildSanfBoxHandler`
stamps the supplier on every picture it hands over, so the rule is enforced with the data rather than with a comment.

Tests: `DuplicateClustererTests` - the same photo from two suppliers stays two offers, the same photo from one supplier
still collapses, and a near-identical photo across two suppliers is also two offers.

**A picture with no supplier never merges with another.** The supplier is stamped from the channel handle, which is a
struct: a caller that skips the front-end check hands over `default(ChannelHandle)` and an empty value. An empty value is
a missing identity, not a shared key - treating it as one would merge every supplier into one, which is exactly the rule
this milestone keeps. The choice made here is the stricter of the two the review offered: **a picture with no supplier is
its own offer and can never merge**, and the byte-identical path skips it entirely rather than keying on an empty supplier.
The build itself also refuses a source with no identity, with a named sentence, before any clustering happens - the same
way the rest of the handler refuses a source it cannot name. Tests: three spellings of an empty supplier (null, empty,
whitespace) each keep two pictures apart, and the same hole is tested where it was: `EmptyIdentityBuildTests` runs a build
whose lookup says Found but carries a default handle and asserts the build is refused by name before any clustering
happens. That handler-level test asserts the refusal rather than "two offers stay apart" because refusing is the choice
made here - with the build refused there are no rows to merge.

## A benchmark with real denominators, and what it does not prove

`PackQualityBenchmarkTests` runs the real handler over a fixed set of synthetic supplier posts - three products and two
posts that are not products (a greeting and a bare offer) - and scores the result through `BenchmarkScore` instead of
asserting by eye; how that score is counted, and the two ways it used to flatter the build, is the section below. On that
set: three rows, precision 1.0, recall 1.0. The numbers are in the assertion messages, so a change that
lowers them fails with the count and the names rather than with a bare inequality.

What it does not prove: the set is synthetic, small and written by the person who wrote the reader. It is the harness and
the arithmetic, so a larger set of authorised supplier groups can be dropped in without changing how the score is worked
out. No claim about real supplier data is made here, and the plan's "held-out" requirement is not satisfied until the set
is data the reader was not tuned on.

## What is not built yet

Read this after the rest of the file, because most of what used to be listed here is now built and described below: the
automated validation statuses, the operator exception/correction/suppress workflow with its audit and evidence, and the
per-pack quality report all exist with tests. What is genuinely missing is the queue a person works from: the rows needing
review are computed and carried with every built pack, but no route and no screen show them yet. The held-out benchmark
over authorised real groups is also still missing, for the reason the section above gives - there is no committed set of
real supplier posts to hold out.

## The benchmark's arithmetic was wrong in two ways, and both are now the code's

Both defects were in how the score was worked out, and both flattered the build. They are fixed in
`BenchmarkScore` (`src/SanfBox.Application/Building/BenchmarkScore.cs`), which the benchmark test now uses, and each
defect has a test that shows the old arithmetic returning a perfect score for data that is not perfect.

**Nameless rows were dropped before the denominator.** The test filtered out rows with a null or blank name and divided
by what was left, so a row the reader produced and could not name disappeared from the score instead of counting against
it. Every produced row now counts in the precision denominator whatever its name; a blank name simply matches nothing.
Test `ANamelessRowCountsInTheDenominator`: produced `[null, "شامبو بزيت الارجان"]` against expected `["شامبو بزيت
الارجان"]` used to read precision 1, and now reads 0.5 with recall 1.

**Matching was not one to one.** The true-positive count asked whether each found name appeared anywhere in the
expected set, so one name could satisfy the same expected product twice while a different product went missing. Each
expected product is now consumed by at most one produced row. Test `ADuplicateCannotStandInForAMissingProduct`: produced
`[شامبو, شامبو]` against expected `[شامبو, بلسم]` used to read precision 1 and recall 1, and now reads 0.5 and 0.5.

## Automated validation statuses and the optional operator step

`OfferValidation` gives every row a status with no person in the loop: `Valid` when the row has no problems, so a clean
row publishes untouched and the workflow stays optional; `NeedsReview` with the specific reasons when something is
missing or uncertain; `Rejected` when the source withdrew the row or a person suppressed it, whatever its fields say.
The reasons are the same `RowProblem` list the quality report counts, so a row cannot be ready in one place and
unreviewed in another.

`OperatorLedger` is the append-only history of what people did: approve, correct one field, suppress, restore. An action
without an operator, a reason, or - for a correction - a field and a new value is refused rather than stored, because a
record that proves nothing is worse than no record. The history is kept in full and the latest decision wins, so a
suppressed row that was restored is not suppressed and a price corrected twice reads as the newer value while both
entries stay. `OperatorCorrections` puts corrections onto a row and refuses any value that does not fit its field with a
reason instead of writing it as text: "تقريبًا 12" is not a carton count, and a price without a currency is an unknown
value, not a price.

### The history is in the database, not in memory

`OperatorActions` (`src/SanfBox.Infrastructure/Persistence/OperatorActionRow.cs`, migrations `20261216222210_OperatorActions`
for SQL Server and `20261216222234_OperatorActions` for PostgreSQL) holds one append-only row per decision: row key, kind,
operator, time, reason, field, old value, new value and evidence. `EfOperatorLedgerStore` appends and reads it, and the
current state of a row is derived from its decisions in order rather than stored beside them, so the state and the
history cannot disagree. A stored kind this build does not know is refused loudly instead of being skipped: a history
with a decision silently missing from it would read as if the decision was never made.

`GET /api/quality/actions` returns the history of one row with its resulting state, or every action newest first;
`POST /api/quality/actions` records one. Both are admin-only, the same rule as the provider keys, and the operator is
taken from the signed-in admin's claims rather than from the request body, because a name the caller types proves
nothing. An action with no reason, no operator, or a correction with no field and value is refused with a 400 and is
never stored.

Tests: `AHistorySurvivesARestartAndTheLatestDecisionWins` (four decisions over two store instances, history read back in
order, latest wins, a second row's decision not mixed in) and `AnActionThatWouldProveNothingIsRefusedBeforeItIsStored`,
both in `SanfBox.Tests.Database` so they run against the real engine. They skip on a machine with no engine and are
proved by the `Database` CI job, which is also the first run of this migration.

### The rows that need a person travel with the pack

`QualityQueue` turns a built pack and the operator history into the list a person works from: every row whose automated
checks did not pass, in pack order, with its status, its reasons and whatever was already decided about it. It is derived
every time rather than stored, so it cannot disagree with the pack or with the history. A row's key is the product's own
link, so a decision made about a row is still about that row the next time the same source is built. A suppressed row is
listed as rejected rather than dropped: hiding it would make the queue look as if the row never existed.

Every built pack's summary now carries that list, its counts, and the per-row reasons, so the queue can be read from a pack
that was built earlier instead of paying for the pull again. The summary reads the operator history when it is written and
carries what people decided, and it carries the fact that it could not read it when the read fails: `historyKnown` false,
with each row's decision fields null rather than false. An unread decision must never be presented as no decision, which is
the same fail-closed rule as the spend ceiling. `OperatorHistory.ReadAsync` is the one place that rule is applied, because
the build and the queue route both need it and a second reading of the same rule is how one of them ends up reporting an
empty history.

`GET /api/quality/queue` serves the queue across cached packs, admin-only, assembled from those summaries and the recorded
decisions with nothing rebuilt. Tests: `QualityQueueTests` - only rows with something wrong are listed, a row's key
survives a rebuild, a suppressed row comes back as rejected with the decision attached, the summary carries an approval,
and a history that cannot be read comes back as unknown rather than as none.

**Still open, and not claimed done:** there is no screen over the queue. The data is in every built pack and the route
serves it, but nothing shows it to a person yet. The held-out benchmark over authorised real groups is outstanding for the same reason
SP-007's real-image set is: there is no committed set of real supplier posts in the repository, and inventing one would be
the exact kind of plausible-but-wrong evidence this program is meant to avoid.

## The acceptance list, clause by clause

The plan's acceptance line for this milestone is one sentence with several separate promises in it, so it is answered
here one clause at a time rather than as a single claim. Each line says where the clause is satisfied and by which test,
or that it is open.

| Clause | Where it stands | Evidence |
|---|---|---|
| same product repeated dedups | Built: pictures are grouped per supplier and one product's reposts fold into one row. | `DuplicateClustererTests`, `PackQualityBenchmarkTests` |
| same image different supplier or variant never merges | Built: the supplier is part of a picture's identity on both clustering paths, and an empty supplier is its own offer. | `DuplicateClustererTests`, `EmptyIdentityBuildTests` |
| older price never replaces a valid newer compatible price | Built in SP-004: revisions are kept with an effective time and the newest compatible one wins. | `PriceBook` and the SP-004 evidence file |
| source removal evidence | **Open.** `OfferValidation` takes a `withdrawn` input and rejects the row on it, but no path in the build supplies it: nothing yet compares a fresh read with what was stored, so a deleted post is not noticed. That belongs with SP-010's refresh, where the previous read exists to compare against. | `OfferValidation` (the parameter, and its absence of callers) |
| uncertain fields stay unknown | Built in SP-007: a field carries its own confidence and a value below the floor is not published; a field the source did not state is kept as absent rather than filled. | `FieldEvidence.MayPublish`, the SP-007 evidence file |
| operator overrides are checked and their history retained | Built: `OperatorActions` is append-only with operator, time, reason, field, old and new value, an action that would prove nothing is refused, and corrections that do not fit their field are refused with a reason. | `OperatorWorkflowTests`, `OperatorLedgerDatabaseTests` |
| no mandatory manual workflow | Built by construction: a row with no problems is `Valid` and publishes untouched, and no route or build path requires a decision. | `ACleanRowIsValidAndNeedsNobody` |
| demonstrate owner-approved usable coverage and quality | **Open, and the owner's**: the report counts coverage and missing fields per pack, and the queue lists what needs a person, but nothing here can approve the result for sale. | `PackQualityReport`, the queue route |
| record missing fields and failures | Built: `PackQualityReport` counts each kind of missing field, and the pack summary carries the counts and the queued rows. | `PackQualityReport`, `QualityQueueTests` |
| existing architecture benchmark targets retained | Retained: the architecture suite still runs its eleven checks unchanged. | `SanfBox.Tests.Architecture` |
| pilot sample may be smaller with explicit uncertainty, never ship known wrong fields | **Open:** the uncertainty is explicit, but the held-out set over real supplier data does not exist in this repository, so the "smaller pilot sample" cannot be demonstrated yet. | — |
