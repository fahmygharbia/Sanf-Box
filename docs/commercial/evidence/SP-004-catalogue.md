# SP-004 — Canonical result and freshness model

Status: PARTIAL. Everything in this file is built and the tests named here ran; what remains is under "Next". Nothing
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

`tests/SanfBox.Tests.Unit/CatalogueModelTests.cs`, 16 tests, all passing (sixteen `[Fact]` methods and no theories, so the number is the number of methods in the file): same SKU at two suppliers is two offers;
source category and approved category kept apart; absent price is unknown and never zero; an amount in an unknown
currency is not a price; absent stock is unknown while a stated zero is a known count; each tier answers for its own
band; two overlapping bands that disagree answer nothing; the newest price wins and the old stays readable; a late
observation with an older date does not become current; a future-dated revision is not the current price; an old
price is stale rather than current; a field the source does not state stays absent; a model reading needs review;
an offer belongs to one account; a carton price and a unit price are two facts about one offer; a tier that cannot
be true is refused.

## Storage

Six tables, additive beside what exists, with migrations for both engines (`CatalogueSchema`):

- `CatalogueProducts` (account, identity key, title and whether it was inferred, source category, approved category,
  first observed) with a unique index on account and identity key, so one identity cannot exist twice in one account.
- `CatalogueVariants` (product, name), cascading from the product.
- `Offers` (account, supplier, optional product, the source's own SKU, variant, sale unit, units per carton, minimum
  order, stock state and optional count, source update time).
- `OfferPriceRevisions` (offer, effective time, observed time, source, source reference), cascading from the offer.
- `OfferPriceTiers` (revision, kind, amount at 18,2, currency of up to three letters or null, band, audience, sale
  unit, calculated), cascading from the revision.
- `FieldEvidence` (account, offer or product, field, value, source, excerpt, region, confidence, review, observed at).

Every row a person reads carries the account that owns it, so a scoped read is a filter rather than a convention.

## Pack ownership, the half of SP-002's isolation matrix that was missing

A build belonged to nobody once it had an id: any signed-in account could read another account's build progress, stop
their build, and download their pack by guessing the id - and the cached path, the one a restart takes, served the
bytes with no account check at all.

The fix, after review found the first attempt incomplete:

- `GET /api/packs/progress/{id}` and `POST /api/packs/{id}/cancel` answer 404 unless the build belongs to the account
  asking - the same answer as an id that does not exist, so an id confirms nothing.
- `PackCache` gained an owner column and its key became (account, kind, value): a cached pack belongs to the account
  whose build produced it, a second account building the same supplier gets its own row instead of replacing the
  first one's, and the cached download checks the owner.
- Both download paths fail closed: a pack with no owner - including every row written before the column existed - is
  served to nobody. The first version only refused when a non-empty stored owner differed, so an ownerless pack passed.

Tests, and what each one actually reaches:

- `BuildOwnershipTests` pins the registry rule, including a build started with no account, which cannot be claimed by
  whoever asks first.
- `ABuildBelongsToTheAccountThatStartedIt` starts a real registry entry for the owner and drives progress and cancel
  over HTTP as both accounts: the owner reads and cancels, the other account gets 404 from both.
- `ACachedPackIsServedToTheAccountThatBuiltItAndToNobodyElse` writes a real cache row through the store - which is the
  state a restart leaves - and drives the download over HTTP: the owner gets the DOCX, the other account gets 404 for
  the DOCX and the PDF, and an ownerless row answers 404 to both. This is the path that was leaking.

Still not driven end to end: a download from the in-memory pack built by a real build, because a real build needs a live
source and a full document. The rule there is the same code shape as the cached path, and it fails closed the same way,
but it is not observed by a test and this file does not claim it is.

## The routes

Five endpoints across four paths - the list and the single offer are two of them - all requiring a session, each answering for the
signed-in account and nothing else:

- `GET /api/catalogue/offers` and `GET /api/catalogue/offers/{id}`, with the revisions and tiers included;
- `POST /api/catalogue/offers`, which takes the supplier, the source's SKU, the variant, the sale unit, the carton
  count, the minimum order and the stock as a state with an optional count;
- `POST /api/catalogue/offers/{id}/prices`, which appends a revision with its own effective time and returns the
  current price with its freshness;
- `GET /api/catalogue/products`, with the source category and the approved one kept apart.

A row belonging to another account answers 404, not 403: a wrong id must not confirm that an offer exists. A price in
a currency that is not a three-letter code is refused with 400 by the domain, not silently stored.

Four HTTP tests in the database project: an offer saved through the API comes back for its owner by id and in the
list; another account gets 404 by id and does not see it in the list; two price revisions append and the newest by
effective time is the current one while the older stays readable; a price in `egp` is refused.

## A date that does not parse is refused, not treated as now

`POST /api/catalogue/offers/{id}/prices` used to fall back to `UtcNow` whenever the supplied `effectiveAt` failed to
parse, so a mangled date on an old price would have made it look current - the silent freshness error this milestone
exists to prevent. An omitted date still means now, which is what someone entering a price today means; a date that was
supplied and does not parse answers 400 with the format to use. Two tests cover both halves: the mangled date is
refused and leaves no revision behind, and the omitted date is accepted.

## The store and its database tests

`EfOfferStore` takes the account asking on every method and has no method that reaches a row without it: the offer
carries the account, a revision is read through its offer, and a tier is read through the revision and its offer.
Saving an offer appends revisions it does not already hold, so a re-import adds a price rather than rewriting one.

`tests/SanfBox.Tests.Database/CatalogueDatabaseTests.cs` runs the same eight checks on SQL Server and PostgreSQL:

- an offer round-trips with its revisions and tiers, including a price the source printed without a currency, which
  comes back with none rather than a guess;
- saving the same offer twice does not duplicate its revisions or its tiers;
- a product identity is unique inside its account, and a second row with the same identity is refused by the database;
- another account cannot read an offer through its id, by find or by list;
- **a revision is unreadable through a foreign root**: the offer id is real and known, and the other account gets
  nothing;
- **a tier is unreadable through a foreign revision**: the revision id is real and known, and the other account gets
  nothing. This is the case worth naming, because ownership of a tier is by its parent and this is what proves no
  read path reaches it without going through the root;
- evidence is scoped to its account and comes back with its excerpt;
- an offer cannot be moved to another account by saving it again with a different owner.

## A test that named a table, fixed to derive one

`AnOlderSchemaUpgradesToTheCurrentOne` used to name `SupplierAudits` as the table that must be absent three migrations
back. Adding the catalogue migrations moved that table to the "already there" side of the sentinel, so the test failed
on both engines - the second time a hand-written schema fact has broken a test in this program.

It now derives the step instead: it reads the applied migration list, finds the newest migration that creates a table
by reading that migration's own `UpOperations`, migrates to the point just before it, asserts the tables it creates are
absent, upgrades, and asserts they are present and that nothing the older schema had was lost. No table name appears
in the test, so the next migration does not break it. If no migration in the assembly creates a table, the test skips
and says so rather than passing on nothing.

The lookup that derivation depends on is itself covered: `EveryMigrationIdFindsItsOwnClassByTheNameItCarries` in the
integration tests checks that every migration id maps to exactly one class per engine, so the derivation cannot
quietly start finding nothing. That test found a real gap while being written - the first version of the lookup
ignored the namespace and matched two classes per name - which is why it asserts one match in each engine's namespace.

## An existing expectation that had to change, and why

`StoreFieldRuleTests.ShopifyTakesItsCurrencyFromTheShopAndPrintsNoneWhenTheShopSaysNothing` asserted that a shop which
states no currency produces `string.Empty` in the price. Once money can hold "no currency", an empty string is a code
that looks like a currency and is not one, so the source now passes null and the test asserts null. The rule the test
exists for - nothing is printed when the shop says nothing - is unchanged; only the representation of "unknown"
changed. Three source tests failed on this before it was fixed, which is how it was found.

## A mistake caught before it landed

While starting this milestone I wrote new `PriceTier`, `PriceBook`, `Offer` and `FieldEvidence` types without first
reading what the catalogue namespace already held, and in doing so overwrote the existing `Money.cs`. The compiler
caught the duplicate `PriceKind`, the overwritten file was restored from git, and the new types were deleted. The
model above extends what exists instead: `Money` gained an optional currency, `PriceKind` and `FieldSource` gained
members, and the new types are ones the namespace did not already have (`SupplierOffer`, `CatalogueProduct`,
`PriceTier`, `OfferPriceRevision`, `PriceBook`, `FieldEvidence`). Nothing was lost, and the diff of this milestone
shows the restoration rather than a rewrite.

## Next

Nothing in this milestone is outstanding. The routes are in "The routes" above; the pack-ownership half of SP-002's isolation matrix
is in "Pack ownership" above; the acceptance list's clauses are the tests named under it; and the last item this file carried - the
directory screen's visual check inherited from SP-003 - is done by the browser walk, which drives that screen against a running API and
a real database (`evidence/SP-015-walks.md`, run 50307649319 step 13).

What the row still cannot claim is owner acceptance, which is not ours to give.
