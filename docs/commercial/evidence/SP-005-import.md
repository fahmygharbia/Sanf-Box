# SP-005 — Direct input and file import

Status: DONE_OUR_SIDE. Everything below is built and the tests named here ran, including the two clauses this file
carried as open last: route-level isolation over HTTP, and a supplier whose only input is a file published as a package.
Both are green in run 50345941848 step 10. The database tests for the import store run in the CI database job.

## What exists

- **One mapping and one set of row rules for every file type.** `src/SanfBox.Domain/Importing/ImportMapping.cs` maps
  a header to a field with Arabic and English aliases, reports two columns that mean one field as an ambiguity and
  uses neither, reports an unknown column and ignores it, and keeps every column at its index in the file. Header
  normalisation removes spacing, a tatweel and the zero-width marks a real Arabic file carries, and the alias table
  is normalised with the same function, so a multi-word header cannot silently mean nothing.
  `ImportValidator.cs` reads Arabic-Indic digits and a thousands comma, and reports a missing name, a negative
  number, a number that is not one, a currency that is not a three-letter code, and a units-per-carton that is not a
  whole number above zero, each with its row and field. A field the file does not state stays unknown.
- **Readers** (`src/SanfBox.Infrastructure/Importing/`): CSV with quoted fields, doubled quotes, a byte-order mark,
  a `sep=` line and the delimiter the file actually uses; XLSX reading the first sheet with gaps kept in place,
  refusing a cell that holds a formula with no stored value instead of evaluating it, and refusing a workbook that
  carries a macro part even when its name says xlsx; DOCX reading the first table with a merged cell repeated on
  every row it spans, refusing a document with no table rather than reading prose as rows; PDF reading its text
  layer, with the header line deciding the columns.
- **The PDF parser is contained** (see the section below), so a PDF that kills the parser becomes a refused file
  rather than a dead API.
- **Caps** (`ImportLimits`): bytes, rows, columns, cell length, pages. An oversized file is refused whole, never
  truncated.
- **The record** (`src/SanfBox.Domain/Importing/ImportRun.cs`, `Persistence/EfImportStore.cs`, table `ImportRuns`
  with a unique `(AccountId, Digest)`): whose file it is, its supplier, its kind, its digest, where its bytes are
  kept, what came of reading it, and how many rows a commit wrote. Bytes are stored under a name made from the
  account and the digest, never the uploader's file name, and a path read back must sit inside the account's folder.
- **The service** (`src/SanfBox.Application/Importing/ImportService.cs`): the same bytes twice answer with the
  existing record and re-read the kept bytes; commit writes offers from the kept bytes, appending a revision to an
  existing offer and never rewriting one; a run already committed answers with its record and writes nothing; a file
  with no supplier is not turned into offers; another account's import id is not found.
- **Manual product entry** (`ImportService.CreateManualAsync`, `POST /api/imports/products`): the values an operator
  types go through the same mapping and the same row rules a file does, so a typed price is refused for the same
  reasons a spreadsheet price is. A product with no supplier is refused, because an offer without a supplier is not a
  fact about anybody. The optional picture is checked by its own bytes (JPG/PNG/WebP, 8 MiB), kept like an import's
  bytes, and recorded as `image` evidence on the offer with `FieldSource.Manual` and the note that a person chose it.
- **A batch of pictures** (`CreateFromPicturesAsync`, `POST /api/imports/pictures`): each picture becomes a product
  whose name comes from its file name and is stored with `titleInferred: true`, because a file name is not a
  supplier's title; each keeps its own bytes and its own evidence; a file that is not a picture is reported and
  skipped while the rest of the batch goes in; the batch is recorded as one committed run of kind `Image`.
- **Routes**: `POST /api/imports` (preview), `POST /api/imports/{id}/commit`, `GET /api/imports`,
  `POST /api/imports/products` (manual entry with an optional picture), `POST /api/imports/pictures` (a picture
  batch), all account-scoped, with the upload ceiling described below.
- **Migrations**: `20261216181039_ImportRuns` (SqlServer) and `20261216181111_ImportRuns` (Postgres). Generated, not
  applied anywhere from this machine.

## Acceptance list, as tests

| Acceptance item | Where it stands |
|---|---|
| Supplier with direct XLSX only | `ImportReaderTests.ADirectXlsxWithArabicHeadersReadsIntoRows`, through mapping and validation to two priced rows |
| PDF, text layer | `PdfWorkerTests.ARealPdfIsReadByTheRealWorkerThroughItsOwnProcess` reads a generated PDF through the child process and gets a sheet with headers and rows |
| PDF, scan | `ScannedPdfTests.APdfThatIsOnlyAPictureIsReadByTheWorkerThroughOcr` renders three lines onto a JPEG, wraps it in a PDF with no text layer, reads it through the worker and asserts the OCR text carries a word from the picture. It skips with a reason where tesseract is not installed |
| DOCX and image batch | DOCX table is tested, including a merged cell. A batch of pictures is built and tested: `ImportServiceTests.ABatchOfPicturesBecomesProductsWithInferredTitlesAndTheBadFileIsSkipped` (two pictures in, a text file skipped and reported, one committed run of kind Image, two offers and two evidence rows) |
| Manual SKU/category/import price tier | `ImportServiceTests.AManualProductGoesThroughTheSameRulesAFileDoes` (SKU, approved category, unit price, carton units and minimum order all land on the offer, and a typed non-number is refused with `bad-number`), `AManualProductWithNoSupplierIsRefusedBecauseAnOfferBelongsToSomeone`, `APictureThatIsNotAPictureIsRefusedWhileTheProductStays`, `ARealPictureIsKeptAndRecordedAsEvidenceOnTheOffer` |
| Ambiguous header | `ImportMappingTests.TwoColumnsThatMeanOneFieldAreReportedAndNeitherOfThemIsUsed` |
| Malformed and excess input | `ImportFileKindTests` (unknown kind, no name, macro by name), `ImportReaderTests.AFileWithMoreRowsThanTheCapIsRefusedWholeRatherThanCut`, `ImportUploadLimitTests` (declared oversize refused unread, chunked oversize stopped at the cap, exactly-at-cap accepted) |
| Formula and macro never executed | `ImportReaderTests.ACellHoldingAFormulaAndNoStoredValueIsReportedAndNeverEvaluated`, `AWorkbookThatCarriesAMacroPartIsRefusedEvenWhenItsNameSaysXlsx` |
| Repeated file idempotency | `ImportServiceTests.TheSameFileTwiceIsOneImportAndTheSecondAnswerSaysSo`, `ReplayingACommitOfTheSameRunWritesNothingAndKeepsTheRevisionCount`, `ImportDatabaseTests.TheSameDigestCannotBecomeTwoRunsForOneAccount` |
| Isolation and permission | `ImportDatabaseTests` (two accounts hold the same digest and see only their own; a commit cannot be made from another account), `ImportServiceTests.AnotherAccountsImportIsNotFoundRatherThanRefused`, and over HTTP `AnotherAccountCannotCommitAnImportItDoesNotOwn`, which posts a preview as the owner and has a second account refused 404 on the commit |
| No Telegram link needed | The whole path takes a file; nothing asks for a handle |

## The PDF parser, and why it is contained rather than trusted

PdfPig 0.1.16 carries two published high-severity advisories, both describing uncontrolled recursion that ends the
process:

- **GHSA-5h2j-f7p2-ffcx / CVE-2026-150677** — uncontrolled recursion via optional-content structures.
- **GHSA-p7c2-wpq6-7vh2 / CVE-2026-135173** — uncontrolled recursion via AcroForm `/Kids`.

Both advisories say "through 0.1.16" and both list **Patched versions: Unknown** as published; each references a fix
commit (`UglyToad/PdfPig@d1d74b1`) and no released version that carries it. Prerelease 0.1.17 builds exist, but nobody
has verified that a given prerelease contains that commit, so "the fix ships in 0.1.17" is **unverified** and is not
relied on here. An alpha is not going into a tool the owner runs himself. So 0.1.16 is used, and what is guaranteed is
narrower than safety: **the API process survives and the file is refused with a sentence** - which is what the tests
show, not a claim that the parser is safe to run in this process:

- The API re-invokes its own executable with `--pdf-worker` as the first thing the entry point does, so the parse runs
  in a child process and never in the process serving requests. `PdfWorker.Run` has exactly one caller, the startup
  dispatch before the web host exists, and `SanfBox.Tests.Architecture.PdfWorkerBoundaryTests` holds that with Cecil
  rather than a comment.
- The child gets a hard wall clock (60 s default) and a managed-heap ceiling (512 MiB via `DOTNET_GCHeapHardLimit`).
  A trip is killed and answered as a refused file with a sentence; a crash or a missing worker is the same.
- The reader in the request path (`PdfImportReader`) is in `SanfBox.Infrastructure`, which links no PDF parser at all;
  its only `IPdfTextSource` implementation is the one that starts the child.
- Tests: a worker that kills itself, one that never answers, one that is missing, and a real PDF read end to end.

**What is weaker than it could be, in plain words:** PdfPig is compiled into the API assembly, because the worker is
the same binary re-invoked. Containment is therefore a process with limits, not a separate assembly. A worker assembly
of its own would be the stronger version and would mean the API process never loads PdfPig at all; that is a
deployment decision for the owner, not something to do quietly. When a released version carries the fix - which needs
checking against its contents rather than its version number - it replaces the worker entirely and this section shrinks
to a line.

## Review trail

Each of these was found by review or by a test, fixed, and is covered by the test named beside it.

1. **The teardown race (#86).** A build runs past the request that started it, so the port test's 202 left a worker
   holding `sanf_ci` when the fixture dropped it; the assertion passed and teardown failed. The registry now reports
   unfinished builds, the fixture cancels each through the route and waits for the registry to say it finished (30 s),
   then clears pooled connections and drops the database. Commit `d32d394`. The second red had a different cause and
   the same shape: `ABuildBelongsToTheAccountThatStartedIt` starts an entry by hand with no worker behind it, so
   nothing ever finished it; the test now closes its own entry. Commit `30f1c40`.
2. **A structural test that proved nothing.** The first version asserted that "the assembly serving requests" does not
   link PdfPig, while inspecting Infrastructure - and PdfPig is compiled into the API assembly beside the worker. It
   claimed something untrue and proved nothing. Replaced by three Cecil tests that hold the property that is actually
   true (no parser linked in the request-path assembly, the only text source is the one that starts a child, one caller
   for `PdfWorker.Run`). Commit `ca8eb0f`.
3. **The alias table normalised headers but not its own keys.** Every multi-word header (`product name`,
   `سعر الكرتونة`) silently meant nothing, and unknown columns were dropped from the mapping, which shifted every
   column index after them. Both were caught by the first run of the mapping tests, before the commit. Commit `8604440`.
4. **The upload cap was enforced after the allocation.** `PreviewAsync` copied the whole upload into memory and then
   measured it, the route read the form with no early rejection, and nothing configured a framework limit, so an
   oversized upload was paid for before it was refused. Now three layers: the multipart form limit, the request's body
   ceiling and a 413 on a declared oversize body without reading it, and a bounded read that stops at the cap for a
   chunked body. Tests: `ImportUploadLimitTests`, seven of them. Commit `2fda11e`.
5. **Commit was not idempotent on the run.** Replaying a commit appended the same price as a fresh revision, and the
   test that looked like it covered this used a changed file, which is legitimately a new revision. A committed run now
   answers with its record and writes nothing; the replay has its own test. Commit `2fda11e`.
6. **The picture batch was not idempotent and could leave duplicates.** It computed a stable digest but never looked it
   up, so replaying a batch wrote the catalogue rows again and then failed on the record's unique `(AccountId, Digest)`
   key, leaving the duplicates behind. The digest is now checked before any catalogue write and a replay answers with
   the existing record and writes nothing; the replay test asserts one product, one offer, one write, one record. Commit
   `fcb03c5`'s follow-up.
7. **The OCR returned a silent nothing.** Tesseract's TSV output is a config file its tessdata folder must carry, and
   the shipped folder had only the two language files, so tesseract answered in plain text and the parser returned zero
   tokens - indistinguishable from a picture with no words on it. The configs folder now ships and is copied beside the
   program, and `TesseractOcr` throws with a sentence when the answer is not TSV. The worker also reads an embedded JPEG
   (the usual shape of a scan) instead of skipping it because it decodes to no PNG.
8. **The import identity ignored the supplier.** Both the preview lookup and the picture-batch replay keyed on
   `(AccountId, Digest)` only, so the same bytes sent for a second supplier answered with the first supplier's import and
   a commit then wrote to the wrong supplier; the preview did not even show the supplier, so nobody could notice. The
   identity is now `(AccountId, Digest, SupplierScope)` with a non-null scope column so the unique key means the same
   thing on SQL Server and PostgreSQL (a NULL in a unique index does not), the lookups take the supplier, the preview
   carries it, and a migration for both engines adds the column with an empty default for the rows that existed. Tests:
   the same file for two suppliers is two records and each commits to its own supplier (unit), and each is found by its
   own supplier while a third finds nothing (database).
9. **A row with no SKU cannot be matched to an existing offer.** Committing the same no-SKU file twice makes a second
   offer rather than a second revision. Matching those needs the product link, which is SP-009's dedup work. Recorded
   here and asserted in `ImportServiceTests` rather than left as a surprise.

## Closed since this list was written

- **Each by a test that now exists.** Route-level isolation over HTTP:
  `AnotherAccountCannotCommitAnImportItDoesNotOwn` posts a preview as the owner, has a second account refused 404 on the
  commit, commits as the owner, and checks the second account's own list does not contain the run. Reader-level oversize:
  `ImportUploadLimitTests` drives `BoundedRead` at the ceiling, under it and over it on a stream that cannot seek, which
  is the readers' own bounded read rather than the service's earlier refusal. The directory screen's visual check: the
  browser walk, `evidence/SP-015-walks.md`. Manual entry over HTTP: the manual and picture routes are exercised over HTTP
  by the same suite that runs the import routes.
- **Closed since this list was written - a supplier whose only input is a file, published as a package.**
  `APackageForASupplierWhoseOnlyInputIsAFileCarriesTheRowsThatFileImported` creates a supplier with no channel and no store address,
  imports a file for it, commits the import, drafts for that supplier alone, prices it, publishes it, and reads the row off the published
  payload. Green in run 50345941848 step 10. One honest limit, stated in the test itself: the file is a CSV rather than a workbook. The
  XLSX reader has its own test in the documents project, and the path from an imported file to a published package is the same either
  way - but the acceptance line says XLSX, and a reader should know which file was actually read.

## Next

Nothing in this milestone is outstanding as work. The one honest limit is the file the publish test imports: a CSV rather than a
workbook, with the XLSX reader proven by its own test in the documents project. Owner acceptance is not ours to give.
