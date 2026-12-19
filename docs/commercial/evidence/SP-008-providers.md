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

Tests: `VisionReaderChainTests`, nine cases - the chosen order, a disabled provider never invoked even as the fallback,
nothing enabled, a failed primary handing over, all failing, an order naming a provider that does not exist, a refused
call never being made, a store that throws leaving the paid path shut, and a model change inside the day not buying a
fresh allowance (described at the end of this file). The order and the disabled list
match on `Provider`, the identity that does not move when the model changes; before that they matched the reader's name,
which for the real readers includes the model, so neither list had ever matched a provider the settings screen names.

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
after the schema is known to be current, so a restart inside the day does not hand out a fresh allowance. Tests:
`ProviderBudgetRestartTests` - a restart after the day's allowance is spent refuses the next call, a restart with
allowance left keeps exactly what is left, and yesterday does not count against today.

**Neither host can spend without a durable count.** A store that cannot be read does not start the counters from zero:
`HydrateAsync` throws, the allowance stays unestablished, and every paid provider is refused with `AllowanceUnknown` and
a sentence that says the reading will be local. The app still answers; what it does not do is hand out a free day. The CLI
registers no usage store at all, so its allowance is never established and it refuses paid providers outright rather than
resetting a per-run allowance on every invocation.

## What is still open

- The toggle's screen exists and was wrongly recorded as missing. `frontend/` is an Angular 20.3 app on this branch with
  eleven routes, and `/admin/access` is the local-only, Gemini and Cloudflare screen, wired to `GET` and `POST /api/settings`;
  `/admin/suppliers`, `/admin/directory` and `/admin/keys` are there too, so the toggle was never half a milestone.
  What the frontend should become is not ours to describe: `UX-EXPERIENCE.md` carries the owner's approved visual reference
  (`UI-REFERENCE-v3.html`) and the three independent shells it requires, with their target route families. That document
  outranks this file on the frontend, so this file records only what exists today and points there for what is required.
- One open decision on the ceiling itself, described at the end of this file: one number for the installation or one per
  provider.

## The ceiling had two holes, both closed in the SP-009 re-cut

**One allowance per provider, not per model.** The budget was keyed on `IProductVisionReader.Name`, and the real readers
name themselves `"Gemini " + model` and `"Cloudflare " + model`. The count was therefore per provider *and model*, so an
operator who changed the selected model inside the same UTC day was handed a fresh allowance: the plan's ceiling is per
provider, and a limit that moves when a setting moves is not a limit. The port now carries `Provider` (defaulting to
`Name`), Gemini answers `"gemini"` and Cloudflare `"cloudflare"` regardless of the model, and the budget, the usage rows
and the chain's order and disabled lists are keyed on it. The model still goes into the call record, so the audit trail
keeps the detail the ceiling must not depend on. Test: `ChangingTheModelDoesNotBuyAFreshDaysAllowance` spends a
one-call day on `gemini-2.5-flash` and asserts a call on `gemini-2.5-pro` is refused with the provider named.

**The increment is now the database's, not the process's.** `EfProviderUsageStore.RecordAsync` read the day's row and
wrote `Calls + 1` in application code, while the budget allows two calls in flight. Two completions could read the same
count and both write the same increment, and on the first two calls of a day both could see no row and one insert would
fail after its provider call had already been paid for. After a restart that undercounts spend, so the durable ceiling
was only as good as that write. The increment is now one statement the engine applies atomically: `INSERT ... ON
CONFLICT ... DO UPDATE SET Calls = Calls + 1` on PostgreSQL, and `UPDATE` then a guarded `INSERT` that turns a duplicate
key back into the increment on SQL Server. It commits in the same transaction as the call record, and a deadlock or lost
race is retried whole. Tests: `ConcurrentRecordingsAllLandInTheCount` (eight simultaneous recordings across two models of
one provider, then the count is 8 and the record holds 8 rows) and `ARestartReadsTheCountItWrote`, both in
`SanfBox.Tests.Database`, so they run against the real store on the real engine - the in-memory store cannot lose an
update, so a test against it would pass whatever the store did.

Status of that proof: the two database tests **skip on a machine with no engine** and are proved by the `Database` CI job
only. Until that job has run on this commit, the atomic increment is compiled and reasoned about, not observed.

### Open item for the owner

The plan's ceiling is per provider per day. `MaxCallsPerDay` is a single number shared by every provider, so a day's 200
calls can all be spent on one provider and none left for the other. Whether the ceiling should be one number for the
installation or one per provider is the owner's call; the code today is the single number, and the count is kept per
provider so either reading can be read off the same rows.

## Reviewed by hand before any engine ran it

The atomic increment and both migrations are still waiting for the `Database` job, so what follows is what was checked by
reading the code rather than by running it. It is written down so the job's result can be compared against it, and so a
failure has somewhere to start.

- The engine is chosen from `Database.ProviderName`: `Npgsql...` takes the `INSERT ... ON CONFLICT` statement, everything
  else takes the `UPDATE`-then-guarded-`INSERT`. A third engine added later would silently get the SQL Server syntax, which
  is the one thing to fix if one is ever added.
- The raw statement runs on the same context that opened the transaction, so it is inside it, and the call record commits
  with it. Neither statement touches a tracked entity, so there is no stale row in the change tracker to overwrite the
  increment.
- The values are passed as parameters, never concatenated: the provider name comes from settings and a hand-built string
  would be an injection point.
- The retry covers deadlocks, duplicate keys and serialization failures, all of which happen before the commit. The one
  residual risk is a failure that arrives after a commit has actually landed, which would count a call twice; nothing in
  the code can distinguish that from a commit that did not land, and over-counting refuses a paid call rather than allowing
  one, which is the safe direction.
- The SQL Server branch catches duplicate-key errors by number inside the statement, so the expected collision of two
  first-calls-of-the-day becomes the increment rather than an error the caller sees.
- `OperatorActions.RowKey` is `nvarchar(200)` and the index is `(RowKey, At)`: 200 characters plus a `datetimeoffset` is
  about 410 bytes, well inside the 900-byte key limit, so the index creates on both engines.

## The model names in the code are stale, and a benchmark on them would measure nothing

`ProviderModelCatalogue` names `gemini-2.5-flash`, `gemini-2.5-pro`, `gemini-2.5-flash-lite` and `gemini-2.0-flash`, and
`VisionOptions` defaults to `gemini-2.5-flash`. Checked against Google's own documentation on 17 December 2026: the current
lineup is the Gemini 4 family (`gemini-4-carbon`, `gemini-4-neon`, ...), `gemini-2.5-flash` is deprecated and no longer
selectable in AI Studio with requests routed to a newer model, and `gemini-2.0-flash` is shut down. So a benchmark that
names these models measures a redirect or an error rather than a model, and the vision reader's default points at one of
them. Sources: https://ai.google.dev/gemini-api/docs/models and https://ai.google.dev/gemini-api/docs/deprecations.

Open: which model each provider should be pointed at is a spend and quality decision, not a code decision, so it is recorded
here rather than changed. The catalogue also needs a rule that refuses a model id it cannot confirm exists, so this cannot
go stale silently again.

## The model ids, set on 17 December 2026

The catalogue used to name four ids - `gemini-2.5-flash`, `gemini-2.5-pro`, `gemini-2.5-flash-lite` and
`gemini-2.0-flash` - and `VisionOptions` defaulted to `gemini-2.5-flash`. Checked against Google's own pages on 17 December
2026 (https://ai.google.dev/gemini-api/docs/models and https://ai.google.dev/gemini-api/docs/deprecations), those four split
into three retired and one legacy-but-served: `gemini-2.5-flash` and `gemini-2.5-pro` are deprecated with requests routed to
newer models, `gemini-2.0-flash` is shut down, and `gemini-2.5-flash-lite` is not deprecated and remains available. So three
of the four could not be called - a benchmark on them would have measured a redirect or an error - while the fourth still
works for a configuration already using it.

What this build calls now, all confirmed on that date:
- `gemini-4-carbon` - the strongest reasoning tier.
- `gemini-4-neon` - the fast frontier tier.
- `gemini-4-hydrogen` - the efficient everyday tier, and the default `VisionOptions` now uses.
- `gemini-embedding-001` - the current embedding id, in place of `text-embedding-004`.
- Cloudflare's three ids are unchanged and confirmed against its documentation on the same date.

Three states, not two, because "not current" and "cannot be called" are different facts:

- **Offered** - the current ids the catalogue may set: `gemini-4-carbon`, `gemini-4-neon`, `gemini-4-hydrogen`,
  `gemini-embedding-001`.
- **Legacy but still served** - `gemini-2.5-flash-lite`. Google's deprecation page says on 17 December 2026 that it is not
  deprecated and remains available until further notice, so a configuration already pointing at it keeps working; the
  catalogue never offers it to a new one, and the reason and the checked date travel with it in
  `ModelConfirmation.Legacy`.
- **Retired** - deprecated past its shutdown date or shut down, and refused outright: `gemini-2.5-flash` and `gemini-2.5-pro`
  (deprecated 2025-06-17, shutdown 2026-12-01, routing to `gemini-3.5-flash-lite` and `gemini-3.8-flash`), `gemini-2.0-flash`
  (shut down 2026-06-01) and `text-embedding-004` (shut down 2026-01-14).

`ModelConfirmation` carries the ids with the day they were checked and the URL they were read from; the catalogue offers only
offered ids; and `GeminiVisionReader` refuses a retired or unknown id before it sends anything, so a stale configuration fails
at the first call instead of costing a run while an install on a legacy id keeps working. Tests: `ModelConfirmationTests` -
every id the screen offers is current, a legacy id is usable and not offered and its reason carries the date, a reader on a
legacy id calls it rather than refusing, the four retired ids are refused and not offered, an unknown id is unusable, the
confirmation carries its date and sources, and a reader handed a retired id refuses before sending anything. Mutation-checked:
dropping the refusal fails the reader test, and dropping an id from the offered set fails the catalogue test.

## The model choice is a spend decision, and here is the table

Read from Google's pricing and deprecation pages on 17 December 2026
(https://ai.google.dev/gemini-api/docs/pricing and https://ai.google.dev/gemini-api/docs/deprecations). Prices are per million
tokens, paid tier, USD.

| Model id | Input | Output (incl. thinking) | Free tier | Status on that date |
| --- | --- | --- | --- | --- |
| `gemini-3.5-flash-lite` | $0.30 | $2.50 | Free of charge | No shutdown date announced |
| `gemini-4-hydrogen` | $1.50 | $7.50 | Free of charge | Current |
| `gemini-4-neon` | $3.00 | $15.00 | Not available | Current |
| `gemini-4-carbon` | $4.00 | $20.00 | Not available | Current |

The default stays `gemini-4-hydrogen` until the owner chooses. For extracting a few fields from a product image the cheap tier
is probably enough and `gemini-3.5-flash-lite` is six times cheaper on input and eight times on output; for a shop whose images
are messy, the stronger tiers buy accuracy. Both hydrogen and flash-lite have a free tier, and carbon and neon do not, so a
pilot on the free path could run on hydrogen at no charge - but that is the owner's call, in one line, and this file is where
it is recorded when he makes it.

## Test data: real, but never in the repository

Real supplier data is allowed for testing and must never reach the public repository. A benchmark corpus lives outside the
tree - a gitignored local directory, or a directory fetched at run time into a temporary path - and nothing real is
committed: no supplier name, handle, price or image. The capture job keeps using the synthetic seed only.

Real data comes from storefronts, not from Telegram channels: Telegram's terms forbid using its content to evaluate models,
and a website the tool actually reads is the better test of the tool. A supplier who gives written permission for their own
channel is a separate and acceptable route.

## The run that is ready the moment a key exists

The row's outstanding item is a real paid call, which this program must not make. What can be done without one is to make
the first paid call a single command with nothing else to prepare, and to prove that everything except the key already
works. `sanfbox --vision-check` is that command's dry half: it reads the same configuration a build reads, builds the same
chain from it, and prints, per provider, whether its key is present, the model it would call and whether the operator
switched it off, then the chain's order and the budget. It sends nothing, and the output never contains a key - only
whether one is there.

Run today it says the truth about this machine: gemini and cloudflare both missing their keys, the chain ready to fail
over to local reading, and nothing spent. `--vision-check --vision-live <image>` sends exactly one picture through that
chain and prints what came back - the model, the products with their prices and confidences, or the refusal and its
reason - with the spending notice on the first line. One picture, one request, one number to read.

`VisionCheckTests` proves both halves with a stub chain, because a test that spends is not a test: the dry run reports the
missing keys and calls nothing, a key present makes that provider the ready one, a provider switched off is named as
switched off even with its key, and the live run sends one picture and prints the product it got back.
