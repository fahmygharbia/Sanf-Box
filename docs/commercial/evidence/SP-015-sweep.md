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

### The key changed, so rows written before it have to still match

Changing what a channel is called changes the identity key of every source already stored. The key is a column with a unique index, and
three places compare against it: the dedupe in `AddSourceAsync`, the lookup a build makes in `FindBySourceAsync`, and the status change an
admin sends. A row written under the older rule (which kept a hyphen the parser drops) would miss all three - a second row for one source,
a build that does not see the directory entry, a source that cannot be qualified.

The fix is a tolerant lookup rather than a migration: each of the three tries the stored key first, and on a miss derives the key from the
value the row holds (`SourceIdentity.Key(row.Kind, row.Value)`) within that kind, which is the same rule the write uses. When the fallback
finds the row it writes the canonical key onto it, so the column converges and the next lookup takes the fast path. A rewrite migration was
the other option and was not taken: two rows that collapse to one key would violate the unique index, and choosing which to keep is a
product decision, not a migration's.

The source ceiling was already safe: the cache stores the value as it was written and `SourceKeyOf` derives each key from it at comparison
time, so a cache row holding "@supplier-one" and a build of "@supplier-one" produce one key and one source. That is now a test rather than an
argument.

Proven in `SupplierDirectoryDatabaseTests` (a legacy row is answered rather than duplicated, and can still be qualified, both asserting the
repaired key) and `SourceCeilingRouteTests` (two cache rows holding the typed form, a rebuild of one allowed at the ceiling, a genuinely new
source still refused). Those are database tests: they need a live SQL Server, so they run in CI and skip here. The rule the fallback rests on
is covered locally in `SupplierSourceTests`, which asserts the key derived from a typed value is the canonical key.

### Two of the pictures were showing a stub's answers, not the product's

The admin directory captures showed every supplier twice and the handle as "@@tarek-wholesale". Both were the demo stub's doing, not
the product's. The screen asks the route twice, once per kind, and the route filters on `kind`; the stub ignored the filter and
answered both calls with every supplier, so four rows were photographed where the product shows two. And the supplier list's value
came from a payload written with the at-sign, which the route stopped storing when the value began going through the parser. With the
stub corrected to filter on the kind and to send the value the route sends, the same screen at 768 shows two rows, one "@tarekwholesale"
each, dates in Arabic-Indic digits, no cue sentence (the table fits, so it asks for no scroll) and no sideways shift.

The lesson is the one this file already carries in another form: a stub that answers a shape the route does not send photographs a
screen nobody will see. It is worth saying plainly that the doubled at-sign the product did have lived in the directory-source write
path, which is a different list, and is fixed and tested there.

## What stands behind each picture: the stub against the route

Every picture in this sweep is drawn from a stub (`/tmp/ordersstub.mjs`, outside the repository) that answers the routes the screens
read. A picture is worth what its stub is worth, so here is the comparison for every route the sweep touches. The comparison is against
the response object each route builds, read in `src/SanfBox.Api/Program.cs` at the line named; it is not a captured response from a
running API, because the API needs a database this machine does not have. No test in the repository asserts these payload shapes, so the
route source is the only authority available here.

| Route | The route's own answer | Verdict |
|---|---|---|
| `/api/auth/me` | `Program.cs:696` sends `email, role, allowance, used, remaining` | **Was wrong, corrected.** The stub sent `id, email, role, name` - two keys the route never sends - and left out the three numbers. Every `/login` picture taken before the correction rests on that stub. |
| `/api/orders` | `PilotOrderViews.Of`, `Program.cs:4936`, sends the stub's twelve keys plus `settlement` and `refund` | **Was wrong, corrected.** The stub left both blocks out, including on a refunded order where the route always sends one. No orders picture has been taken yet. |
| `/api/packages/drafts` | `PackageDraftView`, `Program.cs:4382` | Matches field for field. |
| `/api/suppliers?kind=` | `SupplierView`, `Program.cs:4826` | Matches; the stub now honours the `kind` filter and sends the value the route stores. |
| `/api/suppliers/{id}/contacts` | the contacts route, `Program.cs:2242` | Matches, including the `compose` sentence and the `state` values. |
| `/api/catalogue/results` | the results route, `Program.cs:3450` | Matches field for field. |
| `/api/packs/recent` | the route at `Program.cs:4108` | Keys match. The stub's `value` carried an at-sign the cache does not store; corrected. |

So of the four routes the sweep has photographed, `/suppliers` and `/admin/suppliers` rest on a verified stub, `/results` rests on two
verified stubs, and `/login` rested on one that sent the wrong keys - corrected after those pictures were taken, which is why the login
pictures in this sweep are marked as taken against a stub that was later found wrong. Every picture taken from now on is against the
corrected stub.

### The fixture and the routes are locked together by a test

The comparison above is a snapshot; on its own it would have to be remembered. `tests/SanfBox.Tests.Unit/RouteShapeTests.cs` makes it a
control. Every answer the sweep's screens read is now built by a named method in `src/SanfBox.Api/RouteShapes.cs` (or, for orders, the
existing `PilotOrderViews`), and the test serialises each one and compares its property names, in order, to
`docs/commercial/evidence/capture-fixtures.json` - the keys the capture stub serves. Seven checks: the auth answer, the supplier, the
package draft, the order (with its settlement and refund blocks), the contacts answer, the results page and its row, and the recent packs.

Proven by breaking it rather than by assertion: with `used` removed from the auth fixture the test failed
("Expected: [allowance, email, remaining, role], Actual: [allowance, email, remaining, role, used]"); with `source` removed from the row
fixture and a key added to the packs fixture, two more failed. Restored, green.

The row is now built once for both routes that answer with it. The search and the comparison each carried their own copy of the same
fourteen keys, which is the defect this file keeps naming: two paths deriving one rule.

What this still does not prove: that the stub serves what the running API sends. The fixture is the stub's own keys, and the test locks the
route to them, so neither can drift alone - but a captured response from the API is what would close the gap, and that needs a database this
machine does not have.

### The admin table at 1440 hid its third button

The admin directory at 1440 asked to be dragged sideways, and the measurement said why: the wrapper was 856 wide and the table's
content 899, so 43px was out of sight - and what was out of sight was the third action button, "شيل". The five columns were
30/14/22/16/18 percent, which gave the actions column 154px for three buttons that need about 235. The cue was right; the column
width was wrong.

The widths are now 22/12/20/16/30, sized so the actions column holds what it contains and the date column still holds its date on
one line. The first attempt took the space from the date column, and the 768 picture showed "اتضاف ١٠" and "ديسمبر" on two lines -
the same defect this file names elsewhere, a cell breaking mid-phrase. Measured after the second attempt: at 1440 the wrapper and
the table are both 856 with no cue and the three buttons in one row (51, 105 and 52 wide); at 768 both are 702 with no cue, the
dates on one line and the buttons in two rows inside their cell; at 1024 the table keeps its 720 minimum inside a 700 wrapper, so
20px is hidden - under the 32px the cue needs, marked by the fade at the cut edge, which is the behaviour the cue was built for.

## What this sweep does not cover

All twenty-four pictures have been read, several of them re-shot after a fix and read again. What is left is a list, not a number:
eight pictures captured at 1440 light and not yet read (`admin-orders`, `admin-cache`, `admin-jobs`, `admin-package`,
`admin-settings`, `admin-access`, `admin-import`, `admin-email`); four screens with no capture at any width (`/admin/directory`,
`/admin/email/template`, `/p/{token}`, `/o/{token}`); every `/admin` screen at 390, at 768 and in dark; the accessibility pass; and
the bounded capacity and cost test. Nothing here is a claim that those are correct.

### Read since: `/admin/orders` at 1440 light

One of the eight, read on 18 December. What the picture shows, and what is not yet fixed:

- **The amount column wraps inside itself.** A row prints "٤٥٠.٠" and then "ج.م" on the next line, and the date beside it
  ("١٧ ديسمبر ٢٠٢٦ ٨:١٥ م") runs to three lines. At 1440 the table has room; the two columns are simply sized for a shorter value. The
  same for the second row's "٤٣٠.٠ ج.م". Whether the trailing ".٠" is the amount the server sent or the formatter's doing is not settled
  by a picture, so the next step is the code, not a guess.
- **The currency field prints Latin "EGP"** while every other screen in the product prints "ج.م" beside a number. The field is the order
  form's default value, so a person typing an order sees the one currency spelling the rest of the product does not use.
- **The brand lockup sits flush against the right edge** of the viewport with its mark touching it, where every other screen has a margin.

None of these is closed here. The other seven pictures are still unread.

### The stub now answers the queue, and the queue's picture was worth taking

`/api/jobs` is the first of the six routes to be given a fixture. Its answer moved out of the route body into `RouteShapes.Jobs`, the
fixture records its keys (`count`, `jobs`, and the job's own fields), `RouteShapeTests` compares the route's serialised answer to the
fixture, and the capture stub serves exactly that - three jobs, the states the queue really uses (`Queued`, `Running`, `Done`, `Failed`,
`Cancelled`), and a failed job carrying a real reason rather than null.

Re-shot at 1440 light with that in place, the picture found two things the empty state had hidden:

- **The screen printed the queue's identifiers.** The badges read "Running", "Done", "Failed" and the strip above the table read
  "1 Running 1 Done 1 Failed" - English identifiers and Latin digits inside an Arabic screen. The words now come from one map in
  `core/format.ts` (`jobState`, `jobKind`), so the badge, the strip and the detail panel cannot disagree: شغال، خلص، وقف، في الطابور،
  اتلغى، and بناء for the queue's `build` kind.
- **The numbers were Latin.** Attempts and progress printed 1, 40, 100; they print ١, ٤٠, ١٠٠ now, through the same `arabicDigits` the
  rest of the product uses.

What the picture shows after both: three rows, the states and the counts in Arabic with Arabic-Indic digits, the failure text on the
failed row in full, no sideways scroll at 1440.
