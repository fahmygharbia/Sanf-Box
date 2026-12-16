# SP-002 — Pilot security and controls

Recorded 2026-12-16 on branch `execution/commercial-launch`. State: PARTIAL. The database-dependent half of
the acceptance cannot run on this machine and is recorded as BLOCKED with the reason, not as passed.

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

## BLOCKED

- **The isolation matrix for two accounts and an admin**, and the **audit actor/reason** rows, need SQL
  Server. No database is reachable from this machine.
- **The middleware was not exercised over HTTP.** With no database the application refuses to serve: without
  configuration every data route answers 503 before any guard runs, and with a connection string present the
  host stops at startup when it cannot reach the server. The guard and the limiter are therefore unit-tested
  at the level of their decisions and compiled as middleware, not observed on a live request. The command
  that would observe them is the same one recorded in the SP-001 evidence file:

  ```bash
  docker run --rm -d --name sanf-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<local-password>' \
    -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
  export SANF_DB_CONNECTION='Server=localhost,1433;Database=SanfBox;User Id=sa;Password=<local-password>;TrustServerCertificate=True'
  dotnet ef database update --project src/SanfBox.Infrastructure --context SqlServerSanfBoxDbContext
  dotnet run --project src/SanfBox.Api
  ```

  With that running, the checks are: `POST /api/auth/sign-in` without the client header answers 403; with it
  answers normally; twelve attempts in a minute end in 429; `POST /api/packs` with a `127.0.0.1` store
  answers 400 with the refusal sentence; and two accounts cannot see each other's pack, cache row or progress.

- **Oversized uploads**: there is no upload route at this SHA. The 8 MB ceiling applies to what the tool
  reads from a source. Upload safety is SP-005 scope and is recorded there, not claimed here.

## Not done in this milestone

- Per-account authorisation on jobs, files, cache and progress is present for the progress hub (a connection
  can only follow a build its own account started) but the full matrix is BLOCKED as above.
- The old unscoped artifacts quarantine item needs the database.

## State

- SP-002: PARTIAL — five controls implemented and unit-tested, HTTP-level and database-level acceptance
  BLOCKED. No acceptance claimed.
