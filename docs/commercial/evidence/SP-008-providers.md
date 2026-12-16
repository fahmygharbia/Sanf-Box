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

**The decision about whether to pay at all is tested where it is made.** Before a build starts, `PackPlan` decides the
mode and the provider from the operator's settings, and two of its rules are the plan's acceptance items: the local-only
switch wins over every key, and a provider the operator switched off is never chosen even when its key is present and
valid. Both had no test; they have three now (`PackPlanProviderTests`) - local-only with keys present still reads
locally, a disabled Gemini with both keys present picks Cloudflare, and nothing enabled means no provider at all. These
run against fakes, so no call is made and nothing is spent.

**The API builds the chain from the decision.** The provider the plan chose runs first, the other follows only if the
first cannot answer, and any provider the operator switched off is not in the chain at all: `PackPlanDecision` now carries
the disabled list, so the chain that runs and the decision that chose it cannot disagree. Tests: the disabled provider is
absent from the chain's list while the enabled one is present, and both are absent when the operator switched both off.

**Both hosts now build the chain.** The CLI reads `Vision:Order` and `Vision:Disabled` from configuration and passes them
to the same chain the API builds from the plan, so a provider switched off in configuration is not called by either host.

## What this does not do yet

The admin toggle over API and UI, the budget and rate limits, the cost record, and rotating a key without a rebuild are not
started. The binding is tested too: `VisionOptionsBindingTests` reads `Vision:Order` and `Vision:Disabled` through the same
`Configure<VisionOptions>` both hosts use, checks that a settings file saying nothing leaves both empty rather than
inventing, and that what the binding produces is what decides who runs first in the chain.

## Open items

- Wire the chain from configuration in both hosts.
- Per-call and total budget, rate and concurrency limits, with the record the plan asks for.
- Key rotation without a rebuild, and the admin toggle over API and UI.
