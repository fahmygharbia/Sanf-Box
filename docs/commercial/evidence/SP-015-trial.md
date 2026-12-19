# SP-015 — the trial run

The owner asked for the thing to be run, not only built: a trial from our side that proves the pack a buyer receives is the pack we
say we sent. This file is the trial's log. It states, step by step, what was proved, what failed, and what could not run here and why.

Two tests carry it.

- `tests/SanfBox.Tests.Database/PilotTrialTests.cs` walks the trial through the real routes against a real database and a running
  API: sign-in, build, manifest, the three downloads, the archive, the workbook opened by a real reader, and the refusal.
- `tests/SanfBox.Tests.Documents/PilotTrialArtefactsTests.cs` builds the same documents with no database at all, writes them where a
  person can open them, and holds each file against the manifest with real readers.

## The steps, and what proves each one

| # | Step | Proved by | Result here |
| --- | --- | --- | --- |
| 1 | The owner signs in on the real API | `PilotTrialTests.InitializeAsync` — `POST /api/auth/sign-in`, asserts 200 before any step runs | Not runnable here: no database engine in this environment. Under `SANF_REQUIRE_LIVE_DB=1` the test fails with that reason instead of skipping (proved below). Runs in the CI database job. |
| 2 | A pack is built with a known selection of three products, through the real builder and the real store | `Build(account, 3)` → `PackStore.Save(new BuildPackResult(...))`; three products, so "the manifest holds the selection" is a claim about more than one row | Not runnable here (same reason). |
| 3 | The manifest of that pack names its files | `GET /api/packs/{id}/manifest` → asserts the pack id and exactly three entries | Not runnable here (same reason). |
| 4 | Every file the manifest names is served, and the bytes are the bytes it checksums | For each entry: `GET` its route, assert the length equals `entry.Bytes` and SHA-256 equals `entry.Sha256` | Not runnable here (same reason). |
| 5 | The archive carries the same files, not a different set | `GET /api/packs/{id}/pack.zip`, opened as a real `ZipArchive`: the names equal the manifest's names, and each named entry's checksum equals the manifest's | Not runnable here (same reason). |
| 6 | The workbook a buyer opens holds one row per product that was selected | The downloaded `.xlsx` opened with `SpreadsheetDocument`; the codes read off the sheet are exactly `TEA-100`, `TEA-200`, `TEA-300` | Not runnable here (same reason). |
| 7 | A pack id the session does not hold is refused | `GET /api/packs/pack-does-not-exist/manifest` → 404 | Not runnable here (same reason). |
| 8 | The same documents, built with no database, and held against the manifest on disk | `PilotTrialArtefactsTests` — three formats written, the manifest computed over their bytes, a ZIP built, then: each file's length and SHA-256 equal the manifest's; the workbook opened with a real reader and its data-row count equals the selection; every named product appears in the product column; the unnamed product prints the pack's own word for a value nobody gave; the ZIP reopened and the three files plus `manifest.json` are in it | **Proved.** Ran green in this environment. |
| 9 | The workbook as a person sees it, not as bytes | The produced `.xlsx` converted to PDF and the pages read | **Proved, and it found two defects** — see below. |
| 10 | One pack from build to a paid download in one walk: build, manifest, a supplier and a contact typed against it, a draft with an approved price, the buyer's page, the order, its confirmation, the pack's own file delivered once through the grant, and the second attempt refused | `PilotTrialTests.OnePackGoesFromBuildToAPaidDownloadInOneWalk` — every assertion on an artefact of that walk, and the delivered bytes compared with the manifest's checksum | Not runnable here: it needs the engine, like steps 1-7. Compiles; CI runs it. |

### Why the database steps say "not runnable" rather than "skipped"

There is no SQL Server in this environment, so the database test cannot run here. It does not go quiet: with `SANF_REQUIRE_LIVE_DB=1`
set, all three of its tests fail and the failure text is the reason, not an assertion.

    SANF_TEST_SQLSERVER is not set and SANF_REQUIRE_LIVE_DB=1: this run is supposed to have a database.
    failed: 3, skipped: 0

That is the property the guard exists for: a trial that silently does not run proves nothing, so a missing engine fails the test.
CI sets the variable and provides the engine, which is where steps 1–7 run.

## What the visual check found

The workbook printed across four portrait pages with three columns on each, and the cover sheet's two columns printed on top of each
other because neither had a width. Both are fixed in `XlsxPackWriter`:

- every sheet now prints landscape, fitted to one page wide, with margins; the products sheet freezes its header row on screen and
  repeats it on every printed page, because a second page of anonymous numbers is not a price list.
- the cover sheet's two columns have widths of their own, so the label no longer overflows into its value.
- the columns `سعر الكرتونة` and `الوحدات في الكرتونة` were narrower than their own headers; they are wide enough now.
- a cover fact with no value is left out rather than printed as a label with nothing after it — the fixture's document carries no
  coverage sentence, and the sheet used to print "قراءة المصدر" and then stop.

After the fix the workbook prints on one page wide with all ten columns, and the cover sheet reads as two columns of facts.

### The workbook runs right to left

Neither worksheet said which way it reads, so a merchant's Excel would have opened an Arabic price list left to right with the product
column at the wrong edge. Both sheets now carry `rightToLeft="1"` on their sheet view, and the frozen pane is the products sheet's
alone - the cover has no header row to hold still. The render confirms it: `المنتج` is the rightmost column and the columns run right
to left across the page.

### The cover's window line: the experiment and its result

The cover's "الأيام المغطاة" value ("من ٢٨ نوفمبر ٢٠٢٦ إلى ١٨ ديسمبر ٢٠٢٦") draws garbled in the headless converter's PDF: glyphs on
top of one another, and two empty boxes at the left end. Rather than argue about whether that is the file or the converter, it was
settled with throwaway workbooks, each with one cell and nothing else on the sheet, using the same sheet settings as the cover
(right to left, landscape, fitted to one page wide) and no styles part - which is also what the real workbook has.

| Probe | What the render shows |
| --- | --- |
| The sentence at column width 52 | Garbled, the same way the cover garbles. |
| The sentence at column width 90 | Garbled identically: the width is not the variable. |
| The same sentence with Latin digits (28 / 18 / 2026) | Clean, on one line. Nothing but the digit set changed. |
| A single Arabic-Indic date, "٢٨ نوفمبر ٢٠٢٦" | Garbled: so it is not the two dates meeting, not the word "إلى", and not the cover's neighbours. |
| The same sentence with a right-to-left mark (U+200F) at each end | **Clean, on one line, Arabic-Indic digits intact.** |

So the variable is the digit set as this renderer shapes it, and the sentence as the file carries it is the trigger. **The remedy is
applied**: `ExportDates.Window` carries a right-to-left mark at each end, so the sentence draws correctly in a spreadsheet as well as in
the Word document and the PDF, where the character is invisible. It is one character in one function, not a change to the document's
structure - the sentence reads the same, and the cover now renders on one line with the digits intact. `ExportDatesTests` states the
property: a mark at each end, exactly two of them, and no other hidden character inside.

The word "converter" is a description of the tool, not a verdict on it: no Excel was available to compare, so nothing here says what a
merchant opening the file in Excel sees.

## Read against the code

Both test files it names exist, and every step in the table names the assertion that carries it. Three claims were
checked against the code and two of them changed:

- The failure count said two tests for a class that has had three since the paid-download walk was added. With
  `SANF_REQUIRE_LIVE_DB=1` and no engine it is three failures and no skips, which is what the block above now shows.
- The steps were numbered 1 to 7, then 10, then 8 and 9. They are in order now; a table that reads out of order invites
  the reader to stop counting.
- The cover sentence's remedy is where the file says it is: `ExportDates.Window` carries a right-to-left mark at each end
  (`\u200f`), and `ExportDatesTests` states the property. The workbook's landscape printing, its fitted width, its frozen
  header row and its right-to-left sheet views are in `XlsxPackWriter`, and the three codes the workbook step names are the
  three the fixture builds.

## What to open, and what to check in each

The trial writes its files to `/tmp/sanfbox-trial/` and the folder is re-created by the test, so running
`dotnet test tests/SanfBox.Tests.Documents --filter PilotTrialArtefactsTests` gives a fresh set. Five files, and what each
one is for:

| File | What to check |
|---|---|
| `pack.xlsx` | Open it in Excel. The sheet reads right to left with the product column on the right; one row per product with its name, code, unit price, carton price and units per carton; the cover sheet carries the supplier and the days covered; scrolling down keeps the header row on screen. |
| `pack.docx` | Open it in Word. The same rows as a document rather than a sheet, the supplier and the coverage sentence at the top, and no column running off the page. |
| `pack.pdf` | Open it in a reader. The same content as the Word file, every page complete, and the Arabic joined correctly rather than as separate letters. |
| `pack.zip` | Open the archive. It holds the three files above plus `manifest.json` inside it, and the names inside are the names in the folder. |
| `manifest.json` | The list of files with a size and a checksum each. Compare the names and sizes with what the folder shows; a size that does not match is the defect this file exists to catch. |

The other half of the trial - the same journey over the real routes against a real database - runs in the CI database job
and leaves nothing behind: it reads each file over HTTP and holds the bytes against the manifest's checksum in memory. The
folder above is the artefacts test's, and it is the one to open.

Sizes on the run this was written from: `pack.docx` 3,291 bytes, `pack.pdf` 67,102, `pack.xlsx` 3,254, `pack.zip` 65,478,
`manifest.json` 802. They are not fixed numbers - the fixture and the writer decide them - so a mismatch with a later run
is not by itself a defect; a mismatch between a file and its entry in the manifest is.
