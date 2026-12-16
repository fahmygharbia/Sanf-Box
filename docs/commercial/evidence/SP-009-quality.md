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

**A picture with no supplier never merges with another.** The supplier is stamped from the channel handle, which is a
struct: a caller that skips the front-end check hands over `default(ChannelHandle)` and an empty value. An empty value is
a missing identity, not a shared key - treating it as one would merge every supplier into one, which is exactly the rule
this milestone keeps. The choice made here is the stricter of the two the review offered: **a picture with no supplier is
its own offer and can never merge**, and the byte-identical path skips it entirely rather than keying on an empty supplier.
The build itself also refuses a source with no identity, with a named sentence, before any clustering happens - the same
way the rest of the handler refuses a source it cannot name. Tests: three spellings of an empty supplier (null, empty,
whitespace) each keep two pictures apart, and the same hole is tested where it was: `EmptyIdentityBuildTests` runs a build
whose lookup says Found but carries a default handle and asserts the build is refused by name before any clustering
happens. That handler-level test asserts the refusal rather than "two offers stay apart" because refusing is the choice
made here - with the build refused there are no rows to merge.

## A benchmark with real denominators, and what it does not prove

`PackQualityBenchmarkTests` runs the real handler over a fixed set of synthetic supplier posts - three products and two
posts that are not products (a greeting and a bare offer) - and computes precision and recall by name instead of asserting
by eye. On that set: three rows, precision 1.0, recall 1.0. The numbers are in the assertion messages, so a change that
lowers them fails with the count and the names rather than with a bare inequality.

What it does not prove: the set is synthetic, small and written by the person who wrote the reader. It is the harness and
the arithmetic, so a larger set of authorised supplier groups can be dropped in without changing how the score is worked
out. No claim about real supplier data is made here, and the plan's "held-out" requirement is not satisfied until the set
is data the reader was not tuned on.

## What is not built yet

Everything else in the milestone: the automated validation statuses, the operator exception/correction/suppress workflow
with audit and evidence, the quality reports and the held-out benchmark with real denominators. None of it is started, and
this file will say so until a test says otherwise.
