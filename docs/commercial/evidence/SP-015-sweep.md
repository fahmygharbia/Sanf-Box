# SP-015 — the RTL and theme sweep, and the PDF's read date seen on a page

## What was rendered

Twenty-four pictures: four routes (`/login`, `/results`, `/suppliers`, `/admin/suppliers`) at 390, 768 and 1440, in light and dark,
named `sweep-<route>-<width>-<theme>.png`. Each page was measured before it was shot, and the measurement is the automated half of the
sweep: `document.documentElement.scrollWidth` against `window.innerWidth` (a page that scrolls sideways at any width), and the count of
images that failed to load. All twenty-four passed both, so no route pushed the page sideways and no lockup or picture was missing at any
width or theme.

## What has been read, and what has only been shot

Read and checked by eye so far: `sweep-login-390-light`, `sweep-login-1440-dark`, `sweep-admin-suppliers-390-light`,
`sweep-admin-suppliers-768-light`, `sweep-results-768-light`, `sweep-results-390-light`, `sweep-results-1440-dark`,
`sweep-suppliers-390-light`, `sweep-suppliers-1440-dark`, and the sign-in screen again after its lockup was removed from the card. The
other fifteen were shot and measured but not yet read. This file will be updated as they are read; a sweep is not complete because the
pictures exist.

What the three read pictures showed: the lockup draws at every size, the sign-in card centres itself at 1440 and fills the width at 390
without a sideways shift, the dark theme is the dark palette rather than a light page with dark text, the admin navigation wraps into a
readable grid at 390, and the directory table scrolls with its own hint rather than squeezing its columns.

## The PDF's read date, seen rather than argued

A sample pack was written to `/downloads/pack-sample.pdf` with the row read on the tenth of December and the file built on the
seventeenth. Page one is the cover and prints "آخر تحديث ١٧ ديسمبر ٢٠٢٦، ١١:٣٠ ص" — the build date, correctly labelled. Page two is the
product card, and its product-data group carries "قُرئ ١٠ ديسمبر ٢٠٢٦، ١١:٠٥ م": the day the row was read, in Arabic-Indic digits, beside
the code, the category and the availability, and different from the build date on the cover. That closes the one thing the previous
bundle left proven only by the shared function.

## What the sweep found, and what was fixed with it

Reading the PDF page found the defect that mattered: the document printed its dates in Arabic-Indic digits and its money in Latin
ones - "1000 جنيه مصري" beside "١٧ ديسمبر ٢٠٢٦". `PackText.Price` and `PackText.Number` now fold their digits through the same rule
the dates use, so the Word card, the PDF card and the workbook all print "١٠٠٠ جنيه مصري" and "١٢". Four document tests had the old
Latin form written into them; they now assert the rule rather than the previous behaviour, and one of them (the header band) had to
learn that a row's position is "١" and not "1".

The sign-in screen was printing the initials "SB" beside the wordmark instead of the drawn lockup - the one screen in the product
that did. It uses the drawn lockup now, and then stopped drawing it twice: with the lockup in the bar above it, the card's own copy
was the same name printed a hundred pixels lower, so the card's was dropped and the form sits closer to the top.

## Two more defects the pictures found

The results table printed its prices in Latin digits beside dates in Arabic-Indic - "576.00 EGP" next to "١٧ ديسمبر ٢٠٢٦" - because the
page had its own price function beside the shared `money()` helper. It calls `money()` now, and prints "٥٧٦ ج.م".

The admin supplier directory at 768 was eighteen pixels wider than its card, so it scrolled by that much and cut the last column's
button at the edge; and its two action buttons were one nowrap row that ran seventy pixels past the cell. The table now fits at that
width and the buttons wrap inside their cell, which is the same answer the directory table already had.

## A handle printed its at-sign twice

The same admin crop showed the supplier's handle as "@@tarek-wholesale". The screen adds one at-sign for the reader, and the
row had kept the one it was typed with: `EfSupplierDirectory.AddSourceAsync` wrote `value.Trim()` while the identity key beside
it was normalised. The value is now written through the same function the key comes from (`SourceIdentity.TryCanonical`), so a
handle is stored without the at-sign, a shop address as its origin, and a row written before this answers the canonical value on
the way out. The channel parser decides what a handle is called, so a hyphen typed into one is dropped rather than stored, and the
key a source is written with is the key a build looks up. Proven in `SupplierDirectoryDatabaseTests`, which asserts the stored
row and the value read back for a typed "@typed_shop" and for a row holding the typed form, and in `SupplierSourceTests` for the
canonical form of each kind.

## What this sweep does not cover

The remaining twenty-one pictures, the `/admin` screens beyond the supplier directory (package, jobs, cache, access, email, settings),
and the accessibility pass. Nothing here is a claim that those are correct.
