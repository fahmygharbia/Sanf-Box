# SP-008 — Configurable providers and budget

Status: IN PROGRESS. Nothing here is claimed as acceptance until a test that ran says so.

## The providers run in the order the operator chose, and a disabled one never runs

`VisionReaderChain` takes the readers, an order and a disabled list, and applies both before anything is called:

- a disabled provider is never invoked - not as the primary, not as the fallback;
- an order that names a provider we do not have, or leaves one out, does not drop the one that exists: the named ones run
  first and the rest follow in their own order;
- a chain with nothing enabled fails as a chain, with a sentence that says so and without the quota flag set, so the
  caller reads the posts locally rather than reaching for something paid - the plan's "no forced paid fallback";
- every provider failing reports which failed and why, and the quota flag is true only when every one of them was out of
  quota.

Tests: `VisionReaderChainTests`, six cases - the chosen order, a disabled provider never invoked even as the fallback,
nothing enabled, a failed primary handing over, all failing, and an order naming a provider that does not exist.

## The decision about whether to pay at all is tested where it is made

Before a build starts, `PackPlan` decides the mode and the provider from the operator's settings, and two of its rules are
the plan's acceptance items: the local-only switch wins over every key, and a provider the operator switched off is never
chosen even when its key is present and valid. Both had no test; they have three now (`PackPlanProviderTests`) -
local-only with keys present still reads locally, a disabled Gemini with both keys present picks Cloudflare, and nothing
enabled means no provider at all. These run against fakes, so no call is made and nothing is spent.

## Both hosts build the chain, and the decision travels with it

The API builds the chain from the plan's decision: the chosen provider runs first, the other follows only if the first
cannot answer, and a provider the operator switched off is not in the chain at all. `PackPlanDecision` carries the
disabled list, so the chain that runs and the decision that chose it cannot disagree. The CLI builds the same chain from
`Vision:Order` and `Vision:Disabled`.

The binding is tested as well: `VisionOptionsBindingTests` reads both keys through the same `Configure<VisionOptions>`
the hosts use, checks that a settings file saying nothing leaves both empty rather than inventing a default, and that
what the binding produces is what decides who runs first in the chain.

## A key can be rotated without a rebuild

The readers resolve the key at the moment of the call, not when they are constructed, so a key saved between two calls is
the key the second call uses - and a key that is removed stops the call instead of being served from something remembered.
Tests: `ProviderKeyRotationTests`, two cases - the second request carries the newly saved key with no restart and no new
reader, and a removed key means no request at all.

## What is still open

- Per-call and total budget, rate and concurrency limits, with the cost record the plan asks for.
- The admin toggle over API and UI.
