# SP-007 — Automated extraction and image logic

Status: IN PROGRESS. This file records what is built so far. Nothing here is claimed as acceptance until a test that
ran says so.

## What exists at this point

**A price printed on a picture is evidence, not a guess.** The old rule was a blanket one: a price only ever came from
the post's text and never from a picture, which threw away real prices a supplier had printed on the product itself.
`src/SanfBox.Domain/Extraction/PicturePrice.cs` replaces it with a rule that is narrow in both directions:

- a caption's price always wins, because the supplier wrote it in words;
- a model that says it is not sure is not believed, using the same review floor the row status already uses;
- digits that are the product's own code are the code, not a price, compared as digit runs so `040` and `40` are the
  same code and a price of `400` is not mistaken for a code of `40`;
- what is left is used, and the row keeps the currency it was read in.

When the price was refused, the row goes to review rather than carrying no price as if there were none to find, so a
person sees the product that needs a price instead of a product that looks priced at nothing.

`VisionPackBuilder` now decides every vision row's price through that rule instead of assigning whatever the model
returned. Tests: `PicturePriceTests` (seven cases, both directions) and three builder-level tests - the code-shaped
price refused with the row in review, a picture price used when nothing else priced the product, and the caption
beating the model.

## A code written in Arabic-Indic or Persian digits is still the code

Review found a hole in the rule above, and it was a real one. The comparison took digit runs with `char.IsDigit`, which
accepts Arabic-Indic (٠-٩) and Persian (۴-۰) digits, but compared them unchanged against the ASCII digits of the price.
A supplier writing `SKU-٤٠` and a model copying what it saw would therefore not match the price 40, and the code would
be accepted as a price - exactly the failure the rule exists to prevent. `VisionJson` also kept the model's SKU as
given, so the digits reached the comparison in the script they were written in.

The fix normalises digits on both sides of the comparison, through one function (`ArabicText.DigitsToAscii`) that
touches digits only: a product code is not run through the letter folding that `Normalize` does, because the letters
around a code are the supplier's. The model's own text is normalised where it is parsed, so a stored SKU is ASCII
whatever the model copied. Tests: `ACodeWrittenInArabicOrPersianDigitsIsStillTheCode` (three spellings of 40) and
`ACodeInAnotherScriptThatIsNotThePriceDoesNotRefuseIt` (٤١ and ۴۱ are 41, not 40, so the price stands). The three
matching cases were run against the old comparison with the fix removed and they failed, so they are tests of the fix
and not tests that happen to pass.

This belongs to the plan's "normalize Arabic/mixed digits" and to the "OCR price/code confusion" acceptance line.

## Acceptance list, as tests

| Acceptance item | Where it stands |
|---|---|
| Irrelevant versus product/offer/unknown | `PostKindClassifier` with its own vocabulary and its own tests; the plan's "unknown" is not a separate verdict, a post is a product unless every word of it belongs to greeting or offer talk |
| Arabic and mixed digits | Carried by `ArabicText.Normalize` in the parsers and by `DigitsToAscii` on the price/code comparison in both scripts, with tests that fail without it |
| Before/after caption | **Built**: a product caption written before the pictures describes them; a greeting before them does not (`PostRunGrouper` tests, three builder fixtures) |
| Album, adjacency and caption grouping | Grouping is `PostRunGrouper`; the album and adjacency cases are the picture-run cases above |
| Multi-item collage | **Fixtured**: one picture showing two products becomes two rows on that picture |
| Variants | **Built** at the extraction layer: one product in three sizes is one row with three variants. How a variant prints is SP-012 |
| Local OCR preprocessing, price only with explicit evidence | The OCR pipeline exists; the price rule below is now evidence-based |
| Text-only and image-only results kept | A group the model refuses keeps a row in review rather than vanishing; a text-only post still becomes a row through the local reader |
| Provider-independent validated schema with per-field uncertainty | **Built**: a confidence per field, read from the answer's `fields` object, a value outside 0-1 ignored, and a field below the floor dropped with the row sent to review |
| Group-level fallback | **Fixtured**: a refused group beside an answered one keeps its own row and does not swallow the rows that arrived |
| Distinct SKU, carton, MOQ and price | SKU and price are separated in `PostTextParser`; carton and unit price are two facts on one offer (`CatalogueModelTests`). MOQ is not extracted yet |
| Image price instead of the blanket refusal | **Built** (`PicturePrice`, wired in `VisionPackBuilder`, and the prompt now asks for it) |
| OCR price/code confusion | **Built** for the vision path, including a code written in Arabic-Indic or Persian digits |
| More than ten images, no silent loss | **Built**: one number on the pack, offered minus read, from one function both readers use |
| Missing or corrupt images | **Fixtured**: a picture that cannot be fetched is counted and does not take the others with it |
| Repeated images | **Fixtured at two layers**: identical bytes cluster as one (`DuplicateClustererTests`), and a picture posted twice is downloaded once (`TheSamePicturePostedTwiceIsFetchedOnce`) |
| Conflicting offers | Fixtured where the rule lives, in the catalogue: `TheNewestPriceWinsAndTheOldOneStaysReadable` and `AnObservationThatArrivesLateWithAnOlderDateDoesNotBecomeCurrent` |
| Reproducible local versus alternative OCR benchmark, no mandatory remote spend | **Built**: `sanfbox --ocr-bench <dir>` scores the local engine with no key and no network; `--ocr-bench-vision` adds the vision reader behind an explicit flag that says on its first line that it spends, and nothing else runs it. The paid comparison is available and was not run. The scoring is corrected to the standard character error rate and a manifest typo fails loudly |

## Pictures past the request cap are counted, and the pack says so

Twenty pictures were offered and ten were read, and the other ten left no trace on the pack. The cap is deliberate - a
request costs money, so a group is one request with a bounded number of pictures - but the plan's acceptance line for
"more than ten images" says no silent loss, and silence is what a buyer would have got.

`VisionPack` and `SanfBoxDocument` now carry `PicturesNotRead`, the builder counts the pictures the cap left out, and
`PackText.Coverage` writes the sentence both the DOCX and PDF writers already print. The count is written the way Arabic
counts it (صورة واحدة، صورتين، 5 صور، 11 صورة), and it joins the source's own coverage line rather than replacing it,
because a pack can be both a capped read and short of pictures. Tests: `PackCoverageTextTests` (five cases, including
the count's wording and the line joining rather than replacing) and a builder test that offers twelve pictures and
asserts ten read and two reported.

## The count belongs to the delivered pack, not to one reader

Review found that the first version of the fix carried the count only onto the vision document. When the models fail and
the build falls back to the local reader, that document is never returned, and the fallback's own document set the
coverage line but not the picture count - so on the fallback path the pictures the cap excluded still vanished from the
delivered pack.

The count is now offered minus read, on both paths, with both sides counted as distinct pictures: a picture posted twice
is one picture, and the read side is the number of pictures the reader actually fetched and handed on, not arithmetic on
the post. The first version of this got the arithmetic wrong in a way review caught: it assumed every post gives up
exactly one picture, which is false for a skipped post and for any reader that reads a different number. `FallbackPackCoverageTests`
goes through the fallback on purpose - a greeting post with twelve pictures and a model that refuses - and asserts the
delivered document carries twelve (none were read) and that the pack's own text says "12 صورة". A second case puts a
product post with three pictures beside a greeting with two: one picture read, four offered and not read, so the
difference between a post that was read and one that was skipped is visible in the number.

## One number, from one function, on both paths

The buyer gets one number: how many of the pictures he posted were not read, whatever the reason - cut by the request
cap, failed to fetch, or skipped with a post that was not a product. `PictureCoverage.NotRead` is that one computation:
distinct offered URLs minus the pictures actually fetched and handed on. Both readers call it, so the same posts cannot
produce two different numbers depending on which reader ran, and a URL repeated across posts cannot inflate the offered
side. The causes are counted separately in the statistics (fetch failures) and here, not as a second sentence on the
pack. Tests on the vision path: three pictures with one failed fetch gives exactly one not read, and one picture posted
twice gives none unread.

## A caption written before the pictures now groups with them

A caption after the pictures grouped; a caption before them did not, so the model was shown the pictures with no text at
all. `PostRunGrouper` now holds a product caption until the pictures that follow it arrive, and the caption that came
first wins over a post that arrives after the run. A greeting or a bare offer is never held as a caption: attaching one
would let it decide the pictures' fate, and the pictures would be skipped with it instead of reaching a reviewer
undescribed. Tests: the caption-before case (one request, the caption reaching the model), the greeting-before case (one
request, no caption attached), and the caption-after case that already held.

## A picture posted twice is fetched once

The bytes of a picture already fetched are reused, so a supplier who reposts the same photo does not pay for the same
download twice. The request still carries the picture in each group, because the model's positions refer to the pictures
of the group it was given; changing that would move every position and is not worth the risk for the saving. Test: two
posts in two groups sharing one URL, one fetch, one picture, nothing unread.

## Variants: one product with three sizes is one row

The plan asks for variants as part of extraction. The vision schema, the prompt and the parser now carry a product's
sizes, colours or pack sizes, and the builder puts them on the row: one product with three sizes is one row with three
variants, because three rows would be three products the supplier does not sell. Tests: the answer's `variants` are read
(with digits normalised), and a builder case asserts one row carrying `S`, `M`, `L`. How a variant is printed in the DOCX
and PDF is SP-012's business, not this milestone's.

## The finding as it stood before the fix

`VisionPackBuilderTests.OneRequestCarriesAWholeRunOfPicturePostsAndItsDetails` sends two ten-picture posts plus a caption
and asserts one request carrying ten pictures. Twenty pictures were offered and ten were read. The cap is there for a
reason - a request costs money, so a group is one request - but the other ten currently leave no trace on the pack, and
the plan's acceptance line for "more than ten images" says no silent loss. This is recorded here rather than fixed in
the same slice because the fix has to reach the pack's own text (`SanfBoxDocument` and `PackText.Coverage`) to be worth
anything, and that is a change to what a buyer reads, not a one-line counter. Next slice.

## The OCR benchmark

`sanfbox --ocr-bench <dir>` scores a reader over a fixed set of images and prints one table. The set is a directory with
an `expected.json` manifest - one entry per image, with the name, SKU and price a person read in it - so the same set can
be re-run by anyone, and nothing in the run reaches the network or spends.

The scoring is harsh where it matters and generous where it should be: a field the image does not state is not counted
at all, because an engine is not wrong for not inventing a value; a field it states wrongly is wrong; and a name is also
scored by character error rate, so a nearly-right name is not the same as a right one. Prices are compared as digits, so
a price read in Arabic-Indic digits is the same price.

It runs against the local engine on this machine. One synthetic image, as a proof of the harness rather than a claim
about quality: `TesseractProductImageReader`, 1 image, name 0/1, SKU 0/1, price 0/1, name error rate 5.0 %, 0.89 s per
image. The arithmetic is tested on its own in `OcrBenchmarkTests` (a perfect reading, an unstated field not counted, a
nearly-right name, Arabic-Indic price digits, the manifest shape, the table, the error rate's ends).

**The alternative half, and the rule it obeys.** The vision reader can be scored on the same set, but only when the run
explicitly asks for it: `--ocr-bench-vision`. Without the flag the command touches no key and no network. With it, the
first line printed says that this run spends money per request, and nothing else in the suite or in CI passes that flag.
That keeps the owner's rule - nothing paid, no spend without his word - while leaving the comparison ready for the day he
decides to spend. **It has not been run**: the paid comparison is available, not measured, and no quality number in this
file comes from it.

**Scoring corrected after review, twice.** The character error rate now divides by the reference length, as the standard
rate does, and can exceed 1: dividing by the longer of the two let a reader that emits garbage score well (three extra
characters on a five-character name is 60 % wrong, not 37 %). And a manifest field present with the wrong type now fails
the manifest instead of being read as "not stated": a numeric price of 40 is a typo, and treating it as absent would drop
that field from the denominator and quietly make the benchmark easier. Both have tests that fail on the previous code -
checked by reverting each fix and watching five tests fail.

## Open items

- A committed benchmark set of real supplier images: the harness is proven on one synthetic image, the set is not yet in
  the repository, so no quality number exists for real supplier photos.
- A second local engine for a free local-versus-local comparison. Tesseract is the only local engine wired, and its legacy
  and LSTM modes are the same binary, so a second engine is a dependency decision rather than a flag.
- MOQ is not extracted.
- Which price the pack keeps when two posts price one product differently is the catalogue's rule, tested in SP-004
  (`TheNewestPriceWinsAndTheOldOneStaysReadable`); nothing in this milestone asserts it, and this file does not pretend to.

## Closed in this milestone

Everything else the plan's acceptance list names: the evidence-based image price, the per-field uncertainty, the prompt
that asks for both, variants, the caption before and after the pictures, the collage, the unfetchable picture, the refused
group beside an answered one, the repeated picture counted once and downloaded once, and the OCR benchmark with its paid
comparison behind a flag that was not run.

## The benchmark's shape, proved on three synthetic labels

The harness was built but never driven end to end by anything that runs on every machine, so its shape was a claim rather
than a fact. Two tests now drive it. `OcrBenchmarkOverSyntheticImagesTests` draws three labels - a name, a code and a price
in the corner - writes the manifest that says what a person reads in each, and runs the command twice: once with a stub
reader, so the plumbing is proved with no engine installed, and once with the real local engine.

What the real engine read on those three labels: the code 3 of 3 and the corner price 3 of 3, and the name 0 of 3. The
name is not a defect in the harness. The reader takes the longest line as the product name, and the local engine's
segmentation reads a sparse synthetic label as one line - "40 SHAMPOO COCONUT SKU-1040" - so the name it returns carries
the code inside it. That is a true measurement of the heuristic, and it is exactly what the benchmark is for: a number
somebody can re-run rather than an impression. It also says where a real supplier's label differs - a photographed
package has a dense name line of its own - which is the question the real set answers and this one cannot.

The real-engine case asks the local probe before it draws anything. The reader answers a missing engine by returning
`ReaderAvailable = false` rather than throwing, so on a machine with no engine the case used to score every field zero and
read exactly like an engine that found nothing - a failure on any runner that installs no engine, and a pass here. The
probe is the same check the scanned-PDF case asks, and it now decides whether the case runs: with a `tesseract` whose
`--list-langs` exits non-zero the case skips and says why, and with the real engine it runs and reads the numbers above.
Both halves were driven: a shim that refuses makes the case skip, and the real engine makes it pass.

The shape test asserts the command's output rather than the engine's accuracy: the three-image line, the table's header,
one row per engine, and the two fields the reader extracts by rule. The table of the last real run is written beside it to
`/tmp/sanfbox-bench-last.txt`, with one line per picture saying what the engine read, because a number without the reading
behind it is not something a person can act on.
