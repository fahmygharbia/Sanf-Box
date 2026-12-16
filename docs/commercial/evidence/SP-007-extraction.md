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

## Acceptance list, as tests

| Acceptance item | Where it stands |
|---|---|
| Irrelevant versus product/offer/unknown | `PostKindClassifier` exists with its own vocabulary; not yet re-examined against the plan's "unknown" |
| Arabic and mixed digits | `ArabicText.Normalize` and the parsers carry it; not re-checked here |
| Album/adjacency/caption grouping | Grouping exists in `VisionPackBuilder`; the plan's evidence-aware cases are not yet fixtures |
| Multi-item collage, variants | **Not built** |
| Local OCR preprocessing, price only with explicit evidence | OCR pipeline exists; the price rule above is now evidence-based |
| Text-only and image-only results kept | Covered by existing builder behaviour; not yet a named fixture |
| Provider-independent validated schema with per-field uncertainty | `VisionProduct` carries confidence; per-field uncertainty is **not** there yet |
| Group-level fallback, distinct SKU/carton/MOQ/price | Fallback exists (`VisionReaderWithFallback`); the distinct-field rules are not yet fixtures |
| Image price instead of the blanket refusal | **Built** (`PicturePrice`, wired in `VisionPackBuilder`) |
| OCR price/code confusion | **Built** for the vision path (`PicturePriceTests`, builder tests) |
| Missing or corrupt images, conflicting offers, mixed partial success | Partly: picture fetch failures are counted; not yet named fixtures |

## Open items

- Per-field uncertainty: the schema carries one confidence for the whole product, and the plan asks for each field.
- Multi-item collage and variants.
- Fixtures for the plan's named cases: before/after caption, repeated images, more than ten images, corrupt images,
  conflicting offers, a malformed model response mixed with a good one.

## Next

- Per-field uncertainty in the vision schema, then the collage/variants case.
