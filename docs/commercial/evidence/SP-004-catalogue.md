# SP-004 — Canonical result and freshness model

Status: IN PROGRESS. This file records what is built, what the acceptance list covers, and what is next. Nothing
here is claimed as acceptance until a test that ran says so.

## What exists at this point

The domain model, extending the catalogue types the earlier milestones already had rather than replacing them:

- `Money` now carries an optional currency. A source that did not state a currency has not told us it is EGP, and
  `IsKnown` is true only for a positive amount in a stated currency. Zero and absent stay different facts.
- `PriceKind` gained `Wholesale`, `Retail`, `Online`, `Volume`, `Audience` and `Unknown`. `Unknown` is a number the
  source printed without saying what it buys; it is kept and never promoted to a unit price.
- `PriceTier`: a price with the band it applies to, the audience it is for, the sale unit, and a `Calculated` flag so
  a computed number is never passed off as a source fact. Tiers that cannot be true are refused at construction.
- `OfferPriceRevision` and `PriceBook`: revisions are kept rather than overwritten, and the current price is the
  newest compatible evidence by effective time - never the fullest row, never the oldest. An import that arrives
  late carrying an older date does not become current; a revision dated after the moment asked for is not that
  moment's price; a price older than the window is returned as `Stale`, and no usable date is `Unknown`.
- `ForQuantity`: a stated band beats a general price that also covers the quantity, and two bands of the same kind
  that overlap and disagree answer no price rather than one of the two.
- `SupplierOffer`: the source's own SKU (never generated), variant, sale unit, units per carton, minimum order
  quantity, stock as `Unknown`/`InStock`/`OutOfStock`/`Known(count)`, and the account that owns it.
- `CatalogueProduct`: identity key, a title that says whether it was inferred, and the source's category kept apart
  from the approved one - `CategoryForDisplay` prefers the approved category and never invents one.
- `FieldEvidence`: one field with its own excerpt or image region, its own source, its own confidence and its own
  review state. A model reading needs a person before it may publish; a source's own text does not.

## Acceptance list, as tests

`tests/SanfBox.Tests.Unit/CatalogueModelTests.cs`, 17 tests, all passing: same SKU at two suppliers is two offers;
source category and approved category kept apart; absent price is unknown and never zero; an amount in an unknown
currency is not a price; absent stock is unknown while a stated zero is a known count; each tier answers for its own
band; two overlapping bands that disagree answer nothing; the newest price wins and the old stays readable; a late
observation with an older date does not become current; a future-dated revision is not the current price; an old
price is stale rather than current; a field the source does not state stays absent; a model reading needs review;
an offer belongs to one account; a carton price and a unit price are two facts about one offer; a tier that cannot
be true is refused.

## A mistake caught before it landed

While starting this milestone I wrote new `PriceTier`, `PriceBook`, `Offer` and `FieldEvidence` types without first
reading what the catalogue namespace already held, and in doing so overwrote the existing `Money.cs`. The compiler
caught the duplicate `PriceKind`, the overwritten file was restored from git, and the new types were deleted. The
model above extends what exists instead: `Money` gained an optional currency, `PriceKind` and `FieldSource` gained
members, and the new types are ones the namespace did not already have (`SupplierOffer`, `CatalogueProduct`,
`PriceTier`, `OfferPriceRevision`, `PriceBook`, `FieldEvidence`). Nothing was lost, and the diff of this milestone
shows the restoration rather than a rewrite.

## Next

- The storage: tables for offers, price revisions, tiers and field evidence, with both engines' migrations, and a
  store whose reads are scoped by account.
- The database tests: the same acceptance rows against real SQL Server and PostgreSQL, plus the scoped-query check
  that one account's rows never appear in another's read.
- The pack-ownership half of the two-account isolation matrix from SP-002, which this milestone inherits: a test
  that refuses one account another account's pack, cache row or progress.
- The routes.
