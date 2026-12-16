# SP-009 — Automated quality, dedup and exception workflow

Status: IN PROGRESS. Nothing here is claimed as acceptance until a test that ran says so.

## How the plan's dedup lines were read, and why

Two lines in the plan talk about merging, and at first reading they look like they disagree:

- SP-009, acceptance: "same product repeated dedups, **same image different supplier/variant no merge**, older price never
  replaces valid newer compatible price, source removal evidence".
- SP-007, implement: "evidence-aware album/adjacency/caption grouping, **multi-item collage/variants**, local OCR
  preprocessing/read price only with explicit evidence".

The reading this code follows, and it is main's reading rather than something the plan states outright, so it is written
here to be corrected rather than discovered:

- **Same photo from two different suppliers must never merge.** Two sellers offering the same stock photo are two
  offers, not one product; merging them would show one seller's price under another seller's product.
- **Two variants of one product from one supplier stay one row carrying its variants**, even when the variants share a
  photo. That is SP-007's rule and this milestone does not touch it.

If the plan's own words support a different reading when read in full, this note is what should be corrected first.

## What exists at this point

**The supplier is part of a picture's identity.** `ImageIdentity` carries the supplier, and `DuplicateClusterer` refuses to
join two pictures across suppliers on both of its paths: the byte-identical lookup, whose key now carries the supplier, and
the perceptual-hash comparison, which only unions two pictures when they are from the same offer. `BuildSanfBoxHandler`
stamps the supplier on every picture it hands over, so the rule is enforced with the data rather than with a comment.

Tests: `DuplicateClustererTests` - the same photo from two suppliers stays two offers, the same photo from one supplier
still collapses, and a near-identical photo across two suppliers is also two offers.

## What is not built yet

Everything else in the milestone: the automated validation statuses, the operator exception/correction/suppress workflow
with audit and evidence, the quality reports and the held-out benchmark with real denominators. None of it is started, and
this file will say so until a test says otherwise.
