# SP-008 — Configurable providers and budget

Status: IN PROGRESS. Nothing here is claimed as acceptance until a test that ran says so.

## What exists at this point

**The providers run in the order the operator chose, and a disabled one never runs.** `VisionReaderChain` takes the
readers, an order and a disabled list, and applies both before anything is called:

- a disabled provider is never invoked - not as the primary, not as the fallback;
- an order that names a provider we do not have, or leaves one out, does not drop the one that exists: the named ones run
  first and the rest follow in their own order;
- a chain with nothing enabled fails as a chain, with a sentence that says so and without the quota flag set, so the
  caller reads the posts locally rather than reaching for something paid - the plan's "no forced paid fallback";
- every provider failing reports which failed and why, and the quota flag is true only when every one of them was out of
  quota.

Tests: `VisionReaderChainTests`, six cases - the chosen order, a disabled provider never invoked even as the fallback,
nothing enabled, a failed primary handing over, all failing, and an order naming a provider that does not exist.

## What this does not do yet

The chain is built and tested, but nothing constructs it from configuration: the hosts still build the old two-reader
fallback. Wiring `Vision:Order` and `Vision:Disabled` into the API and the CLI, and the admin toggle the plan asks for,
are the next slices. The budget and rate limits, the cost record, and rotating a key without a rebuild are not started.

## Open items

- Wire the chain from configuration in both hosts.
- Per-call and total budget, rate and concurrency limits, with the record the plan asks for.
- Key rotation without a rebuild, and the admin toggle over API and UI.
