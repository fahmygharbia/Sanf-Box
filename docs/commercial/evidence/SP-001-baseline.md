# SP-001 — Baseline and regression reproduction

Recorded 2026-12-16 on branch `execution/commercial-launch`. State: DONE_OUR_SIDE. The SQL Server half of the
acceptance could not run on this machine when this file was written; it runs in the CI database job now, and the
run is named under "Runtime evidence, now run in CI" below.

## Pinned revision

- Branch: `execution/commercial-launch`
- SHA: `4a8e0d034ddb7740ddbd05e84a1b228f98e0b0bf`
- `main` at the time of recording: `59d1deb47be32b60b4e2d3fc9cfeefed18df0a38` (frozen for this program)

## Toolchain actually used

| Component | Version / value |
|---|---|
| .NET SDK | 10.0.405 |
| Node | v22.24.0 |
| npm | 10.9.9 |
| Tesseract | 4.1.1 (leptonica-1.82.0) |
| OCR languages on PATH | `eng`, `osd` |
| OCR languages shipped with the app | `traineddata/ara.traineddata`, `traineddata/eng.traineddata`, copied next to the binary |

Arabic OCR data ships with the repository and is found next to the executable, so the local reader has
`eng+ara` available even when the machine's own tessdata has only English.

## Build, tests, startup

| Step | Command | Result |
|---|---|---|
| Restore + build | `dotnet build SanfBox.slnx` | 0 warnings, 0 errors, 61.6 s |
| Tests | `dotnet test SanfBox.slnx --no-build` | 234 tests, all passed, 32.9 s |
| Angular install | `npm ci` in `frontend/` (documented in README) | 430 packages from the lockfile |
| Angular build | `npm run build` in `frontend/` | bundle generated, ~23 s |
| API startup | `dotnet run --project src/SanfBox.Api` | listens on the configured URL, host started |
| Health | `GET /api/health` | 200 `{"status":"ok"}` |
| Authenticated route | `GET /api/auth/me` | 503 |
| Build plan route | `GET /api/packs/plan` | 503 |
| OCR readiness | `GET /api/ocr` | 503 |

The three 503s are the application's own guard, not a crash: it starts, reports healthy, and refuses every
data route until `ConnectionStrings:SanfBox`, `Security:MasterKey` and `Accounts:OwnerEmail` are set. The
body of `/api/ocr` names exactly those three.

## Command line, end to end

`SanfBox.Cli --channel marketsyriamall --days 2 --out <dir>` on the pinned SHA:

- 13 posts read, 13 products formed, 4 named, 4 priced, 5 pictures, 0 picture failures
- `pack.docx` 456,103 bytes, `pack.pdf` 222,317 bytes
- wall clock 12.9 s

## Inventory at this SHA

- API: 46 route registrations in `Program.cs` (health, auth, accounts, suppliers, packs, cache, settings,
  providers, email, OCR readiness), the build-progress hub at `/hubs/build`, and the SignalR push.
- Screen: 11 routes (`login`, `''`, `forgot`, `reset`, `suppliers`, `admin`, `admin/email`,
  `admin/email/template`, `admin/suppliers`, `admin/access`, wildcard).
- Migrations: 14 per engine (SQL Server and PostgreSQL), both generated and current with the model.
- Jobs: in-process build jobs (`BuildJobs`) with a progress registry, cancellation token per build.
- Cache: `PackCache` row per supplier plus content-addressed files on disk (`PackFileStore`), with the row
  holding the paths and the metadata.
- Sources/adapters: Telegram public preview (handle or link), store connector (web address), local OCR
  reader, Gemini and Cloudflare vision readers with ordered fallback.
- Output formats: DOCX and PDF only. No XLSX writer exists at this SHA.

## Findings recorded, not fixed here

1. Local OCR produced no names on the image-only material observed: an image-only channel read 79 pictures
   and returned 0 rows read from image, and on the fixture above the picture stage did not run at all
   because no candidate carried an image URL, even though 5 pictures were embedded in the pack. Whether the
   cause is classification, the OCR quality floor or the picture-to-candidate wiring is not established in
   this milestone; it is SP-007 scope.
2. No XLSX output. Adding it is SP-012 scope and must not replace PDF/DOCX.
3. PostgreSQL is generated for migrations but is not a verified pilot runtime; the plan records it as
   unsupported until separately verified.

No startup blocker was found, so nothing outside SP-001's "fix startup blockers only" was changed.

## Runtime evidence, now run in CI

The plan's "disposable SQL Server" and "actual SQL runtime" acceptance could not be produced on the machine this
milestone was built on: there was no SQL Server and no PostgreSQL server there. It is produced in CI now, by the
`Database` job, which starts both engines as service containers and runs `tests/SanfBox.Tests.Database` against
them. What that job covers from this milestone's BLOCKED list:

| Was BLOCKED | Now |
|---|---|
| Migrations applied against a real database, fresh | `EveryMigrationAppliesToAnEmptyDatabase` on both engines: every migration applied from empty, and the count matches the list |
| The upgrade path | `AnOlderSchemaUpgradesToTheCurrentOne` on both engines: migrate to three versions back, prove a later table is genuinely absent, then migrate to the current one |
| Persistence round trips | `AProviderSecretRoundTripsAndTheRowHoldsNoPlainText` and `AnAppSettingSurvivesARestart` on both engines |
| Every API route behind authentication | `AuthenticatedRouteTests`: sign-in, the admin surface, the client-header guard, the rate limit, and the store-address refusal, all over HTTP against a real server |

First green run: CI run 49793673027 on 87990ab, Database job 22 of 22. The tests added since then run in the same job.

Still not covered, and why:

- The frontend build and the CLI pack build were run on the execution machine at this milestone and are not part of
  the CI database job. They run in the `frontend` job and in the unit suite respectively.
- The pack's own end-to-end build against a live source is SP-004/SP-005 scope, not this milestone's.

## State

- Engineering evidence: recorded above.
- SP-001 state: DONE_OUR_SIDE — the pinned SHA, the toolchain, the API and Angular startup and the PDF/DOCX output are
  recorded above, and the SQL Server half that was blocked on this machine runs in the CI database job, green in run
  50307649319 step 10. Owner acceptance is not ours to give.
