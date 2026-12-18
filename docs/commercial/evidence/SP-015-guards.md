# SP-015 - the architecture guards, read one at a time

The architecture suite is the only place a rule about the shape of this repository is checked, and a guard that cannot see
what it guards is worse than no guard: it reports a green build about a fact nobody holds. This file reads each guard and
answers the same three questions - what does it claim, what does it actually read, and would it fail if that thing were
wrong - and records the mutation that proved the answer. Where a guard is sound it is written down as sound rather than
changed for the sake of a change.

Case counts are each file's own `[Fact]` count, printed by `tools/test-inventory.sh`, not counted by eye.

All six guards in the suite were read. Every one of them was missing something it claimed to check, and the two worst
findings were in the repository rather than in a test: a third of each engine's migrations sat in a folder the parity
check never opened, and the ledger carried a case count for a file it did not describe. Both are fixed, and the sections
below say what each guard reads now and which mutation proves it fails.

## ShellCoverageTests, seven cases

### What it claims

Every screen belongs to exactly one of the three surfaces, every shell has screens in it, the empty path belongs to one
shell that has a screen for it, no shell's navigation offers another shell's screens or a path that is not a screen, and
the capture job opens every screen.

### What it read before this pass

Four holes, each one a claim that was true of the file as written and would not have been true of a file that broke it:

1. A screen written with `component:` instead of `loadComponent:` was classified as a shell parent and then skipped by
   every check below it: it never had to carry a shell and never had to appear in the capture list. Worse, it reset the
   parent for every route after it, so a screen below it was attributed to the wrong shell.
2. The shell a screen belongs to was read from the screen's own `data: { shell }` label and never from the block it is
   nested in. The label and the structure are two facts, and only the label was checked: a screen copied into another
   shell's children and left with its old label passed everything.
3. The capture list was checked one way only. A screen missing from it failed, but an entry for a path the router no
   longer has passed - and that entry follows the `**` redirect to `/`, so the job photographs the wrong screen while
   passing every check it makes about the picture (an outlet with text in it, images that loaded, no sideways scroll).
4. The navigation guard read each item's `path` and ignored its `matches`, which is the field `activePath` uses to decide
   which item is lit. A match pointing at a path with no screen, and a link whose own path is missing from its own
   matches, both passed.

### What it reads now

What a route *is* comes from its shape: a route that declares `children:` mounts a shell, a route that names a component
is a screen, a route that only redirects is neither, and any other shape fails as one this suite cannot classify. Each
screen is then held against the shell it is nested under, not the one it claims. The capture list is read in both
directions, with the query string dropped because a query is a state of a screen rather than another screen. The
navigation guard reads the path and the matches, and both are held against the screens that exist.

### The mutations that prove it

Each mutation was made in the router, the capture script or the navigation file, the named check was run, and the file was
reverted. Every one failed, and failed naming the thing it was given:

| Mutation | Check | What it said |
|---|---|---|
| A screen added as `{ path: 'probe', component: ProbePage }` with no shell label | `EveryRouteBelongsToExactlyOneShell` | routes that belong to no shell: /probe |
| An admin screen's label changed from `admin` to `trader` | `EveryRouteBelongsToExactlyOneShell` | /admin/quality declares the trader shell but is nested under the admin shell |
| A capture added for `/admin/ghost` | `EveryCaptureIsAScreen` | captures of paths the router has no screen for: /admin/ghost |
| A nav item's match changed to `/admin/email/template-old` | `NoShellOffersAnotherShellsScreen` | navigation that lights on a path with no screen |
| A trader item's matches changed from `/results` to `/suppliers` | `NoShellOffersAnotherShellsScreen` | navigation items whose own path never lights them |
| A route added with no component, no children and no redirect | `EveryRouteIsAShellAScreenOrARedirect` | routes that are neither a shell, a screen nor a redirect |

### What is sound and left alone

The empty-path rule, the "no routes were found, so this check proved nothing" assertion on every check that reads a
list, and the two-way shell claim. A route that pulled in a second router file with `loadChildren` would be an
unrecognised shape and fail rather than slip through; there is one router file and this suite reads it by name.

### What this does not cover

Nothing here says a screen *works*: the capture job proves a picture exists and that its outlet drew something, and the
browser walks prove a journey. A screen can belong to the right shell, be photographed, and still be wrong - that is what
the reads in `evidence/SP-015-captures.md` are for.

## MigrationParityTests, five cases

### What it claims

Every migration in one engine has one with the same name in the other, and each has the designer file EF needs.

### What it read before this pass

Three holes, and the first one is not hypothetical:

1. It read one folder per engine, named in the test: `src/SanfBox.Infrastructure/Migrations/{SqlServer,Postgres}`.
   The repository has two such folders. The second, `src/SanfBox.Infrastructure/SanfBox/Infrastructure/Migrations/`,
   holds fifteen migrations per engine - a third of each engine's forty-five - and it is tracked, compiled into the same
   assembly and found by EF like the rest. A migration added for one engine only, in that half, passed the build. The
   guard could not see a third of what it guards.
2. The id EF records in `__EFMigrationsHistory` is the `[Migration("...")]` attribute inside the designer file, never the
   file name. Nothing compared the two, so a renamed migration file keeps its old id and the folder stops describing what
   runs.
3. The designer's `[DbContext(typeof(...))]` was never read either. A Postgres migration carrying the SQL Server context
   is a change Postgres never gets, while every test that applies migrations to SQL Server still passes.

### What it reads now

The folders are found by shape rather than named: every directory under `src/` whose parent is called `Migrations`, and
the engine set has to be exactly the two engines. Parity is checked across the union of an engine's folders, so a
migration in either folder counts. The pair is compared by name and by order - the same names sorted by stamp have to be
the same sequence on both engines, because a change that depends on an earlier one runs before it on one engine and after
it on the other. Each migration's designer has to exist, carry the id its file name says, and name its own engine's
context. And every file under `src/` that declares itself a migration (`class X : Migration`) has to be inside a folder
this suite reads, so a third location cannot appear unseen.

### The mutations that prove it

| Mutation | Check | What it said |
|---|---|---|
| A migration added for SQL Server only, in the second folder | `EveryMigrationExistsForBothEngines` | SQL Server only: Probe |
| A migration whose designer carries an older id | `EveryMigrationIdMatchesItsFileName` | carries the id 20261218000001_SomeOlderName |
| A Postgres migration written against `SqlServerSanfBoxDbContext` | `EveryMigrationTargetsItsEnginesContext` | is written against SqlServerSanfBoxDbContext |
| Two migrations stamped in opposite orders on the two engines | `EveryMigrationExistsForBothEngines` | the two engines apply the same migrations in a different order |
| A migration in `src/SanfBox.Infrastructure/StrayMigration/` | `EveryMigrationIsInAFolderThisSuiteReads` | migrations in a folder nothing here reads |
| A migration with its designer file removed | `EveryMigrationHasItsDesignerFile` | migrations without their designer file |

### Sound and left alone

The designer-file check and the "no migrations were found" assertion on each engine. The engine set is asserted rather
than derived from whatever exists, so a third engine's folder cannot be added and left unchecked.

### Recorded, and then changed

The migrations lived in two folders, which is where they were generated rather than a decision: thirty per engine in
`Migrations/` and fifteen in the nested path. Both were compiled and both were applied, and the two engines' forty-five
sorted to the same order, which is why the suite stayed green while a third of the migrations sat where nothing expected
them.

They were consolidated in the same pass that fixed the namespace check below, because that check began reading the
block-scoped namespace form the migration files are written in and named all sixty-three of them as offenders. The fix
was to move the files rather than to rename their namespaces: `git mv` into `Migrations/<Engine>/`, no content changed,
so the namespaces, the class names and the project are the same and the compiled assembly is identical. EF finds a
migration by type rather than by path, so where the file sits cannot change what is applied.

The stamps themselves differ between engines by seconds for every pair, because each engine's history was generated in
its own run. That is why the check compares the order of the names rather than the stamps: requiring equal stamps would
be a rule the migrations never followed, and a rule that fails on a repository that works is the wrong rule.

## PdfWorkerBoundaryTests, three cases

### What it claims

No assembly outside the API links the PDF parser; the only `IPdfTextSource` is one that starts a child process rather than
parsing in place; and the parser's entry point has exactly one caller, the dispatch at startup.

### What it read before this pass

1. Two assemblies, `SanfBox.Infrastructure` and `SanfBox.Api`, named in the test - while the interface it looks for is
   declared in `SanfBox.Application`, and the output beside the test holds `SanfBox.Domain` and `SanfBox.Cli` as well. An
   implementation added in the assembly that owns the interface, which is where somebody would put one, was invisible.
2. The caller check read the API module only, and matched the method name `Run` exactly. A second dispatch method on the
   same type - `RunAsync`, say - would not have been seen, and neither would a caller in another assembly.
3. The first test's name said "the assembly a request path runs in", and it read Infrastructure. The file's own comment
   says the API is the assembly a request path runs in and that it does link the parser, so the name asserted something
   the file itself calls false.
4. The implementation's assembly was collected and never asserted, so an implementation in any scanned assembly passed as
   long as it was the only one and was named `PdfWorkerTextSource`.

### What it reads now

Every production assembly beside the test assembly, with the test assemblies excluded and the five that must exist
asserted. No assembly but the API links the parser, and the API is asserted to link it - so a scan that could not see an
assembly reference at all would fail rather than pass quietly. Exactly one `IPdfTextSource` is declared and exactly one
type implements it, in Infrastructure, named `PdfWorkerTextSource`, with a process launch in its body and no
`PdfDocument`. Every method on a type named `PdfWorker` whose name begins with `Run` has exactly one caller, and that
caller is the entry point.

### The mutations that prove it

| Mutation | Check | What it said |
|---|---|---|
| A second text source added to `SanfBox.Application` | `TheReadersOnlyTextSourceIsTheOneThatStartsAChildProcess` | the collection contained 2 items |
| A second caller of `PdfWorker.Run`, in the API | `TheParsersEntryPointHasExactlyOneCallerAndItIsTheStartupDispatch` | the collection contained 2 items |
| `PdfPig` referenced and used from Infrastructure | `NoAssemblyButTheApiLinksThePdfParser` | SanfBox.Infrastructure links UglyToad.PdfPig |

Each mutation was made in source, the architecture project was rebuilt, the named check was run, and the source was
reverted.

### Sound and left alone

The body scan of the single implementation - every method of the type, not only `ReadAsync` - and the requirement that
its body names `System.Diagnostics.Process` and no `PdfDocument`. The boundary is composed rather than asserted in one
place: Infrastructure cannot reach the parser because it does not link it, and the only thing that does is the API, whose
one entry point is the dispatch.

### Recorded, not changed

The stronger form of this boundary - a worker assembly of its own, so the API process never loads the parser - is a
deployment decision and is recorded in `evidence/SP-005-import.md`. PdfPig 0.1.16 is used knowingly, with two published
advisories against it, which is the reason the parser is contained at all.

These three read the assemblies built beside the test assembly rather than the sources, so they prove what the last build
produced. CI builds the solution and then tests it with `--no-build`, which is the order that makes them mean anything; a
run against a stale output would describe an assembly nobody is shipping. That was observed here: after a mutation was
reverted, the stale `SanfBox.Infrastructure.dll` still held the parser and the check failed until the project was rebuilt.

## LayeringTests, eight cases

### What it claims

Domain depends on nothing else in the solution; Application depends on Domain and nothing else of ours; Infrastructure
never references a host; the solution has exactly five projects and nothing else is one; both engines' migrations live
inside the one Infrastructure project; the two hosts do not reference each other; no production assembly references a
test project; and a file's namespace matches the folder it lives in.

### What it read before this pass

1. The namespace check parsed one form: `namespace X;` on a single line. The EF migration files are written as blocks -
   `namespace X` with the brace on the next line - so not one of them was read, and a file it could not parse was
   skipped rather than reported. That is the check failing open on exactly the files most likely to be wrong, and it is
   why the misplaced migrations below went unnoticed by it.
2. The migrations rule asserted that the canonical folders exist and that no `*Migrations*.csproj` exists. Both were
   true while a second migrations tree sat inside the same project, so the sentence was true and the repository was not
   what it described.

### What it reads now

Both namespace forms, with a file that declares none treated as an offender rather than a skip - the one exemption being
a host's own `Program.cs`, where top-level statements are the global namespace by design. And every
`Migrations/<engine>` folder under `src/` has to be inside `src/SanfBox.Infrastructure/Migrations`.

Reading the block form named sixty-three files at once: the migrations generated into the nested path declared
`SanfBox.Infrastructure.Migrations.<Engine>`, which is not the namespace their folder spelled. They were moved into
`Migrations/<Engine>/` rather than renamed, because moving changes no namespace, no class name and no project - the
compiled assembly is identical - while renaming would have written the duplicated segment into the type names.

### The mutations that prove it

| Mutation | Check | What it said |
|---|---|---|
| A migration's block-scoped namespace changed to the other engine's | `NamespacesMatchTheFoldersTheyLiveIn` | declares SanfBox.Infrastructure.Migrations.SqlServer, expected ...Postgres |
| A file added under Domain with no namespace at all | `NamespacesMatchTheFoldersTheyLiveIn` | declares no namespace, expected SanfBox.Domain |
| A `Migrations/Postgres` folder created under the API project | `BothEnginesMigrationsLiveInsideTheOneInfrastructureProject` | migration folders outside the Infrastructure project's Migrations folder |

### Sound and left alone

The five reference rules, each reading the built assemblies' direct references, which is the only way a project
reference can exist. The project-count rule is what keeps the hardcoded five-assembly list honest: a sixth project fails
there before any list here can go stale. The two-hosts rule and the test-reference rule read the same references and are
sound as written.

### Recorded, not changed

`Migrations/SqlServer/` holds two model snapshots: `SqlServerSanfBoxDbContextModelSnapshot` and a generic
`SanfBoxDbContextModelSnapshot` whose `[DbContext]` names the abstract base class. EF picks a snapshot by context type,
so the generic one is inert - it belongs to no context that can be scaffolded. It is left where it is; deleting it is a
separate question from whether the layering holds, and nothing reads it.

## EvidenceCountTests, three cases

### What it claims

No test total is quoted anywhere it cannot be checked; every per-file case count quoted in a document matches the file it
names; and every quoted cache-key part count matches the code.

### What it read before this pass

1. The per-file count check read `docs/commercial/evidence/*.md` only. The ledger quotes counts too, and one of them was
   wrong: the SP-003 record gave `ContactValueTests` a count of twenty-four cases across the five kinds and the empty
   value. The file has one `[Fact]` and eight `[Theory]` methods carrying twenty-two rows, so twenty-three executed cases,
   and the number in the ledger matched neither unit. Nothing looked at it for days, because the one file the rule did not
   read was the file it was wrong in.
2. The file lookup took the first match by name. Two test files sharing a name would have had every claim about that
   name checked against whichever came first, so a count could pass by being right about the wrong file.

### What it reads now

Every document a claim can live in - the evidence files and the ledger - through the same helper the cache-key rule
already used. A name that matches more than one test file fails as ambiguous rather than being resolved silently, and a
name that matches none still fails as naming something nobody can run. The ledger's "24 cases" is gone; the sentence
points at the evidence file, which is where counts are quoted in the unit this rule counts.

### The mutations that prove it

| Mutation | Check | What it said |
|---|---|---|
| `LayeringTests` quoted as seven cases in the ledger | `EveryQuotedTestCountMatchesTheFileItNames` | PILOT-EXECUTION.md: LayeringTests says seven (7), the file has 8 |
| A copy of `LayeringTests.cs` placed in the unit project, with the same claim | `EveryQuotedTestCountMatchesTheFileItNames` | LayeringTests is quoted and 2 test files are called that |
| "1,212 tests in the suite" added to the ledger | `TheLedgerQuotesNoTestTotalsItCannotCheck` | the ledger quotes test totals nothing checks |

### Sound and left alone

The totals rule, which reads the ledger for every shape a total takes and has caught four of them before. Its message
prints the match, and a comma-grouped total is caught as its trailing digits - "1,212 tests" comes back as "212 tests" -
which is a message worth improving and not a hole: the build fails either way. The cache-key rule reads the one array in
`CacheKey.cs` and every "N parts" sentence in both kinds of document.

### Recorded, not changed

The unit of a count here is the file's `[Fact]` count, which is what `tools/test-inventory.sh` prints and what the
evidence files quote. Theory rows are not counted, deliberately: they are not a number the files quote, and a rule that
mixed the two units would make one of them wrong. That is why the ledger's "24 cases" was a claim about executed cases
in a file where every other count is about facts - two units for one word, which is how it stayed wrong.

## LedgerCountTests, one case

### What it claims

The ledger's summary line counts the acceptance rows, and its id lists name the same milestones the rows do.

### What it read before this pass

1. It resolved a milestone's state as the last row for that id in the whole file, which is right only while the
   acceptance ledger is the last table. A row written below the summary would have been the state the guard believed
   while a reader stopped at the summary - the same split the file was fixed for, in the other direction, and nothing
   checked it.
2. A second row for one milestone inside the same table was invisible. The rule takes the last one, the id count stays
   at fifteen, and the table says two things about one milestone while every assertion passes.

### What it reads now

Both, as assertions on the record rather than on a sentence. Every table in the ledger states each milestone at most
once, and no milestone row appears below the summary paragraph.

### The mutations that prove it

| Mutation | Check | What it said |
|---|---|---|
| The SP-010 acceptance row duplicated in the same table | `TheSummaryLineCountsTheAcceptanceRows` | a table states the same milestone more than once: SP-010 |
| An existing milestone stated again below the summary | `TheSummaryLineCountsTheAcceptanceRows` | milestone rows below the summary line: SP-010 |
| The summary's DONE_OUR_SIDE count moved from 7 to 8 | `TheSummaryLineCountsTheAcceptanceRows` | the summary says 8 rows are DONE_OUR_SIDE; the acceptance rows say 7 |
| The SP-014 acceptance row moved from PARTIAL to DONE_OUR_SIDE | `TheSummaryLineCountsTheAcceptanceRows` | the summary says 7 rows are DONE_OUR_SIDE; the acceptance rows say 8 |

A fifth edit was tried and passed, which is the guard working rather than failing: the same change made to SP-014's row
in the earlier table changed nothing, because that table is history and the last row for an id is the state. The rule
that makes the historical table harmless is the rule that needed the two assertions above to keep it safe.

### Sound and left alone

The count-and-id comparison for all five states, read from the summary paragraph by position, and the fifteen-row
assertion that makes a missing or renamed milestone fail rather than pass quietly. The summary paragraph is found by the
phrase that introduces it, which is the one string this file depends on; changing that phrase fails the check loudly
rather than silently.
