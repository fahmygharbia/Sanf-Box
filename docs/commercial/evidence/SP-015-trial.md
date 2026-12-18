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

### Why step 1–7 says "not runnable" rather than "skipped"

There is no SQL Server in this environment, so the database test cannot run here. It does not go quiet: with `SANF_REQUIRE_LIVE_DB=1`
set, both of its tests fail and the failure text is the reason, not an assertion.

    SANF_TEST_SQLSERVER is not set and SANF_REQUIRE_LIVE_DB=1: this run is supposed to have a database.
    failed: 2, skipped: 0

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

### The cover's window line, still open

The cover's "الأيام المغطاة" value ("من ٢٨ نوفمبر ٢٠٢٦ إلى ١٨ ديسمبر ٢٠٢٦") draws garbled in the headless converter's PDF: the glyphs
land on top of one another and a few come out as empty boxes. What is settled and what is not:

- Settled: the file carries the right string. The cell's text read out of the workbook XML is exactly that sentence, character by
  character, with no control characters in it (checked by dumping the code points). Nothing is wrong with the words.
- Settled: the products sheet prints the same characters - the Arabic comma and ص among them - cleanly on the same render, so this is
  not a missing glyph in the font.
- Not settled: whether the overlap is the converter's bidi layout or something in the cell. One second render was attempted and did not
  answer it: the converter's HTML export carries the first sheet only, so it says nothing about the cover.

So this line is recorded as unresolved rather than blamed on either side, and the next step is a second render of the cover itself.
Anyone opening the workbook in Excel should look at that one cell first.

## The artefacts

Built by `PilotTrialArtefactsTests` into the temporary directory `sanfbox-trial` (not under the repository, so nothing here is
committed by accident):

- `pack.docx`, `pack.pdf`, `pack.xlsx` — the three files a pack carries
- `manifest.json` — the claim: each file's name, format, byte count and SHA-256
- `pack.zip` — the archive, holding the manifest and the three files

A person can open the `.xlsx` and the `.zip` and hold them against `manifest.json` without a database or a running server. The files
from this run were also sent to the owner's side with the bundle, so the check does not depend on rebuilding anything.

## The gate before this landed

`dotnet format SanfBox.slnx --verify-no-changes` (solution-wide), then `dotnet build SanfBox.slnx -c Release`, then
`dotnet test SanfBox.slnx --no-build -c Release`. The full suite here: 0 failed, and the 266 tests that need an engine skip locally,
which is the same set CI runs with an engine behind it.
