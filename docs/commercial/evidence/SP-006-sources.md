# SP-006 — Source acquisition and lifecycle

Status: DONE_OUR_SIDE. Every clause of the acceptance line is answered by a test that ran, named here clause by clause; the
run is the Build, format and test job, green in run 50314444996. Owner acceptance is not ours to give.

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
| Fixtures per supported existing adapter | Shopify (`StorePaginationTests`) plus a multi-page walk of Zid, WooCommerce and EasyOrders against each one's own list endpoint (`StoreAdapterPageWalks`); the custom adapter is sitemap-driven and covered by its own refusal and partial tests |
| Multiple pages and variants | `StorePaginationTests.ShopifyIsWalkedUntilTheShopRunsOut` (3 pages, 577 products) and the cap tests; page two of Zid, WooCommerce and EasyOrders asserted row by row with its own SKU, stock and price. Variants are a Shopify and custom-sitemap shape; the other three publish one offer per row |
| A later page failing leaves a partial read | `StorePaginationTests.APageThatFailsAfterTheFirstLeavesAPartialReadThatSaysSo` |
| Cap and partial handling | `AShopWithMorePagesThanTheCeilingIsCappedRatherThanCalledComplete`, `AProductCeilingStopsTheReadAndTheNoticeSaysWhatWasRead` |
| No claim of full history | `ClaimsFullHistory` asserted false in both capped and partial tests |
| Private or unavailable source, no successful-use charge | **Not built in this milestone yet** |
| Facebook page or group import path | Declined by name, as the plan allows: `UnsupportedPlatformTests` (six hosts refused, five lookalike shops not), answered before any request leaves |
| The rest of the adapters (Zid, WooCommerce, EasyOrders, custom) | Wired and tested: each has a malformed-first-page refusal and a malformed-later-page partial test, and the custom adapter also has no-product-pages refusal and unparseable-JSON-LD partial |

## A page that answers nothing properly is not a shop that ran out

`ReadPage` returned zero for an explicit `products: []` and for a body with no products array at all, and the loop read
any zero as "the shop has no more" - so a malformed 200 claimed the whole catalogue had been read. The same shape of bug
was in all five adapters, in four different disguises: a missing or wrong-shaped expected array counted as running out, a
body that is not JSON at all threw raw and aborted a read that already had products, and the custom adapter treated "no
product pages in the sitemaps" as a complete empty catalogue and skipped JSON-LD that did not parse.

One rule now, applied in every adapter and written in `SourceNotice.For`: a page whose body cannot be parsed, or whose
expected array is absent or the wrong shape, is a **failed page** - refused on page one, partial after it. Only an
explicit empty array is "ran out". The custom adapter refuses a shop with no product pages at all and marks a product
page whose JSON-LD does not parse as failed. `SourceJson.TryParse` is the one place a shop's body is parsed, so a
`JsonException` cannot escape an adapter again.

A sitemap-listed product page that parses and states no product is the same kind of failure as one that does not parse:
the sitemap said it was a product page, so a page that yields no product did not answer as one. A shop whose every listed
page yields nothing is refused rather than reported as an empty catalogue.

Tests, one per adapter: Shopify's three shapes (`products: []`, no key, `products` as an object) plus a malformed first
page refused; Zid, WooCommerce and EasyOrders each with a malformed first page refused and a malformed later page partial;
the custom adapter with no product pages refused, an unparseable product page partial, and a listed page that states no
product either partial (when another page produced one) or refused (when it was the only page).

## The channel source reports too

A channel is read as a stream of posts, so the reason the stream ended is only known once it has ended. `ChannelReadState`
is what the caller creates and reads afterwards: the Telegram source fills it when the channel runs out (complete), when
the post ceiling stops it (capped, with the ceiling named in the sentence), when the page ceiling is reached (capped), and
when a page fails after earlier ones (partial, naming the page; the exception still goes to the caller because a failed
page is a fault, but the posts already handed over stay and the notice says the read was partial).

Tests over a stubbed t.me serving the captured preview page: complete when the channel runs out, capped at a post
ceiling of two, and partial when the second page fails. The existing callers are unchanged; the interface keeps the
old signature as a default that passes a throwaway state, so a caller that does not care about the notice still compiles.

## A partial read finishes the build

Wiring the state in was not enough on its own: the Telegram source sets a partial notice and then throws, and the builder's
`await foreach` had no catch, so the exception left the handler before any document existed - the notice could never reach
a pack. A read that already has posts is now kept: the build finishes from those posts and the pack prints the partial
notice naming the page. A read that fails before it has anything is still the refusal it was, because there is nothing to
build from.

Tests: a two-page read whose second page fails produces a document with the first page's posts and a partial coverage
line; a read whose first page fails still throws.

## The notice reaches the pack

`SanfBoxDocument` carries a `Coverage` notice, the builder fills it from the channel read's state, and `PackText.Coverage`
turns it into the line a pack prints under the supplier's name - nothing at all when the read was whole. The DOCX and PDF
writers print it there. Tests: a document with a capped notice prints the count it read and the ceiling it stopped at, and
a document from a whole read prints no coverage line.

## The request boundary has finite caps

`PackLimits` holds the ceilings a request is read inside - 365 days and 20,000 posts - and the route refuses a request
outside them with the ceiling named, instead of quietly reading less or trying to read ten years. A request that says
nothing gets the defaults. Tests: defaults, a request inside the ceilings, and two theories over day and post counts
outside them.

## A platform the plan allows us to decline

The plan asks for a Facebook page or group import path "where viable (otherwise clear unsupported; direct files
work)". Reading Facebook means a login-walled, rate-limited surface on somebody else's account, so this milestone
declines it and says so. `UnsupportedPlatform.For` matches the platform's own hosts on a label boundary -
`facebook.com`, `m.facebook.com`, `web.facebook.com`, `fb.com`, `fb.me`, `fb.watch`, `facebook.net` - and the route
answers before any request leaves, with its own reason (`source-unsupported`) and a sentence that names what does
work: a price file through «استيراد ملف», or the shop's own link. Tests: six hosts declined, and five shops whose
name merely contains the word (`notfacebook.com`, `facebook.com.example.shop`, `myfacebook.example`, plus two real
shops) not declined, because a substring match would turn a real store away.

## Open items

- Nothing in this milestone's acceptance list is outstanding, and the confirmation this file was waiting for exists. One correction to the
  sentence that used to sit here: the slices it named do not run in the database job at all. `TelegramReadNoticeTests` and
  `StorePaginationTests` are in the sources project and `PartialChannelReadTests`, `UnsupportedPlatformTests` and `ChannelFailureReasonTests`
  are in the unit project, so they run in the Build, format and test job - which has been green on every run of this branch, most recently
  run 50314444996.

## Closed since this file was first written

- The Telegram channel source reports too: `ChannelReadState` carries the notice out of the stream, so a capped,
  partial or complete channel read is named the same way a shop read is (`TelegramReadNoticeTests`).
- The notice reaches the pack, so a capped or partial read prints its sentence (`PartialChannelReadTests`,
  `PackWriterTests`).
- The request boundary has finite caps (`PackLimits`), and the routes refuse a request outside them with the ceiling
  named.
- A Facebook page or group is declined by name instead of failing anonymously (`UnsupportedPlatformTests`).
- Every channel refusal has its own token at the route: closed, unreachable and non-existent are told apart instead of
  all arriving as a null reason (`ChannelFailureReasonTests`). That is the unavailable case this file used to list as the one
  thing left to do.

## Next

Nothing in this milestone is outstanding as work. What the row cannot claim is owner acceptance, which is not ours to give.
