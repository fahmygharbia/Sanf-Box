# SP-002 — Pilot security and controls

Recorded 2026-12-16 on branch `execution/commercial-launch`. State: DONE_OUR_SIDE. The database-dependent half of
the acceptance could not run on this machine when this file was written; it runs in the CI database job, and the
clauses that were blocked are answered one by one under "Runtime evidence, now run in CI".

## What this milestone changed

1. **Every outbound fetch is checked, and every redirect is checked again.** `StoreHttp` used to follow
   redirects automatically and validate nothing, so a shop address typed by a person, or a `Location` chosen
   by whatever answered, could reach this machine, a private network or a cloud metadata endpoint.
   `EgressGuard` now refuses non-http schemes, loopback, private, carrier-grade NAT, link-local and metadata
   addresses, single-label machine names and internal suffixes, and it resolves a name and checks every
   address it resolves to. `StoreHttp` follows redirects by hand (maximum three), so each hop is validated
   like the first, and a body over 8 MB is refused rather than read into memory.

2. **A refused address is said plainly where a person types it.** The pack route refuses a store address that
   the guard rejects, with the guard's own Arabic sentence, before any job exists.

3. **Unreleased features are dark by default.** `FeatureOptions` carries the switches the plan requires -
   commercial, public directory, XLSX export, supplier self-service, ratings - every one off unless an
   operator turns it on, and `RequireFeature` gates a route so a dark feature answers 404 rather than
   confirming it exists. An unknown feature name stays shut.

4. **A state-changing request must come from this screen.** The session cookie is already `SameSite=Lax`;
   `ClientGuard` is the second lock, requiring `X-Sanf-Client: web` on POST, PUT, PATCH and DELETE under
   `/api`, which a page on another origin cannot add to a form post. The screen sends it through an
   interceptor.

5. **The three routes a stranger can reach are counted.** `AuthRateLimiter` allows ten attempts per address
   per minute on sign-in, forgot and reset, answering 429 with `Retry-After` after that.

6. **The address that is checked is the address that is connected to.** Checking a name and then handing the
   name to a client that resolves it again is not a check: the second answer can be a different address, and
   that is the one the socket reaches. `GuardedConnection` resolves once, refuses any answer inside the private
   network, opens the socket to the checked address itself through `SocketsHttpHandler.ConnectCallback`, and
   checks the address actually reached as a backstop. The request keeps its own host name, so the Host header
   and TLS SNI remain the shop's.

7. **A lookup that fails is a refusal.** Both `EgressGuard.RefuseAsync` and `GuardedConnection` used to treat a
   failed name lookup as "not private", which reads as allowed. A name nobody could look up was never checked,
   so it is refused, and the only fetch that proceeds is one whose validated address was connected to.

8. **A credential never follows a redirect.** The vision readers send `Authorization: Bearer` through the same
   fetcher, which re-added every header on every hop, so a redirect to another host would have handed the
   provider token to whoever answered. A hop that crosses origin - and the origin includes the scheme, so an
   https to http downgrade crosses it too - is now refused outright for a request that carries a credential,
   and the sensitive headers (Authorization, Proxy-Authorization, Cookie, X-Api-Key, Api-Key,
   Ocp-Apim-Subscription-Key, X-Auth-Token) are never copied to a different origin.

9. **No proxy.** `SocketsHttpHandler.UseProxy` was unset, so a configured system proxy could resolve the
   destination itself and walk around the pinned address. It is off: this fetcher reads shop pages directly
   or not at all.

## Verified by running

| Check | Result |
|---|---|
| Solution build | 0 errors |
| Full test suite | 279 tests, 0 failed |
| Guard unit tests | 33 cases: loopback, private, link-local, metadata, single-label, non-http schemes, allowed public addresses, range boundaries |
| Switch unit tests | every feature off by default, unknown names shut, only state-changing methods guarded, header must match exactly |
| Limiter unit tests | ten attempts then refused, a second address unaffected, window reopens after a minute, `Retry-After` positive |
| Credential redirect tests | a listener redirecting to another origin: the call is refused, the token reached the first hop and the second server was never contacted; a same-origin redirect keeps the token and returns 200 |
| Connection unit tests | a resolver that answers public then private is called exactly once and the public address is the one kept; a private answer, a mixed answer, an empty answer and a throwing resolver are all refused; and against a real listener on this machine, a refused name opens no socket at all |
| API with no configuration | starts; `/api/health` 200; data routes 503 with the application's own message |

## Runtime evidence, now run in CI

The middleware and the isolation matrix needed a database, and the execution machine had none. The CI `Database`
job now starts SQL Server and PostgreSQL and runs the API in process against them, so the checks this milestone
listed as BLOCKED are observed on live requests:

| Was BLOCKED | Now |
|---|---|
| `POST /api/auth/sign-in` without the client header answers 403 | `AMutationWithoutTheClientHeaderIsRefused`: signs in with the header, then sends a mutation without it and asserts 403 and the guard's own sentence |
| Twelve attempts in a minute end in 429 | `RepeatedSignInAttemptsEndInTooManyRequests`: twelve attempts, a 429 with `Retry-After`, and no 429 before it |
| `POST /api/packs` with a `127.0.0.1` store answers 400 with the refusal | `AStoreAddressOnThisMachineIsRefusedBeforeAnyBuildStarts` |
| The two-account isolation matrix | `ASecondAccountIsRefusedEveryAdminRouteItTries` and `ASecondAccountIsRefusedTheAdminSurfaceAndKeptOutOfTheDirectory`: a non-admin is refused the account list, allowing an account, changing settings, the directory and deleting a supplier, while the owner holds the same routes |
| The audit actor/reason rows | `EveryChangeWritesItsRowWithItsActorAndReason` and the delete-refusal checks in the SP-003 evidence file, on both engines |

First green run: CI run 49793673027 on 87990ab, Database job 22 of 22.

Both clauses this list used to carry are answered now, and neither is left to a reader's good will:

- **Two accounts cannot see each other's pack, cache row or progress.** The admin-surface half of the matrix runs in the
  database job. The pack half is `PackIsolationOfACompletedBuildTests`, described below: it builds a pack, then asks a second
  account for it every way the bytes can be reached and is answered 404 each time.
- **Oversized uploads.** The upload routes arrived with SP-005, and `ImportUploadLimitTests` drives them: a declared oversize
  is refused unread, a chunked one is stopped at the cap, and exactly-at-cap is accepted.

## The pack half of the matrix, and the two defects it found

`PackIsolationOfACompletedBuildTests` builds a pack through `POST /api/packs` - no window named, the queue and the worker real, only the
channel reader a stand-in for a channel a test cannot reach - waits for the build to finish, and then asks a second account, signed in
with the console's own role, for that pack. Every way to the bytes answers 404 for the second account: docx, pdf, xlsx, the manifest and
the single-pack archive. The pack is absent from the second account's list and present in the owner's, and the consolidated archive
either refuses the second account outright or does not contain it. Green in run 50345941848 step 10.

It found two defects before it passed, and neither could have been found by reading:

- **A build with no stated window was accepted and then died in the worker.** The route normalised the missing window and accepted the
  request; the queue carried the request as it arrived; the worker read the missing window as zero and normalised again, and zero is
  refused with the one-to-365 sentence. A merchant who started a build without naming a duration would have seen a build that never
  finishes. The in-process path was never affected, because it hands over the already-normalised window - so only the queued path, the one
  a deployment runs, was wrong. Fixed by passing the window through as it arrived, so both sides call the same `TryNormalise`.
- **The recent-packs list handed out an id the download routes do not accept.** A build announces a pack id and the cache row keeps it in
  its `PackId` column, and the download routes resolve a cached pack by that id. The list printed the cache row's own key, a different
  string, so a screen that took an id from the list and asked for that pack's file was answered 404 as soon as the in-memory copy was gone
  - after every restart. Fixed in the store's projection: one pack, one id, and it is the one the build announced.

## What this milestone does not cover

- Per-account authorisation on jobs, files, cache and progress is present for the progress hub (a connection
  can only follow a build its own account started), and the pack half is written and green as above.
- The old unscoped artifacts quarantine item has no run behind it, and it is a decision rather than a test: the artifact it would
  quarantine is not produced by this build.

## State

- SP-002: DONE_OUR_SIDE — the five controls are implemented and unit-tested, and the HTTP-level and database-level
  acceptance runs in the CI database job, green in run 50345941848: the client-header guard, the rate limit, the
  store-address refusal, the two-account matrix and the pack half of it. Owner acceptance is not ours to give.
