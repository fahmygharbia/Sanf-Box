# SP-006 — Source acquisition and lifecycle

Status: IN PROGRESS. This file records what is built so far. Nothing here is claimed as acceptance until a test that
ran says so.

## What exists at this point

**A typed source result.** `src/SanfBox.Domain/Sources/SourceNotice.cs` says how much of a source was actually read:
`Complete` only when the source ran out by itself, `Capped` when a page or product ceiling stopped it, `Partial` when a
later page failed after earlier ones succeeded. Each notice carries the stop reason, the pages and products read, the
ceilings in force, and the sentence a pack prints. `ClaimsFullHistory` is true only for a read that ran out on its own,
which is the rule the plan asks for: nothing may present a partial read as the whole shop.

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
| The rest of the adapters (Zid, WooCommerce, EasyOrders, custom) | **Not wired** to `SourceNotice` yet |

## Open items

- The other store adapters still end their loops silently: they return a catalogue with no notice, which defaults to
  `Complete`. Until each is wired, their reads are the ones this milestone exists to make honest.
- The Telegram channel source has no notice either; a private or empty channel is a refusal today, but a channel read
  that stops early is not reported.
- Nothing yet refuses an ineligible source (private, unavailable) with a typed result at the boundary the plan describes.

## Next

- Wire the remaining store adapters, then the Telegram channel source.
- Carry the notice into the pack so a capped or partial read prints its sentence.
- Then the source date range and post count caps at the request boundary, with the same typed result.
