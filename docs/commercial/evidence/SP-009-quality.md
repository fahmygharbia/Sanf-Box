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

### The rows that need a person travel with the pack, and the queue is derived when it is asked for

`QualitySummary` carries the facts about every row a pack produced - its key, its position, its name, the problems found
and the status the automated checks gave it - clean rows included. It carries no decision. Decisions are applied at read
time, because a decision made an hour after the build still has to show up: the cache stores what was built, and the queue
is derived from those facts plus the history of the moment somebody asks.

That order was a correction. The first version stored only the rows that already needed a person, which meant a clean row
suppressed after the build could never appear in the queue - the exact rule the queue exists to keep, broken by the shape
of what was cached. The cost of the fix is a larger summary per pack: every row's facts are now stored, not only the
problem rows. That is the trade, and it is the right way round, because the alternative loses decisions silently.

`QualityQueuePage.Of` derives the page and reports three things beside the rows, because a page that cannot see part of
the queue has to say so rather than look complete:

- `historyKnown` - false when the history could not be read. Every row is then still listed with its decision unknown:
  dropping rows because we do not know whether they were suppressed would hide exactly the rows a decision was made about.
- `unreadablePacks` - how many cached packs could not be read into the queue at all: blank summary, unparseable summary,
  a summary written before the row facts were carried, or a summary with even one malformed row. A pack whose rows cannot
  all be read contributes nothing rather than the rows that happen to parse, because a partial pack shown as if it were
  whole could be missing exactly the row somebody made a decision about. It is counted, never skipped silently.
- `truncated` - true when the list stopped at the limit, because there is more queue than the page shows.

`GET /api/quality/queue` returns those three with the rows, admin-only. Tests: `QualityQueueTests` - only rows with
something wrong are listed, a row's key survives a rebuild, a clean row suppressed after the build comes back as rejected
(the case that forced the redesign), a history that cannot be read is unknown and hides nothing, a pack that cannot be read
is counted, a pack with one malformed row is unreadable rather than half-read, a list at the limit says it is truncated,
and the stored summary carries every row's facts.

**The screen over the queue exists.** `/admin/quality` lists the rows waiting for a decision across every built pack: the
product's own sentence for what is missing on each, the reasons it was counted by, the decision already recorded (including
"we do not know" when the history could not be read), and the four decisions the ledger takes - approve, correct, suppress,
restore - each asking for a reason first, with the button shut until one is written. The route's three facts about a partial
queue are on the page, so a queue that could not read a pack, or stopped at the limit, says so instead of looking complete. It
is in the capture list and photographed at four widths in both themes.

## The acceptance list, clause by clause

The plan's acceptance line for this milestone is one sentence with several separate promises in it, so it is answered
here one clause at a time rather than as a single claim. Each line says where the clause is satisfied and by which test,
or that it is open.

| Clause | Where it stands | Evidence |
|---|---|---|
| same product repeated dedups | Built: pictures are grouped per supplier and one product's reposts fold into one row. | `DuplicateClustererTests`, `PackQualityBenchmarkTests` |
| same image different supplier or variant never merges | Built: the supplier is part of a picture's identity on both clustering paths, and an empty supplier is its own offer. | `DuplicateClustererTests`, `EmptyIdentityBuildTests` |
| older price never replaces a valid newer compatible price | Built in SP-004: revisions are kept with an effective time and the newest compatible one wins. | `PriceBook` and the SP-004 evidence file |
| source removal evidence | Built: `WithdrawnRows.Between` holds a fresh read against the summary of the previous one, and the build passes the result to `OfferValidation` through `QualitySummary.Of`. A withdrawn row is rejected in the summary and out of the files the buyer gets (`WithdrawnRows.Without`), and the pack says how many it dropped. It refuses to conclude in three cases, each tested: a row outside the window the new read covered, a read that stopped at a ceiling or lost a page, and a summary written before rows carried their publication date. The refresh has a comparison of its own, `WithdrawnPosts.Between`, which records which posts a channel lost; that one reports and never removes a row from a pack, and this one is the only thing that does (`evidence/SP-010-jobs.md`, "Two comparisons, and which one decides a pack"). | `WithdrawnRowsTests`, `AWithdrawnRowIsNotInTheWorkbook`, `AShorterWindowAfterALongerOneIsNotAMassWithdrawal` |
| uncertain fields stay unknown | Built in SP-007: a field carries its own confidence and a value below the floor is not published; a field the source did not state is kept as absent rather than filled. | `FieldEvidence.MayPublish`, the SP-007 evidence file |
| operator overrides are checked and their history retained | Built: `OperatorActions` is append-only with operator, time, reason, field, old and new value, an action that would prove nothing is refused, and corrections that do not fit their field are refused with a reason. | `OperatorWorkflowTests`, `OperatorLedgerDatabaseTests` |
| no mandatory manual workflow | Built by construction: a row with no problems is `Valid` and publishes untouched, and no route or build path requires a decision. | `ACleanRowIsValidAndNeedsNobody` |
| demonstrate owner-approved usable coverage and quality | **Open, and the owner's**: the report counts coverage and missing fields per pack, and the queue lists what needs a person, but nothing here can approve the result for sale. | `PackQualityReport`, the queue route |
| record missing fields and failures | Built: `PackQualityReport` counts each kind of missing field, and the pack summary carries the counts and the queued rows. | `PackQualityReport`, `QualityQueueTests` |
| existing architecture benchmark targets retained | Retained: the architecture suite still runs its eleven checks unchanged. | `SanfBox.Tests.Architecture` |
| pilot sample may be smaller with explicit uncertainty, never ship known wrong fields | **Open:** the uncertainty is explicit, but the held-out set over real supplier data does not exist in this repository, so the "smaller pilot sample" cannot be demonstrated yet. | — |

**The repository is public.** Nothing from a real supplier - posts, product images, prices, exports, or a pack built from
them - may be committed to it. A held-out set lives outside the repository, and any evidence file quotes counts, hosts and
field names rather than supplier content.

## The held-out runner, so the set can be scored the day it arrives

The held-out set is the one item of this row that cannot live in a public repository. What can be built without it is the
runner: `sanfbox --held-out <dir>` reads a folder holding `posts.json` (the posts a channel published, with any pictures
as files beside them) and `expected.json` (the products a person says the channel holds), runs the real extraction handler
over them with no network and no key, and prints precision and recall counted by `BenchmarkScore` - the same arithmetic
the suite's benchmark uses, so the number from a real set is comparable with the one from the synthetic set.

`tools/held-out.sh` is the off-repo half: it reads the folder from `SANF_HELDOUT_DIR` rather than from an argument, so the
set stays outside the repository and nothing that gets copied around points at a supplier's data by accident. Unset, it
says which variable to set and exits 2 rather than scoring an empty folder.

`HeldOutCommandTests` proves the arithmetic and the honest edges on two invented sets: a set of three posts with two
products scores precision and recall at 100% and prints the rows it read; a set that expects a product the read misses
names it under `missed` and drops recall to 50%; and a folder without its manifest is refused with the reason instead of
scoring nothing.

What it does not do: it does not decide what a real set should contain, and it makes no claim about real supplier data.
The first real number arrives the day a set of authorised groups is pointed at it.

The runner carries its own fixture handle, and that handle is a label rather than a channel: it is `heldout`, a form the
product's validator accepts. It was `held-out` until the canonicaliser stopped deleting characters it does not accept, and it
only ever ran because that deletion turned it into `heldout` silently. The choice is deliberate and it decides what the number
means: the set scores the posts and the products, the handle appears nowhere in the scored output, and a value the product
would refuse cannot be an input to a score at all. So the refusal is not a case in the scoring set. It is tested where it
belongs, in the source-handling cases - `ChannelHandleTests` refuses a hyphenated handle with its reason, and
`SupplierSourceTests` refuses a value it would have to change rather than rewriting it - and the scoring set stays a measure
of extraction alone.
