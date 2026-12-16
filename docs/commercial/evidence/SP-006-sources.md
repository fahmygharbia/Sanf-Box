# SP-006 — Source acquisition and lifecycle

Status: IN PROGRESS. This file records what is built so far. Nothing here is claimed as acceptance until a test that
ran says so.

## What exists at this point

**A typed source result.** `src/SanfBox.Domain/Sources/SourceNotice.cs` says how much of a source was actually read:
`Complete` only when the source ran out by itself, `Capped` when a page or product ceiling stopped it, `Partial` when a
later page failed after earlier ones succeeded. Each notice carries the stop reason, the pages and products read, the
ceilings in force, and the sentence a pack prints. `ClaimsFullHistory` is true only for a read that ran out on its own,
which is the rule the plan asks for: nothing may present a partial read as the whole shop.

**Every store adapter is wired to it.** Zid, WooCommerce, EasyOrders and the custom adapter each track why their loop
ended and report the same way Shopify does: a page that failed after the first is partial, a ceiling is capped, running
out is complete. The shared rule lives in one place - `SourceNotice.For` - so the five adapters cannot drift into
answering the same event differently.

**Shopify is wired to it.** `ShopifyStoreSource` now tracks why its page loop ended: a failed page after the first is
`Partial` with the page that failed, reaching the page ceiling with every page full is `Capped` (page cap), passing the
product ceiling is `Capped` (product cap), and running out is `Complete`. The ceilings are constructor parameters with
the old constants as defaults, so a test can reach them without 400 pages of fixture.

## Acceptance list, as tests

| Acceptance item | Where it stands |
|---|---|
| Fixtures per supported existing adapter | Shopify only so far: `StorePaginationTests` |
| Multiple pages and variants | `StorePaginationTests.ShopifyIsWalkedUntilTheShopRunsOut` (3 pages, 577 products) and the new cap tests |
| A later page failing leaves a partial read | `StorePaginationTests.APageThatFailsAfterTheFirstLeavesAPartialReadThatSaysSo` |
| Cap and partial handling | `AShopWithMorePagesThanTheCeilingIsCappedRatherThanCalledComplete`, `AProductCeilingStopsTheReadAndTheNoticeSaysWhatWasRead` |
| No claim of full history | `ClaimsFullHistory` asserted false in both capped and partial tests |
| Private or unavailable source, no successful-use charge | **Not built in this milestone yet** |
| Facebook page or group import path | **Not built**; direct files work (SP-005) |
| The rest of the adapters (Zid, WooCommerce, EasyOrders, custom) | Wired. Zid has a partial-page test; WooCommerce, EasyOrders and the custom adapter share the same rule through `SourceNotice.For` but have no test of their own yet |

## A page that answers nothing properly is not a shop that ran out

`ReadPage` returned zero for an explicit `products: []` and for a body with no products array at all, and the loop read
any zero as "the shop has no more" - so a malformed 200 claimed the whole catalogue had been read. The two are now
different facts: an explicit empty array is the shop running out, a missing or non-array `products` is a failed page
(partial when earlier pages succeeded, refused when it is the first page). Tests cover all three shapes: `products: []`,
no `products` key, and `products` as an object.

## Open items

- WooCommerce, EasyOrders and the custom adapter have no test of their own for the notice; they share the rule with
  Zid and Shopify, which is weaker evidence than a fixture per adapter.
- The Telegram channel source has no notice either; a private or empty channel is a refusal today, but a channel read
  that stops early is not reported.
- Nothing yet refuses an ineligible source (private, unavailable) with a typed result at the boundary the plan describes.

## Next

- Wire the remaining store adapters, then the Telegram channel source.
- Carry the notice into the pack so a capped or partial read prints its sentence.
- Then the source date range and post count caps at the request boundary, with the same typed result.
