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

## The ceiling on spending is checked before the call, not after

`ProviderBudget` holds a daily count per provider and a cap on calls in flight at once, and the chain asks it for
permission before each provider call. A refused call is a call that is never made, so nothing is paid for and the failure
names which limit was hit rather than pretending the provider broke:

- the daily limit is per provider, so one provider running out does not stop the other;
- the concurrency cap is on calls in flight, and releasing a call lets the next one through - it is not a lock;
- every allowed call is recorded with its provider, time, outcome and model, and a refused call is not recorded as a spent
  one;
- limits that make no sense are corrected to 1 rather than taken literally, because a zero limit is a configuration
  mistake and a silent zero would look like a broken provider.

Both hosts build one budget from `Vision:MaxCallsPerDay` and `Vision:MaxConcurrentCalls` (finite defaults: 200 a day, two
at once) and hand it to the chain. It is a singleton on purpose: a budget rebuilt per request would count every request as
the first one and no limit would ever be reached. Tests: `ProviderBudgetTests`, seven cases, and a chain case proving a
refused call is never made.

**The ceiling fails closed.** A budget starts with its allowance *unestablished* rather than at zero spent. `HydrateAsync`
is what establishes it, and only after the schema is known to be current; a store that throws leaves it unestablished, and
an unestablished budget refuses every paid provider with its own reason (`AllowanceUnknown`) and a sentence that says the
reading will be local. The same rule covers the CLI, which has no database of its own: its budget is never established, so
the paid path stays shut there instead of resetting its allowance on every invocation. Tests: a store that throws means
the provider is never called and the chain fails with the reason, and a budget with no store refuses paid calls.

**The count and the record survive a restart.** Both are kept in the product's own database: `ProviderUsage` holds one row
per provider per UTC day, `ProviderCalls` holds one row per allowed call with its outcome and model, and the two are
written in one unit of work so they cannot disagree after a crash. The budget reads the day's counts when the host starts,
so a restart inside the day does not hand out a fresh allowance; a store that cannot be read is logged and the counters
start from zero rather than stopping the app from answering. The CLI has no database of its own, so its budget stays per
run - said here rather than implied. Tests: `ProviderBudgetRestartTests` - a restart after the day's allowance is spent
refuses the next call, a restart with allowance left keeps exactly what is left, and yesterday does not count against
today.

## What is still open

- The admin toggle over API and UI.
- The CLI's budget is per run, not persisted: it has no database of its own.
