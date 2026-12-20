# SP-010 — Durable jobs, structured cache and freshness

Status: DONE_OUR_SIDE. An earlier version of this header said the two migrations on the branch were waiting for a live engine, and
that no table would be added until the `Database` job ran them green. Both are now true of the past rather than the present: those
migrations apply against a real SQL Server in that job on every run, most recently run 50307649319 step 10, and the tables they add are
in use. The scheduled worker exists and is off unless a person switches it on: `RefreshWorker` calls the same `RefreshRun.NowAsync` the
admin route calls, returns immediately when `Refresh:Enabled` is false, and is held there by three checks in the architecture suite - the
shipped default is off, no committed configuration turns it on, and no test does. What is left in this milestone is named at the end of
the file. The rest of it is what is built and how it is proven.

## When a source is due again

`RefreshPolicy` answers one question before anything is fetched: is this source due? It carries a minimum age between
reads of the same source, a ceiling per run and a ceiling per day, and it returns one of four answers rather than a bool,
because the four call for different things:

- `Due` - read it now. A source never read, and one whose last read is dated in the future, are the same case: neither
  has an age anybody can establish, so there is no stored reading to trust and the minimum age does not apply. That is the
  same judgement the freshness rule makes from the other side, where a reading of unknown age is expired rather than
  current.
- `NotDue` - read too recently.
- `Paused` - somebody switched this source off, and that outranks every other rule, including an ancient last read.
- `OverBudget` - the run's or the day's ceiling is reached. It stops the refresh rather than deferring it, so a crawl
  cannot quietly queue up work it will do later.

Limits that make no sense are corrected to 1 rather than taken literally, for the same reason the spend ceiling corrects
them: a zero ceiling would look exactly like a broken source. Tests: `RefreshPolicyTests`, eight cases.

## One refresh per source at a time

`SingleFlight` keys running work by source. The first caller does the pull, everybody who asks while it runs waits for the
same answer, and a failure is that answer too - repeating a failed read immediately would only spend again. The key is
freed when the work settles and before the waiters are woken, which is the ordering the tests caught: the other order
leaves a window where a waiter resumes, asks again, and is handed the answer it has just finished with instead of starting
the work it asked for. Tests: `SingleFlightTests`, four cases - two callers share one run, different sources do not wait
for each other, a finished run lets the next one start, and a failure is shared without poisoning the key.

## How old a reading may be

`FreshnessPolicy` answers the plan's "per-field freshness" and "stale behaviour" with three states rather than two: fresh
(presented as current), stale (usable only with the date it was read), expired (not presented as current). A reading dated
in the future is expired, because its age cannot be established and an unestablishable age must never be presented as
current. A stale window shorter than the fresh one is raised to it, which can leave a policy with no stale band at all -
asserted rather than papered over. Tests: `FreshnessTests`, five cases.

## Which sources one pass actually reads

`RefreshPlan` turns the candidates into the work of a single pass. A pass that cannot afford every due source chooses
deliberately rather than taking the order the database returned: the sources read longest ago go first, and a source never
read goes before any of them because it is the one with no coverage at all. A source whose last read is dated in the future
sorts with those, since its age cannot be established and it is no more trustworthy than one never read - the ordering
key maps both to the oldest instant, which is what the test `AFutureDatedReadSortsWithTheOldestRatherThanTheNewest`
pins down. Paused sources are
counted and never planned, and the sources the ceilings kept out are counted as over budget rather than dropped silently.
`Considered` adds the four counts back up, so a caller can check that every candidate was accounted for. Tests:
`RefreshPlanTests`, six cases.

## What a cached reading is keyed by

`CacheKey` builds one identity from the source, account, scope, version, window and configuration, so a key can only match
when all seven match. A missing account or scope is refused rather than keyed as empty: an empty part in a cache key does not
mean "unknown", it means "everybody", and two accounts would share a reading. The parts are length-prefixed before hashing,
so a value containing the separator cannot be arranged to imitate another part, and the kind is itself a part, so an
observation and a media entry are two keys. Tests: `CacheKeyTests`, six cases.

## The settings an admin owns, and how long a broken source waits

`RefreshSettings` holds both halves in one object - when a source is due, and how old a stored reading may be - because
they answer one question from two sides, and an admin screen that changed one without the other could leave a source
refreshed every hour into a reading that expires in a day. `From` takes the numbers a screen or a configuration file
actually holds, and `Validated` corrects both halves.

`FailureBackoff` decides how long to wait before trying a source again: five minutes after the first failure, doubling to
an hour, reset by a success. Without it a broken source is retried on every pass and turns the day's allowance into
errors. Both the doubling count and the multiplication are guarded, and the multiplication is guarded before it happens rather
than inspected after: a wrapped product can land on a small positive number, so a check on the result would let a backoff
hand back a wait shorter than the first failure's. Tests: `RefreshSettingsTests`, six cases, including a first wait large
enough that doubling it wraps, and the retry-after-the-wait check.

## How the settings reach the host

`RefreshOptions` is the same settings as a configuration section holds them - plain minute counts under `Refresh:`, because
a section that failed to bind should look like a number nobody set rather than a `TimeSpan` nobody can read - and
`ToSettings` corrects whatever it is given. The binding is tested the way both hosts read it: the keys spelled out, a file
that says nothing giving the documented defaults, and a mistyped `0` or negative ceiling corrected rather than turning
refresh off. Tests: `RefreshOptionsBindingTests`, three cases.

## The job record, with a lease that outlives the worker

First table of the milestone, on its own as agreed: `Jobs` (`src/SanfBox.Infrastructure/Persistence/JobRow.cs`, migrations
`20261216230412_Jobs` for SQL Server and `20261216230434_Jobs` for PostgreSQL). One row is a job's whole state - kind,
source, status, lease owner, lease expiry, attempts, progress, last error, created and updated - so a process that dies
leaves nothing that has to be reconstructed from memory.

`EfJobQueue` claims work with one statement per engine: the oldest job that is queued, or whose lease has expired, is marked
running for this worker and its attempt count goes up. PostgreSQL does it with `UPDATE ... WHERE Id = (SELECT ... ORDER BY
CreatedAt LIMIT 1 FOR UPDATE SKIP LOCKED) RETURNING Id`. SQL Server has no `ORDER BY` on `UPDATE`, so the oldest row is
chosen in a derived table that can order - `SELECT TOP(1) Id FROM Jobs WITH (UPDLOCK, READPAST, ROWLOCK) ... ORDER BY
CreatedAt` - and the update is applied through it. `UPDATE TOP(1)` without an order was wrong for exactly this reason: it
hands back whatever the storage engine found first, which is neither the oldest job nor the same job twice, and the two
engines would then disagree about the queue. Two workers asking at the same moment cannot both get the job, and a worker
that died without releasing its lease leaves a job that comes back when the lease expires rather than one that is stuck for
ever.

Renewing, reporting progress and finishing are all scoped to the lease holder: a worker whose lease expired and was taken
over cannot renew it, close it or fail it, because the worker that holds it now owns the outcome.

Stopping and resuming are states on the same table rather than new ones: a queued job has no owner and anybody may stop
it, a running job may only be stopped by the worker holding its lease, and `RequeueAsync` puts a stopped or failed job back
in the queue keeping its attempt count so a job that keeps failing stays visible. A job that is queued or running is never
requeued, because it is already somewhere.

`GET /api/jobs` shows the newest jobs - kind, source, status, lease owner and expiry, attempts, progress, last error -
admin-only, because it spans every account's work. The list is bounded: a limit of zero or less is a mistake rather than an
empty screen, so the smallest page is one.

Database tests, both engines: `TheNewestJobsAreListedAndTheLimitIsBounded`,
`AQueuedJobCanBeStoppedByAnyoneAndARunningOneOnlyByItsHolder` (including that a stopped job
is never handed out again), `AStoppedJobCanBePutBackAndIsLeasedAgainWithItsAttemptCountKept`,
`JobsAreClaimedInTheOrderTheyWereCreated` (three jobs created middle, newest, oldest so
creation order and insertion order differ, then claimed one at a time and checked against creation order),
`AQueuedJobIsLeasedByOneWorkerOnly` (two workers ask at once, exactly one gets it),
`AWorkerThatDiesLeavesAJobThatComesBack` (a lease of one second is left to expire and a second worker recovers the job with
attempt two), `AWorkerThatLostItsLeaseCannotCloseTheJob` (the dead worker wakes late, tries to complete, and the job stays
running under its new owner), `ProgressAndCompletionAreRecordedAndTheLeaseIsReleased` (including that a finished job is not
handed out again), and `AFailedJobKeepsItsReason`. Nine tests, each running twice, once per engine.

Status of that proof: these nine run twice, once per engine, and **skip on a machine with no engine** - there is none here,
so they are the `Database` job's to prove. The riskiest line in the whole slice is the claim's scalar read, which returns
the claimed id through an aliased column (`AS "Value"`) because that is what EF's scalar query expects; nothing here can
confirm the alias survives both providers, so a red `Database` job should be read there first.

## A table added for one engine and not the other fails the build

`MigrationParityTests` (architecture suite) reads the two engines' migration folders and fails when a migration exists for one
engine only, or when a migration has no designer file. Both engines keep their own migrations here, so a table added with
the wrong `--context` compiles, passes every unit test and then fails on the deployment that uses the other engine. Proven
by probe rather than by inspection: a throwaway SQL Server migration was added and the pair assertion failed with "SQL
Server only: ParityProbe", while the designer assertion failed for its own reason and named the probe in its "migrations
without their designer file" list - the two assertions check different things and report differently. Both passed once the
probe was removed.

## The counts in these files are checked by the build

`EvidenceCountTests` (in the architecture suite) reads every "`SomeTests`, N cases" claim out of `docs/commercial/evidence`
and counts the `[Fact]`s in the file it names. A stale number fails the build instead of costing a round trip - this file
had three wrong counts in two days, all from the same habit of updating the sentence from memory after adding a test. It
also fails on a claim that names a test file which does not exist, because a number about something nobody can run is no
better than a wrong one. Run it on its own with `./tools/check-evidence-counts.sh` from the repository root; the wrapper
runs the same test rather than reimplementing the rule, so there is one definition of it.

## The structured cache, separate from artifacts

Second table, on its own: `ContentCache` (`src/SanfBox.Infrastructure/Persistence/ContentCacheRow.cs`, migrations
`20261216233117_ContentCache` for SQL Server and `20261216233141_ContentCache` for PostgreSQL - see the parity check, which refuses a pair that exists for one engine only).
One row per cache key, and the key is the id, so an entry can only be found under the full identity it was stored with:
source, account, scope, version, window, config and kind - seven parts, because without the kind an observation and a media
file for the same source and account would be the same key and the second save would replace the first, which is the whole
reason the kinds are kept apart. The kind is `Observations`, `Media` or `Artifact`: the structured reading, the
pictures it refers to, and a generated file are kept apart because they age differently and are deleted for different
reasons - a revoked account loses its readings and media, but an issued pack is a record.

The payload is text rather than bytes: a reading is structured facts, and holding picture bytes in the same row would make
every lookup read them. A media or artifact entry points at where its file lives.

Two facts are stored rather than one. `ObservedAt` is when the source was read and `StoredAt` is when the row was written,
because freshness is a question about the source: a row written today from a reading a week old is stale, not fresh, and
`FreshnessPolicy` decides that at read time so a changed policy applies to what is already stored.

Database tests, both engines: `AnObservationAndAMediaEntryUnderTheSameSourceFieldsAreTwoRowsThatBothSurvive` (the case
that made the kind part of the key), `AnEntryIsFoundByItsKeyAndAReplacementDoesNotAddASecondRow` (a second save replaces rather
than adding a row beside it), `OneAccountsEntriesAreNeverFoundUnderAnotherAccountsKey`,
`CleanupTakesOnlyWhatIsPastTheCutoff`, `RevokingAnAccountRemovesItsEntriesAndNobodyElses`, and
`FreshnessIsDecidedFromWhenTheSourceWasReadNotWhenTheRowWasWritten`. Six tests, each running twice.

`ReadingCache` is the only public way in. `CacheKey` and the id-taking port are `internal`, with `InternalsVisibleTo` for the
storage implementation, the composition root and the test projects, so a caller cannot build its own key or read an entry by
id without the account scope and the freshness rule being applied. It builds the key, applies the account scope, stores a
reading and reports how old it is -
`Fresh`, `Stale` or `Expired` from the observation date - so no caller can build its own key or read an entry without asking
how old it is. Its tests use a memory store: `WhatIsWrittenIsFoundUnderTheSameKeyAndComesBackFresh`,
`AnotherAccountNeverReadsThisAccountsReading`, `AnOldReadingComesBackStaleRatherThanCurrent`,
`ACachedArtifactKeepsItsPathAndIsNotTheFacts`, and `CleanupUsesTheRetentionAndRevocationIsPerAccount`.

`RefreshWork` reads the cache for every candidate before deciding, and when the cache holds a reading that is when the source
was last read - so a caller does not have to say so, and a caller that forgot cannot make every source look never read. It
then decides one pass: which sources to fetch, which to leave and why, and for every source - fetched or not -
what the cache already holds and how much that reading can be trusted. It decides and does not fetch, so the rules can be
tested without a network and the caller keeps ownership of the reading. The order is the plan's: paused, then the failure
backoff, then the age rule, then the pass's ceiling. Tests: `RefreshWorkTests`, eight cases - a never-read source fetched
and an hour-old one not, the cached reading reported for a source that is not being fetched, a source inside its backoff
waiting with the moment it may be retried, a paused source never fetched, the run ceiling stopping the fetching while
every source still appears in the answer, a future-dated source taking the tight ceiling slot ahead of an ordinary due one, a cached reading
making a source not due when the caller says nothing, and a claimed last read outranking the cached reading.

`RefreshRunner` carries a pass out: it fetches only what the plan decided, stores what came back through `ReadingCache` so
the next pass sees it, reports a failing source instead of throwing so one broken source does not stop the others, and takes
one source's fetch through `SingleFlight` so two overlapping passes cannot spend twice on the same read. The fetch is a
function the caller supplies, which keeps this testable without a network and leaves the choice of reader where it belongs.
Tests: `RefreshRunnerTests`, four cases.

The ordering rule is one function. `RefreshPlan.OrderKey` is used by both the planner and the work pass, because the same
bug appeared twice - ordering on the raw last-read value puts a future-dated source last, while the policy calls it due.
Tests `AFutureDatedReadSortsWithTheOldestRatherThanTheNewest` and `AFutureDatedSourceTakesTheCeilingSlotAheadOfAnOrdinaryDueOne`
pin it from both sides.

`RefreshPass` is the one pass behind everything that runs a refresh: the admin route and the background worker both call it,
so "what a pass does" is written once. It plans the whole set before fetching anything, so the run's ceiling accumulates
across the sources, the day's count is the one the caller measured, and each target carries its own paused flag and failure
state - planning one target at a time reset the allowance every time and made Paused, WaitingForRetry and OverBudget
unreachable in production, which is the version this replaced.

With the switch off it reads nothing at all and deletes nothing, and it reports every source with the reason it was skipped,
because a quiet pass and a broken one look identical otherwise. `Refreshed` counts only readings that came back and were
stored; a failed fetch is counted as a failure. The day's count comes from the cache itself (`CountObservedSinceAsync`), so
it is the record of what was read rather than a second tally that could disagree. Cleanup rides with the pass: readings older
than `Refresh:RetentionDays` are removed and counted in the same report. The route `POST /api/refresh` is admin-only and
returns that per-source report; the worker is off unless `Refresh:Enabled` is true, and when it is off it logs that once and
calls nothing. Tests: `RefreshPassTests`, seventeen cases - the switch off meaning the reader is never called, a run ceiling of
one fetching once and reporting two over budget, a target inside its backoff waiting with its retry time, a paused target
never read, a failed fetch counted as a failure rather than a refresh, the day ceiling counted from reads already made, an
old reading removed and counted by the same pass, a failure recorded by one pass making the next one wait without the target
saying so, the failure count going up and back to zero without either counting as a read, a failure recorded by one path
making the other path's pass wait, a reading stored by one path spending the other path's day, and the pass reporting its
timings with one refresh per hit, a warm cache never calling the reader, a reading older than the fresh window being read again, and two passes at once
reading one source once.

`ChannelRefresh` puts the three together for one channel - the plan decides, the reader reads, the cache keeps it - so a
caller does not have to hold them in the right order, because that order is the rule. Tests: `ChannelRefreshTests`, three
cases - a channel is read once and what came back is stored, a channel already read inside its age is not read again, and a
spent day ceiling stops the read and stores nothing.

**What is still missing is the store equivalent and the caller.** Nothing in the product yet asks `ChannelRefresh` to run -
no scheduled task, no route - and there is no equivalent for the store sources, which is the next slice.

`ChannelReading` is the fetch function for a channel source: it reads the posts and
answers the source's own text, dates and pictures as JSON, with the read's coverage beside them - a read that stopped at a
ceiling is not the same fact as a channel that ended, and a payload that hid the difference would let a partial read look
complete. Nothing yet hands it to `RefreshRunner`, and no store reader has an equivalent; that wiring is the next slice.
Tests: `ChannelReadingTests`, four cases.

## What this section used to say was not built, and where each part is now

This section once read that everything durable was missing. It was true when it was written and it is not true now, and leaving it as it
was would have made this file contradict the sections below it - so here is each part, and the section that describes it:

- **The job record, with lease, cancel, progress and resume** - "The job record, with a lease that outlives the worker".
- **The structured observation and media cache, separate from artifacts** - "The structured cache, separate from artifacts".
- **The admin TTL and schedule configuration** - "The settings an admin owns, and how long a broken source waits", and "How the settings
  reach the host".
- **The source probe scheduling that uses the policy** - "When a source is due again" and "Which sources one pass actually reads".
- **Per-field freshness on stored offers** - "Per-field freshness: a side table, not columns on the offer".
- **Cleanup of stale entries** - "How old a reading may be", and the expiry the cache entries carry.

What is still genuinely open is named at the end of this file rather than here, because it is one thing rather than everything.

## A joined failure writes nothing either

The owner rule did not cover failure: the single flight completed its shared task exceptionally, so `RunAsync` never returned
an outcome on a failed fetch and every waiter landed in the runner's catch and recorded the failure - a joined failure wrote,
which is what the rule existed to prevent. The failure now travels inside `FlightOutcome` as the same exception object for
everybody, with the same `Performed` flag, so only the owner records it and a joiner reports the same message without
writing. `ASharedFailureIsRecordedOnce` asserts the store's write count is one, not only that the final count is one.

The store test forces the interleaving it claims to test: `EfContentCache` has an internal `AfterUpdateWithoutRow` hook, and
the test holds both writers there on a barrier, so both really do try to insert and one really does hit the unique key. The
caught conflict is counted (`Conflicts`) and the test asserts exactly one of them happened, so the retry path is proven to
have run rather than assumed.

## Two passes at once: one read, one write

Concurrent passes needed more than a shared fetch. Both runners took the shared answer and then each wrote the same cache
key, and `EfContentCache.SaveAsync` was a query followed by an insert - so two concurrent saves could both see no row and
race on the unique key, and the second runner could record a failure after the first had already stored a good reading.

The store's save is now an upsert: update first, insert when there is no row, and update again when the insert lost the race
on the key. That is engine-agnostic (`ExecuteUpdateAsync`, then a caught `DbUpdateException`), so both engines behave the
same without raw SQL. Test: `TwoConcurrentSavesOfOneKeyLeaveOneRow` - two saves of one key from two contexts leave one row
holding one of the two payloads, and a later save still wins. It needs a real engine, because an in-memory fake cannot
produce the constraint violation the second writer hits.

The rule at the pass is explicit rather than implied: `SingleFlight.RunAsync` now answers `FlightOutcome<T>` with
`Performed`, and only the caller that performed the read stores it and records or clears its failure state. A caller that
joined an in-flight read reports the answer, including a failure, and writes nothing. Tests:
`AJoinedReadIsStoredOnceByTheCallerThatPerformedIt` (the store is written exactly once, with no failure row, though both
passes report a refresh) and `ASharedFailureIsRecordedOnce` (one failure recorded, count one, not two). Both were checked
against a broken runner that lets the joiner write as well: the first fails with two writes.

## Two passes at once read the source once

The plan's acceptance asks for concurrent passes over the same source. `TwoPassesAtOnceOverOneSourceReadItOnce` starts two
passes over one store with one shared single flight, the reader taking fifty milliseconds so they really overlap: both plan a
read (neither can see the other's result yet, and the test asserts both decided `Refresh`), and the reader is called once.
Checked against a broken single flight that never shares a call - the test fails with two reads - so it proves the sharing
rather than the cache.

## Per-field freshness: a side table, not columns on the offer

The plan asks for price, stock, minimum order, carton quantity and tier to be independently refreshable, with field-specific
unknown and stale state. One date for the whole row would make a price read an hour ago look as old as a stock figure read
last week, so the state lives in its own table:

`OfferFieldFreshness` - `OfferId`, `Field`, `LastCheckedAt`, `ObservedAt` - with the pair of offer and field as the key, so a
field cannot hold two rows at once, and no row meaning unknown rather than stale. The state is **not** a column: it is computed
when the row is read, from the observation, the freshness policy and the clock, because a stored answer would go on saying
Fresh after the window it was written in had passed - the one direction this must never fail in. A look that produced no value
records the check with no observation and reads back Unknown. It is a side table rather than
columns on the offer because a new field then needs no migration, and the row that carries the offer's own facts stays as it
is. Migrations: `20261217052510_OfferFieldFreshness` for SQL Server and `20261217052538_OfferFieldFreshness` for PostgreSQL, each a
plain create of the table with no state column.

`IOfferFieldFreshness` is the port; `EfOfferFieldFreshness` is the write, and it is an upsert for the same reason the cache's
is - two readers can record the same pair at once, and a query followed by an insert would let both see no row and race on the
key. There is one `FreshnessState` in the product, in the domain, with Fresh, Stale, Expired and Unknown: there used to be two enums
with overlapping members, and "this field is now expired" parsed as Unknown through the refresh one, which is the wrong
direction.

The table has both a writer and a reader, and they share one identity. The writer is the offer store, on both of its write
paths - `SaveOfferAsync` and `SaveBatchAsync` after its commit and outside the block that rolls back, which a manual product entry and a
batch of pictures both come through (a recording that throws must not roll back products that are already saved, nor report a
saved batch as failed): each records `price`, `minimumOrder`, `carton`, `stock` and `tier` under `offer.OfferId`, the same string
`FindOfferAsync` and `/api/catalogue/offers/{id}` hand back, with the observation time where the offer states a value and no
observation where it does not, so a field the offer does not state reads back Unknown instead of a date somebody guessed. The
writer is a required constructor argument, not an optional one: when it defaulted to null the composition root built a store
that recorded nothing and every offer read back an empty list while every test that constructed the store by hand passed, which
is what happened twice. Removing the argument from `Program.cs` is now a compile error (checked: CS7036), and
`CatalogueCompositionTests` asks the host for `IOfferStore` and saves through it, so a writer the host does not pass fails
there. The first writer recorded under `product.ExternalId` in `BuildStorePackHandler`, a different string from the offer id, so
every row it wrote was unreachable through the offers API; it is gone, and the pack path records nothing at all, because
building a pack saves no offer and an offer id is what a freshness row is keyed on.

Which fields each path can establish: a store adapter reads `price`, the shop's stock count (`StoreProduct.Quantity`) and its
availability words from a post, and establishes nothing about minimum order, carton quantity or tier, because shops do not
publish them; the import path establishes price, minimum order, carton quantity and stock from the supplier's own row. The
freshness table records whichever of those the saved offer actually carries. Two of those fields need care rather than a null
check. The minimum order is never null, because a sale is at least one thing and the validator substitutes that floor when a
cell is empty, so `SupplierOffer.MinimumOrderSource` says whether anything stated one and an unstated minimum order records no
observation. That source is a column on the offer row (`20261217054651_OfferMinimumOrderSource` for SQL Server,
`20261217054707_OfferMinimumOrderSource` for PostgreSQL), not a value that lives only in memory: an offer is rebuilt from its
row whenever a price is appended, so a source kept out of the row made "minimum 12" read Fresh after import and Unknown after
the first revision. `APriceRevisionDoesNotUnreadTheMinimumOrder` states it, on both engines. The rule is per cell rather than
per file: a file that maps a minimum-order column still has rows whose cell is blank, and those rows state nothing. A tier is a
quantity break, not a second price kind, so a unit price beside a carton price records no tier while a band starting above one
or ending anywhere does. Which fields count as stated, and when each was observed, is
`OfferFieldReadings.Of` - a rule kept out of the store so it is testable without a database; `OfferFieldReadingsTests` states
it case by case, including an unstated minimum order and a unit price beside a carton price, and one of them fails when the rule
is mutated to observe a carton the offer does not state (checked: the mutation compiled and the test failed). `AnOffersFieldsAreFreshUnderTheIdTheOffersApiHandsBack` and
`AFieldTheOfferDoesNotStateIsUnknownRatherThanStale` then prove the rows land under that id and read back Fresh and Unknown
respectively, on both engines in the Database job (skipped without a live database, which is the local case).
The reader is `GET /api/catalogue/offers/{id}/freshness`, which returns each field's state, observation and last check. It resolves the account and answers 404 for an offer that is not this account's, the same way `/api/catalogue/offers/{id}` does.

Database tests, run twice, once per engine: a field state is recorded and read back; a row written while its reading was fresh
reads back Stale three days later and Expired ten days later, and a reading dated in the future is Expired; a look with no value
reads back Unknown; a second reading replaces the first with one row left; an offer with no rows reads empty while one offer's
fields are never another's; and two concurrent records of one pair, held on a barrier between finding no row and inserting,
leave one row with exactly one conflict retried.

This is the last schema change in SP-010. Nothing else in this milestone adds a table or a column.

## A warm cache costs nothing

The plan's acceptance for this milestone asks that a warm cache cause no repeated network. Two tests state it, and they fail
on either side of the rule: `APassOverAWarmCacheNeverCallsTheReader` runs a second pass over a source that was just read and
asserts the reader was called exactly once in total, with the pass reporting a hit and nothing spent;
`AReadingOlderThanTheFreshWindowIsReadAgain` seeds a two-day-old reading and asserts the pass reads it, so "reads nothing"
cannot satisfy the first test. Both were checked against deliberately wrong rules: making the age rule never refuse fails the
warm-cache test, and making it always refuse fails the re-read test.

## What a pass spent, and what the cache answered

The plan asks for timings and hit and refresh ratios to be logged. Each fetch is now timed with the pass's clock, so a
source the cache answered carries no duration and a source that was read carries the real one; the report adds them up and
counts hits (sources the cache answered inside their minimum age) against refreshes. `RefreshToHitRatio` is refreshes per
hit, and zero when nothing was refreshed, which is a real answer for a pass of pure hits rather than an error. The worker's
log line carries the refreshed count, the hits, the failures, the cleanup count, the elapsed milliseconds and the ratio;
`POST /api/refresh` returns the same numbers, with a duration per source. Test:
`APassReportsItsTimingsAndItsHitsAgainstItsRefreshes`. It drives the pass's clock: every timestamp it hands out is five
seconds later than the last, so two reads must add up to exactly ten seconds, each read is five, and the source the cache
answered contributes exactly zero. Two refreshes against one hit must read 2.0. Both numbers were checked against a
deliberately wrong implementation: a hardcoded ratio of 1.0 fails the test (expected 2, actual 1) and a hit carrying a
fabricated five-second duration fails it too (expected ten seconds, actual fifteen).

## What the real-store run found in the store reader

Pointing the product's own CLI at a real public shop (chubbiesshorts.com, Shopify, free path only) built a 294-product,
99-page pack with 292 images and zero prices. Three defects, all fixed here:

- `offers` was read only when it is a JSON object. Shopify emits the schema.org array form, so every product landed with no
  price and nothing was even rejected. The reader now takes the object form or the array, and the first offer that states a
  price - an array may lead with a variant that states none.
- A missing currency was defaulted to EGP, which would put Egyptian pounds on a foreign shop's figure. The amount is kept and
  the currency is null, which is what `Money` models it for.
- Only `/sitemap.xml`, `/sitemap_index.xml` and `/sitemap-products.xml` were read and an index was never followed, so
  allbirds.com and glossier.com read as empty shops - the index shape is the normal one. One level of index is followed now,
  up to eight child sitemaps, and `SourceNotice` carries how many sitemaps were opened and whether the cap stopped the read.

Two more defects came out of re-running the two shops that had failed:
- a sitemap is XML, so a child URL in an index arrives as `sitemap_products_1.xml?from=...&amp;to=...`. The loc values were
  never decoded, so the child address was not the one the shop answers, and requiring a plain `.xml` ending missed it too.
  Both are fixed: locs are decoded and a child is any URL that mentions a sitemap and a `.xml`.
- with both fixed, allbirds.com reads 28 products, 28 named, 28 priced, 28 pictures, none failed; glossier.com reads 16
  products, all named and priced, but only 1 picture, which is a separate finding about its images.

A third finding from the same shop: glossier.com publishes the same Shopify stand-in graphic
(`.../cdn/shopifycloud/storefront/assets/no-image-2048-....gif`) as its `image` for every product sampled. The reader was
faithful and the pack attached it as if it were a photograph. A placeholder is now treated as no picture - a shop that states
a stand-in has stated no photograph - so glossier re-reads as 15 products, 15 priced, 0 pictures, which is the honest result,
while a real image URL is kept.

Re-run of chubbiesshorts.com on the tip that carries the placeholder rule, to check the rule did not touch real pictures:
products=294 posts=294 named=294 priced=294 duplicates=0 pictures=292 failed=1 - identical to the run before it, so the
placeholder rule removes only a shop's stand-in graphic.

Tests: `CustomStoreJsonLdTests`, eight cases - the array form yields price and currency, an array leading with an unpriced
offer still finds the priced one, a price with no currency keeps its amount with no currency, an index is followed one
level with the sitemap count recorded, an index whose children carry a query string is still followed, an index with more
children than the cap reads eight, sets the cap flag and reports the notice as partial, a shop's placeholder image is treated
as no picture, and a real image is kept. The fixtures use invented product data in the real shapes; the repository is public, so
no supplier content is committed.

## Which sources a pass may read

That rule lived inside the host, where nothing could test it. It is now `RefreshTargetList.From(entries, now)`, a function
over directory entries: a hidden supplier contributes nothing, a denied source is not a target at all (the directory has
already decided, and a pass would only restate it), a paused source is a target marked paused so the operator sees the
difference between "switched off" and "never listed", a source kind the channel reader cannot read is skipped, a handle that
cannot be parsed is skipped, and every channel of a supplier is its own target. `RefreshTargets` in the host now only holds
the directory lookup. Tests: `RefreshTargetListTests`, ten cases, one per rule - the last three added when revocation and expiry joined the states a pass refuses.

## The failure record, and what the day's ceiling counts

Two states the pass could decide but the wiring could not reach, both now closed without a schema change.

**A failure is recorded by the runner, not asked of the caller.** `RefreshRunner` writes a failure record when a fetch
throws (`ReadingCache.RecordFailureAsync`, which counts up and keeps the reason) and clears it when a fetch works
(`ClearFailureAsync`, which writes zero so "healthy since the last failure" stays distinguishable from "nothing known").
`RefreshPass` reads that record back for every target, under the same identity it plans with, and only takes a target's own
numbers when it carries them. So a source that failed is not read again inside its backoff because the product remembers
the failure, not because a test handed the target a count. The record is a `CacheKind.Failure` entry rather than a new
column: it is keyed by exactly the identity of the reading it stands in for, so it needs no migration, and the retention
cleanup removes a failure older than the window, by which point the longest backoff has expired anyway.

**The day is UTC, like the clock that reports it.** `RefreshRun.NowAsync` derives the cutoff as
`new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero)` rather than `now.Date`: the latter is a `DateTime` with no offset,
and comparing it to a `DateTimeOffset` reads it as the host's local midnight, so on a host east or west of UTC the day's
ceiling would start at a different instant than the readings it counts were stamped with. The database fixture was wrong
for the same reason and is fixed with it: both observations now sit inside the day and close to the clock, and the media row
sits inside the retention window but outside today, so the three-day count of three out of four rows is what proves the kind
filter rather than the day window.

**The day's ceiling counts readings, not rows.** `CountObservedSinceAsync` now counts only `CacheKind.Observations`. A
media file or an artifact written today is not a read of a source; counting it would spend the day's allowance on something
that never read anything.

## One identity per source, whatever triggered the read

The account is part of the cache key, and the two ways into a pass used to pass their own: `"on-demand"` from the admin
route, `"scheduled"` from the worker. So a reading or a failure recorded by one was invisible to the other - the backoff
never carried across, and the day's ceiling was counted twice, once per path, which is exactly the state the failure record
had just made reachable. Both now run through `RefreshRun.NowAsync`, which derives the identity and the day's count once:
`RefreshIdentity.Directory` is one value for directory-sourced refreshes (there is one supplier directory and one record of
what has been read from it), and `RefreshPass.RunAsync` takes that value rather than five strings a caller could get wrong.
Two call sites building their own arguments is what caused this, so there is now one call site.

Tests: `WhatOnePathRecordsTheOtherPathPlansFrom` (two passes over one store, each with its own cache object as the product
has them: a failure recorded by the first makes the second report `WaitingForRetry` with the source read once in total) and
`AReadingStoredByOnePathCountsAgainstTheOtherPathsDayCeiling` (a pass whose day ceiling is one stores a reading, and the
other pass reports `OverBudget` with the day's count read back as one).

Tests: `AFailureRecordedByOnePassMakesTheNextPassWaitWithoutTheTargetSayingSo` (a failing pass, then a second pass whose
target carries no failure state: the source is read once in total and the second pass reports `WaitingForRetry`),
`AFailureIsCountedUpASuccessSetsItBackToZeroAndNeitherCountsAsARead`, and
`CountingTodaysReadingsIsWhatTheDailyCeilingIsMeasuredFrom` (database, both engines: a media entry stored today does not
change the count).

## A build with no stated window was accepted and then died in the worker

Found by the isolation test in the pack suite, which posts a build request with no window at all - and reported it as a build that never
finished, three runs running, before the cause was read out of the log.

The route normalises a missing window through `PackLimits.TryNormalise` and accepts the request, then writes the request it received into
the queue. `BuildJobRunner` read the same missing window as zero and normalised again, and zero is refused with the one-to-365 sentence,
so the job failed in the worker with a message about the merchant's request that the merchant had never made. The route's in-process path
was never affected, because it hands over the already-normalised window; only the queued path, which is the one a deployment runs, was
wrong.

The fix is one line and it is about which rule applies rather than about the number: the runner passes the window through as it arrived -
null - and `TryNormalise` answers the default, exactly as it did at the route. Two paths, one function, one answer. A regression test would
have to be a build that completes without a window, and the isolation test is that test, so its request stays as it is: giving it an
explicit window would hide the mismatch it exists to catch.

## A post that disappears from a source

A fresh read is compared with the reading it replaces. `WithdrawnPosts.FactsOf` reads the facts out of a stored payload -
whether the read claims the whole history, its coverage, and the post ids it holds - and `WithdrawnPosts.Between` answers
which posts the previous reading held and the new one does not. Both readings must be complete: a read that stopped at a
ceiling, or one that failed part of the way, withdraws nothing, because a source we did not finish reading says nothing about
what was taken down. `RefreshRunner` does the comparison before it stores the new reading and records the result as a cache
entry of kind `Withdrawn`, so the evidence sits beside the readings it came from and expires with them, and the pass result
carries the count.

`WithdrawnPostsTests` covers the comparison, the two reads that must produce nothing, a missing reading, a payload that is not
a reading, and the runner itself: two real passes through `RefreshRunner`, the second returning one of the two posts, with the
missing one recorded. Weakening the completeness rule to "always complete" fails the capped and partial cases (checked: the
mutation compiled and both tests failed).

What this record does not do, by design: it does not remove a row from a pack. The build does that through `WithdrawnRows.Between`,
which reads the pack summary rather than this entry - see "Two comparisons, and which one decides a pack" at the end of this file.

## The withdrawal signal, which this milestone was waiting on

A refresh exists so that the previous reading can be compared with the next one, and until now nothing did the comparing:
`OfferValidation` took a `withdrawn` input and no caller passed it. The comparison is `WithdrawnRows.Between`, and it sits in the
build path rather than in the refresh worker, because that is where the previous summary is already read for the cache probe. Its
three refusals are the part that matters: a row outside the window the new read covered, a read that stopped at a ceiling or lost
a page, and a summary written before rows carried their publication date all compare with nothing rather than turning "we did not
look" into "it is gone".

## Two comparisons, and which one decides a pack

There are two withdrawal comparisons in the product now, and a reader who finds both should not have to work out which one matters.

`WithdrawnPosts.Between` is this milestone's: it compares two stored channel readings, and `RefreshRunner` records the post ids that
went missing as a cache entry of kind `Withdrawn`, with the count on the pass. It is evidence about a source, kept beside the readings
it came from, and it is what tells an operator that a supplier took something down.

`WithdrawnRows.Between` is the build's: it compares the summary of the pack it is about to replace with the rows it just read, and its
answer is what leaves the buyer's files. That one decides a pack, and only that one does. They are not the same pipeline - the refresh
runs under the refresh identity, the build under the pack cache's key - and they are deliberately not wired together: joining them means
the build looking up the refresh's entry by an identity it does not otherwise know, which is a coupling that would have to be justified
by a case the two records disagree. No such case has appeared.

## The two picture clauses, which this file had not named

The acceptance line asks that an unchanged picture is reused and a changed one is reprocessed, and the tests for both live outside this
file's sections, so they are named here rather than left to be found:
`PictureReuseTests.ASecondBuildOfTheSameAddressMakesNoPictureRequestAtAll` and
`PictureReuseTests.AChangedAddressCostsExactlyOneRequestAndReplacesTheStoredPicture`, both in the CI database job on both engines. With
them, every clause of the acceptance line has a test that ran: concurrent passes over one source, the lease that outlives a worker, the
warm cache that makes no request, a changed price beside an unchanged picture, revisions that keep an old currency and tier, an expired
reading and a failed source, a changed picture reprocessed, cross-account and hidden-supplier denial, the timings and the hit ratio on a
pass, and a schedule an admin owns with paused sources never fetched.
