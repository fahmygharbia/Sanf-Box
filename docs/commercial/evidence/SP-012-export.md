# SP-012 — export dates

Status: PARTIAL. This file is the evidence for the row; what it waits on is at the end of it.

What this file is evidence for: the first slice of SP-012, the one rule every date on an export goes through. Nothing else in
the milestone is claimed here.

## What is built

- `src/SanfBox.Domain/Exporting/ExportDates.cs` — the rule. `At` prints a day, a month, a year and a clock time in the export's
  zone; `Day` prints a day; `Window` prints the two ends of the days a package covers; `Generated` labels the document's own date
  in words; `Digits` folds Latin digits to Arabic-Indic ones; `ZoneFor` resolves the zone and `Zone` reads it from
  `SANF_EXPORT_TIMEZONE`, falling back to `Africa/Cairo`.
- `PackText.WindowLine`, the DOCX cover (`DocxPackWriter`) and the PDF cover (`PdfPackWriter`) all call it. Before this, the same
  document carried an ISO day in Latin digits with a hardcoded `UTC` on one line, an Arabic month with no clock time on another,
  and a third form in the window line.

## Why the digits are folded by hand

This is the clearest example so far of a rule that lived in three places instead of one. The same build printed a day in ISO
Latin digits, the same day as an Arabic month with no clock time, and a third form in the window line; a screen printed the same
day in Arabic-Indic digits. One rule, called from every writer, is what makes those four renderings one.

.NET formats the `ar-EG` culture with Latin digits, so every export written so far printed `17 ديسمبر 2026` while every screen
printed `١٧ ديسمبر ٢٠٢٦`. The folding sits inside the rule rather than in each writer so a new writer cannot forget it.

## Tests

- `tests/SanfBox.Tests.Unit/ExportDatesTests.cs` — the absolute form, Arabic-Indic digits and no ASCII digit, two zones reading
  one instant differently, the summer offset following the calendar rather than a constant, an unknown zone falling back, the
  variable configuring the zone, nothing relative on an export, and a window staying two days while the generation stays its own
  labelled fact.
- `tests/SanfBox.Tests.Documents/PackWriterTests.cs`, `TheCoverDatesTheBuildInWordsAndInTheZonesOwnTime` — builds the real DOCX
  and reads the text back: `آخر تحديث` is followed by the absolute form, and neither `UTC` nor an ISO day is anywhere in it.

Both run on the implementation machine. The database suite is not involved in this slice.

## What this slice does not claim

This paragraph used to say that XLSX, the per-supplier manifest and its checksum, the consolidated and individual bundles and the
per-account quotas were not built. They are built now - `/api/packs/{id}/manifest` through `PackManifest.For` with a checksum per
file, `/api/packs/{id}/pack.zip`, and the five ceilings through `AccountQuotas.For` - and a row's read date travels through the same
rule as every other date. What is still not claimed: no one has opened the XLSX or the ZIP and checked the manifest against the rows
that were selected. That check is a person's, not a test's, and it is the one the acceptance line asks for.

## What this row is waiting on

One thing, and it is ten minutes rather than a decision: a person opening the trial's workbook and archive and saying they are right.
The trial already opens both with real readers and holds them against the manifest, checksum by checksum. Nothing else in this row is
open.
