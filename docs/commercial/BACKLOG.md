# Dependency-ordered commercial execution backlog

> **V3 execution precedence:** [START-HERE.md](START-HERE.md), [DELIVERY-LEVELS.md](DELIVERY-LEVELS.md), [UX-EXPERIENCE.md](UX-EXPERIENCE.md) and [PILOT-EXECUTION.md](PILOT-EXECUTION.md) define the complete staged implementation. Preserve compatible original requirements and their acceptance; original all-at-once order, routine review gate, payment default or stop-at-pilot conflicts are superseded. After MVP, continue eligible engineering with new features disabled until verified/approved. Owner operational activation remains separate.

Original register: 83 requirements (formerly 76 P0 and 7 P1). The labels and dependencies below are historical full-scope requirements; execute the v3 SP/SF level order, not all legacy P0 before MVP. Reconcile each SB ID against applicable amended requirements and evidence. Every task includes mandatory scope and task-specific acceptance. Read ARCHITECTURE.md and PRODUCT.md as normative requirements, START-HERE.md for execution/closure. Dependencies are hard; execute earliest eligible. Each task may be subdivided locally for implementation but its ID is immutable and closes only when all criteria pass. No real provider use, payment movement, publication or marketing without separate owner permission. SQL tasks must run against every affected supported engine. Include targeted regression tests and evidence for each task; avoid redundant full-suite runs on documentation-only revisions. Pilot actual external sign-offs must never be inferred from local tests.

## A — baseline, safety and access

### SB-001 — Reproduce baseline and inventory [P0]
- **Depends:** None.
- **Implement:** Pin commit, SDK/node/OCR versions, read repo instructions, run existing restore/build/test/CI checks and API+Angular smoke with isolated database; enumerate routes, jobs, cache and provider flows.
- **Acceptance:** Record exact SHA, commands/pass/fail/blocked, installed OCR languages, API/CLI outputs, route inventory; no skipped SQL failures marked passed.

### SB-002 — Enforce module and dependency rules [P0]
- **Depends:** SB-001.
- **Implement:** Organize feature modules within existing projects; codify dependency rules, configuration validation, typed errors and correlation IDs without rewriting working code.
- **Acceptance:** Architecture tests enforce dependency direction + adapters cannot be invoked around application authorization; build/CLI compatible.

### SB-003 — Selectable database runtime and migration safety [P0]
- **Depends:** SB-001, SB-002.
- **Implement:** Wire SQL Server and optional PostgreSQL through provider setting; unique migration sets/context factories; upgrade existing schema safely; isolated DB tests for all supported engines.
- **Acceptance:** Fresh and upgrade tests per engine; bad provider or missing settings fails readiness; no silent use of engine different from configured.

### SB-004 — Configuration and secrets hygiene [P0]
- **Depends:** SB-002, SB-003.
- **Implement:** Validate startup config, environment profiles, master key rotation, typed options; sanitize HTTP/diagnostics; dev placeholders only; disable all real paid/upstream calls by default.
- **Acceptance:** Tests missing/invalid secrets, rotation/decrypt, no secret in responses/logs; CI secret and dependency scans; production readiness distinguishes settings.

### SB-005 — Safe outbound network and upload boundaries [P0]
- **Depends:** SB-002, SB-004.
- **Implement:** Central allow/deny egress policy applied to shop, sitemap, redirects, image responses and provider HTTP; validate DNS/IP and all hops, protocols, sizes, types, timeouts; enforce source authorization and safe ingestion sandbox.
- **Acceptance:** Synthetic tests denied loopback/private/link-local/metadata/DNS rebind/redirect/scheme paths, oversized payload/decompression; authorized fixture fetch works.

### SB-006 — Authentication and server roles [P0]
- **Depends:** SB-003, SB-004.
- **Implement:** Harden existing account/session/login/reset, email confirmation optional until configured, secure cookie/CSRF, owner invariant/last capable owner, rate limit, suspend/reset revocation, least privilege.
- **Acceptance:** Two-account auth/reset/expired/cookie/CSRF/role escalation/admin self-removal tests; no credential leakage or unverified role.

### SB-007 — Resource ownership and legacy endpoints [P0]
- **Depends:** SB-005, SB-006.
- **Implement:** Bind pack IDs, cache entries, jobs, progress, cancel, SignalR groups, files, source queries and assets to owner or approved shared visibility. Remove access by guessable ID or auth alone; migrate legacy unknown scope to quarantine.
- **Acceptance:** Cross-account matrix tests: list/read/summary/download/cancel/hub; admin scoped audited reason; old unscoped records inaccessible until classified.

### SB-008 — Privacy, terms and auditable actions [P0]
- **Depends:** SB-006, SB-007.
- **Implement:** Version consent and policies, redact logs/exports, implement append-only operator audit and revocation/deletion policy; characterize retention incl financial/security obligations.
- **Acceptance:** Version bump gates protected operations; actor/time/reason linked; test export/delete with exceptions and masking; no raw files in Git/logs.

### SB-009 — Feature and operational kill switches [P0]
- **Depends:** SB-004, SB-006, SB-008.
- **Implement:** Introduce server-side per-feature status and environment config for public pilot, shared/private conversion, paid methods, provider and source enablement; disabled routes fail clearly before side effects.
- **Acceptance:** Disabled feature blocks direct API/CLI/job retries; owner/admin changes audited, UI reflects state, no default production exposure.

### SB-010 — Security baseline release gate [P0]
- **Depends:** SB-005, SB-006, SB-007, SB-008, SB-009.
- **Implement:** Threat model + regression fix pass for identity, IDOR, CSRF, SSRF, XSS, upload/download, rate limits, dependency/license scans; keep commercial routes off until their own gates.
- **Acceptance:** Evidence matrix with exact tests, reproduce negative cases and document residual risk; no known high/critical issue in exposed paths.

## B — supplier rights, structured model and sources

### SB-011 — Supplier directory and lead qualification [P0]
- **Depends:** SB-003, SB-006, SB-008, SB-009.
- **Implement:** Separate supplier entity from source/channel/file and prospect/qualified/inactive; normalize Egyptian geography and business contact, aliases/tags, duplicates; record contact outcome and status, no auto-publish.
- **Acceptance:** Import sanitized lead fixtures with multiple sources per supplier, duplicate normalization, foreign/irrelevant rejection, no-response classified private; counts accurate.

### SB-012 — Permission grants and audience policy [P0]
- **Depends:** SB-008, SB-011.
- **Implement:** Implement explicit purpose/field/audience/media/export/AI/update grants, proof reference, validity, revocation; eligibility guard at source/processor/publish/read and clear rights-holder process.
- **Acceptance:** Denied/unconfirmed/expired/revoked source fails closed; private tier not readable by general member; expiry invalidates derived access; audited grants.

### SB-013 — Canonical catalogue and field provenance [P0]
- **Depends:** SB-003, SB-011, SB-012.
- **Implement:** Build product, supplier offer, variant, source observation and field evidence model per Architecture, null vs zero, stable identity, category, dates and source references; version migrations/legacy quarantine.
- **Acceptance:** Roundtrip domain + SQL tests, missing fields preserved, no invented currency/price/category; migrations preserve existing account/supplier/file data.

### SB-014 — Price tier and unit semantics [P0]
- **Depends:** SB-013.
- **Implement:** Represent unit/carton/wholesale/retail/online/volume/audience/unknown, exact decimals/currency/min quantity/availability; revisions rather than overwrite; normalized unit only if valid.
- **Acceptance:** Cases Arabic digits, unknown currency, MOQ, carton, 2 tiers, disjoint quantity bands, mixed currency, 0 vs missing; audience cannot leak.

### SB-015 — Secure import intake, staging and mapping [P0]
- **Depends:** SB-005, SB-007, SB-012, SB-013, SB-014.
- **Implement:** User/admin upload and supplier-assisted form; resumable private staging, versioned mapping, dedup by digest, validation preview, row-level rejection; explicit publisher grant separate from processing.
- **Acceptance:** Invalid type/size/archive/macros, repeated idempotent upload, partial validation, user isolation; staging never public automatically.

### SB-016 — Spreadsheet import adapters [P0]
- **Depends:** SB-015.
- **Implement:** CSV/XLSX import with Arabic/English configurable header alias,SKU, variants, wholesale/unit/carton/tier mapping, images via approved asset source; multiple supplier sheets and dry run.
- **Acceptance:** Synthetic varied layouts/encodings and ambiguous headers; no formula execution; show mapping errors and source cell evidence, successful row counts.

### SB-017 — Document and image input adapters [P0]
- **Depends:** SB-015, SB-016.
- **Implement:** PDF text/table, DOCX/Open XML, direct images; PDF text first, OCR for scans; supplier-approved source input, preserve page/cell/region and provenance; manual form for no-sheet vendors.
- **Acceptance:** Arabic RTL PDF text/scan, multi-page Word/image, malformed/oversize and review rows; safe temp cleanup, no content silently published.

### SB-018 — Authorized structured web connectors [P0]
- **Depends:** SB-005, SB-012, SB-013, SB-014, SB-015.
- **Implement:** Prefer supplier-provided native exports and documented authenticated/authorized interfaces; existing Shopify,WooCommerce,EasyOrders,Zid/custom repair; capabilities, scope and explicit disabled state for unavailable platforms.
- **Acceptance:** Contract fixtures per adapter; no bypass/password collection, 403 blocked, actual retail vs wholesale known/unknown, complete variant/SKU and currency/availability evidence.

### SB-019 — Pagination, completeness and update signals [P0]
- **Depends:** SB-018.
- **Implement:** Fix pagination/variant truncation, loop/repeated page/partial failures, custom sitemap index and bounded limits; checkpoints and snapshot/window metadata; authorized pages only.
- **Acceptance:** Tests multi-page, failed later page, cap/duplicate/token loop, partial vs complete, deleted/modified; no claim of complete catalogue without evidence.

### SB-020 — Telegram source policy and supplied-content route [P0]
- **Depends:** SB-005, SB-012, SB-015, SB-017.
- **Implement:** Disable unrestricted public-preview crawling for commercial publication/AI by default, support direct authorized supplier files/posts and explicit narrowly permitted source path; retain private/unavailable distinction; per-source permission checks before any call.
- **Acceptance:** Synthetic/authorized fixtures only; unauthorized public URL/no permission/private/protected content refuses without joining/retry; opt-in permitted path records exact scope, revocation blocks.

## C — extraction accuracy and catalogue quality

### SB-021 — Normalize source events and classification [P0]
- **Depends:** SB-013, SB-015, SB-017, SB-018, SB-020.
- **Implement:** Unified event schema for text/photos/albums/documents, normalized Arabic/English text/digits, source timestamp, post and attachment IDs; classify product/offer/greeting/irrelevant/unknown without discarding uncertain product.
- **Acceptance:** Synthetic cases no caption, code only, pack count, greeting, offer, irrelevant; unknown preserved for review; coverage accounting matches source.

### SB-022 — Evidence-aware grouping and image mapping [P0]
- **Depends:** SB-021.
- **Implement:** Replace unbounded adjacent grouping in PostRunGrouper and one-post-per-product assumption in OCR flow. Respect album/reply/source links, bounded temporal adjacency, SKU/context, image download index mapping; retain unmatched cases.
- **Acceptance:** Text before/after photo, separate unrelated posts, mixed images, >10 media, missing downloads, invalid index 0/negative/out-of-range; no silent loss/wrong auto-link.

### SB-023 — Local OCR and image preparation [P0]
- **Depends:** SB-017, SB-021, SB-022.
- **Implement:** Improve local Tesseract and Skia preprocessing: orientation, contrast, scale/deskew/crop, Arabic/English digits, OCR tokens and bounding boxes, image decoding budget; capture evidence; no mandatory external AI.
- **Acceptance:** CPU fixture suite low quality/rotation/mixed Arabic, explicit price and count/SKU; no image mutation of original, notes on throughput and accuracy; graceful missing OCR.

### SB-024 — Multi-product collage and variants [P0]
- **Depends:** SB-022, SB-023.
- **Implement:** Detect/crop regions for multi-product sheets/collages with local heuristics/optional vision hints, associate name/image/price using evidence; preserve cropped reference and reviewer tools.
- **Acceptance:** Fixtures one product several views, several products per image, distinct variant/SKU/color, ambiguous price per region; unresolved instead of guessed.

### SB-025 — Price extraction with evidence [P0]
- **Depends:** SB-014, SB-021, SB-022, SB-023, SB-024.
- **Implement:** Replace blanket no-image-price rule; explicit label/currency/sale-unit evidence, text first when compatible, OCR image prices accepted only with proven context, distinguish count/SKU/discount/tier/MOQ. Conflicting values review.
- **Acceptance:** Labeled fixture cases price printed on image, carton count, printed code, Arabic numerals, two prices/tier, contradictions; extract exact or unknown, never fabricated.

### SB-026 — Vision structured contract and schema validation [P0]
- **Depends:** SB-013, SB-014, SB-022, SB-024, SB-025.
- **Implement:** Replace VisionProduct one-price/whole-confidence schema with strict typed multi-offer/field evidence + bounded indexes/regions; schema validation, nullable fields, reject bad values/prompt injection; no instructions from source content.
- **Acceptance:** Malformed/fenced/vector huge JSON, duplicate field/invalid index, number without evidence, model prompt injection, price tier and confidence cases; no trusted bad row.

### SB-027 — Hybrid group-level extraction pipeline [P0]
- **Depends:** SB-021, SB-022, SB-023, SB-025, SB-026.
- **Implement:** Run structured/text and local OCR first, route complex authorized residual groups to selected vision only, per-group fallback, retain text-only products and partial failures; split >cap images without ambiguity.
- **Acceptance:** Mixed success/failure, no images, quota exhausted, corrupted image, split batches, no rerun of already accepted fields; each source event resolved/unresolved/skipped.

### SB-028 — Field review and manual correction workflow [P0]
- **Depends:** SB-013, SB-014, SB-022, SB-025, SB-026, SB-027.
- **Implement:** Review queue for uncertain names/price/unit/category/link/tier/duplicate with original permitted evidence, edit/approve/reject/split/merge, optimistic concurrency and audit; no external private media URLs.
- **Acceptance:** Reviewer approval/rejection, concurrent edit conflict, history, wrong price corrections, unauthorized reviewer denied; only approved eligible rows publish.

### SB-029 — Local alternatives benchmark [P0]
- **Depends:** SB-023, SB-024, SB-027.
- **Implement:** Evaluate lightweight commercially usable OCR alternatives (PaddleOCR/ONNX etc.) and optional local vision candidate against identical authorized/synthetic fixture set; choose based on accuracy, CPU/RAM, install and licensing, keep Tesseract baseline and port.
- **Acceptance:** Report reproducible comparison/versions/licensing/sample size/time/quality; install or explicitly reject with evidence; no forced GPU or paid service.

### SB-030 — Deduplicate with scope and variant identity [P0]
- **Depends:** SB-013, SB-014, SB-022, SB-027, SB-028.
- **Implement:** Unify OCR/Vision/structured dedup; exact source IDs/SKU/variant + image hash as evidence, scope/tiers protected; reversible candidate matches across suppliers; no blanket merge on image alone.
- **Acceptance:** Same repeated product collapses; same photo different variants/sellers/tier separate; model duplicate counts correct; manually split and retain original observations.

### SB-031 — Price history, freshness and staleness [P0]
- **Depends:** SB-014, SB-019, SB-030.
- **Implement:** Replace completeness/oldest merge preference for price; select latest compatible verified price per offer/tier/unit; keep revisions and effective date, change detection and stale/unknown availability.
- **Acceptance:** Old/new/conflicting timestamps, out-of-order import, missing new price, changed tier/currency, superseded stock; no old price as current without date/status.

### SB-032 — Catalogue taxonomy and search-ready normalization [P0]
- **Depends:** SB-013, SB-028, SB-030, SB-031.
- **Implement:** Egyptian Arabic category tree + aliases/search normalization; product identity and variant, transliteration optional; manually approved categories, inferred label separate; source field kept.
- **Acceptance:** Arabic spelling/digits/code query cases, category mapping conflicts, inferred vs source, reversible corrections; no false manufacturer brand.

### SB-033 — Quality metrics and eligibility gates [P0]
- **Depends:** SB-012, SB-027, SB-028, SB-030, SB-031, SB-032.
- **Implement:** Record coverage vs counts and benchmark held-out dataset >=200 authorized/synthetic groups (separate calibration); pricing exactness includes currency/unit/tier, association, duplicates, recall/time/cost. Gate auto publication by Architecture targets or human review.
- **Acceptance:** Persist measured denominators, confusion/error samples, cost and review time; fail gate on insufficient n, any known wrong field or rights breach; no misleading products-read counter.

### SB-034 — Regression suite for sample failure patterns [P0]
- **Depends:** SB-022, SB-025, SB-027, SB-028, SB-030, SB-031, SB-033.
- **Implement:** Add synthetic fixtures representing observed 67-row PDF failure modes: detached image/text, many missing prices, counts as names, variant/tier/missing fields and massive candidates. Compare before/after without claiming actual catalogue accuracy.
- **Acceptance:** Fixtures assert correct grouping and price provenance, no rows fabricated, unknowns truthful, original source files excluded, test reports reproducible.

## D — provider portability, jobs and publishable catalogue

### SB-035 — Provider registry and capability routing [P0]
- **Depends:** SB-004, SB-009, SB-012, SB-026, SB-027, SB-029.
- **Implement:** Implement named/configurable ports and capability/data classification checks across OCR/vision/source/mail/storage/payment/search. Select explicit primary and ordered compatible fallback; frozen job config, live kill switch.
- **Acceptance:** Tests selected Cloudflare first, disabled Gemini never invoked, local-only no HTTP, unsupported model denied, grants/data class checked before dispatch; architecture contract tests.

### SB-036 — Credentials, model catalogue and validation [P0]
- **Depends:** SB-035.
- **Implement:** Encrypted credentials with masked display, rotate/revoke, admin test connection only with synthetic consented payload, dynamic model list/capabilities and official status, no hardcoded unsupported default.
- **Acceptance:** No secret in logs, admin only, invalid/removed model gracefully unavailable, rotate without build/deploy, health clear, config validation.

### SB-037 — Provider quota, usage and cost controls [P0]
- **Depends:** SB-035, SB-036.
- **Implement:** Per-call token/neuron/request estimators and actual usage, daily/monthly limits, provider rate/concurrency, timeout, backoff Retry-After, budget enforcement/reservation; no automatic paid fallback or quota evasion.
- **Acceptance:** Simulated 429/403/410/quota reset/timeout, atomic budget concurrency, disabled paid provider no spend, actual vs estimated cost reconciled, fallback reason visible.

### SB-038 — Local and remote adapters contract tests [P0]
- **Depends:** SB-026, SB-027, SB-029, SB-035, SB-036, SB-037.
- **Implement:** Implement/repair local reader + Gemini and Cloudflare consistent strict contracts, configured compatible model, versioned prompt, true usage recording; provider privacy/training/retention matrix and data policy.
- **Acceptance:** Offline fixtures per provider, schema compatibility, failure classes, provider switch and no unauthorized payload, no live spend; optional live smoke only owner-approved.

### SB-039 — Provider administration and operational controls [P0]
- **Depends:** SB-035, SB-036, SB-037, SB-038.
- **Implement:** Admin screen for enable/disable/primary/fallback/model/credentials health/cost budgets, test mode, local alternatives info, history/version and audit. Changes affect new jobs and live disable stops unsafe outbound calls.
- **Acceptance:** UI/API E2E switch, disabled key present, local-only, blocked paid fallback, masked config, nonadmin denied, no inert toggles.

### SB-040 — Durable jobs, leasing and progress [P0]
- **Depends:** SB-003, SB-007, SB-009, SB-015, SB-019, SB-027, SB-037.
- **Implement:** Persist job+items, queue with bounded workers, lease/heartbeat and cancellation, checkpoint/retry, per-source concurrency; replace in-memory-only execution risk, no double work after crash/restart.
- **Acceptance:** Real DB tests simultaneous workers, lease expiry and restart, cancel, partial failure and resume, one logical job; progress count monotone or explicit restarted state.

### SB-041 — Revision-aware cache and asset storage [P0]
- **Depends:** SB-005, SB-007, SB-012, SB-013, SB-030, SB-035, SB-040.
- **Implement:** Private storage port local disk first; safe file keys/limits, checksum; cache by normalized source+scope/grant+account+version+window+config. Single-flight incremental refresh and revocation invalidation; migrate legacy paths/bytes safely.
- **Acceptance:** Two-account/tier/export isolation, stale revoked cache denied, process restart and file missing, changed version regenerates, orphan/temp sweeper; no unrestricted filesystem read.

### SB-042 — Publish catalogue versions atomically [P0]
- **Depends:** SB-012, SB-028, SB-031, SB-032, SB-033, SB-040, SB-041.
- **Implement:** Build immutable approved published snapshot, publish/rollback/suppress/takedown and revocation through atomic access/index version; private conversions never auto-shared.
- **Acceptance:** Pending/rejected/expired/withdrawn grant and incomplete record excluded; readers see complete old or new authorized version; audit and rollback not bypass revocation.

### SB-043 — Shared catalogue search and comparison API [P0]
- **Depends:** SB-007, SB-012, SB-013, SB-014, SB-032, SB-042.
- **Implement:** DB-backed search, indexes/paging/filter category/supplier/price/type/MOQ/availability/freshness/currency, stable sort, exact SKU/name, compare like terms with unit/date/context, safe permissions before counts/facets.
- **Acceptance:** Integration cases Arabic/English, empty, partial price, variant/unit mismatch, multi-supplier filter, no private count/price/contact in search/facet; query plan measured.

### SB-044 — Export snapshots and usable XLSX/CSV [P0]
- **Depends:** SB-007, SB-012, SB-014, SB-041, SB-042, SB-043.
- **Implement:** Add XLSX filterable tables and CSV with Arabic UTF-8, safe formula/link escaping, selected supplier(s)/category/filters; existing DOCX/PDF preserve RTL, include actual approval/date/quality/source/units/audience; gated snapshot download.
- **Acceptance:** Open generated files with validators, verify columns/rows/links, PDF visually render, injection cells escaped, no unauthorized private field/image, expiry/checksum/revocation.

## E — commercial accounts, plans, payment and quotas

### SB-045 — Plans and versioned offers [P0]
- **Depends:** SB-003, SB-006, SB-008, SB-009, SB-013.
- **Implement:** Implement free sample, shared catalogue paid term, one-off snapshot and optional private conversion credits; configurable feature/format quotas, EGP minor units, term/limit/renewal/refund text, immutable version for existing buyers.
- **Acceptance:** Plan lifecycle draft/publish/archive, no silent changing sold plan, price/term/feature validation; archived plan cannot sell, existing entitlements preserved.

### SB-046 — Subscription and entitlement lifecycle [P0]
- **Depends:** SB-006, SB-007, SB-008, SB-012, SB-045.
- **Implement:** Entitlement state/date/version/scope, trial vs sample vs purchased shelf vs conversion allowance, renewal/manual extension/cancel/suspend/expiry, explicit upgrade/downgrade behavior; server authorization service.
- **Acceptance:** Clock-bound expiry/renewal, wrong plan/role, duplicate activation, suspension, terms change; tests both shared and private routes and files.

### SB-047 — Persistent quotas and usage reservations [P0]
- **Depends:** SB-037, SB-040, SB-043, SB-044, SB-046.
- **Implement:** Atomic per-account limits for search/export/conversion and rows/time/inflight; distinct shared sample and private processing, actual spend vs user allowance and reservation/refund, UI-ready usage API.
- **Acceptance:** Real DB races at cap, retry/cancel/failed provider/repeated cache hit, restart, expiry, admin caps; no overspend or double charge.

### SB-048 — Checkout and order state machine [P0]
- **Depends:** SB-045, SB-046.
- **Implement:** Create pending order with immutable plan snapshot, unique short order ref, idempotency, expiration, exact currency/amount; order status and terms consent, no grant until verified payment; free plan no payment.
- **Acceptance:** Tampered amount/plan, duplicate checkout, expired/archived offer, stale terms, concurrent order, wrong account denied; state/audit persisted.

### SB-049 — Payment port and approved manual destination [P0]
- **Depends:** SB-004, SB-008, SB-009, SB-035, SB-048.
- **Implement:** IPayment provider capability port, manual transfer instructions configurable owner-approved masked destination, hosted-link provider descriptor disabled by default, fake adapter only; no real credentials/activation yet.
- **Acceptance:** Manual checkout unique reference + immutable expected amount; disabled/unapproved method unavailable; never collect card PIN/OTP/bank credentials; no redirect success grants.

### SB-050 — Payment submission and evidence intake [P0]
- **Depends:** SB-005, SB-007, SB-008, SB-048, SB-049.
- **Implement:** Subscriber submits transfer reference/date/amount and optional minimal redacted proof securely, owner sees pending; anti-dup fingerprint/idempotency, proof retention and purge, private content; status 'awaiting verification'.
- **Acceptance:** Wrong/duplicate/replayed/forged-looking proof remains pending or rejected; proof alone never activates; private download scoped, retention tests.

### SB-051 — Reconciliation and exactly-once activation [P0]
- **Depends:** SB-003, SB-046, SB-048, SB-049, SB-050.
- **Implement:** Admin verify against authoritative receiving account/merchant statement, manual reference matching and supported CSV statement import dry run; immutable actual settlement event; mismatch/partial/overpaid/unmatched queue; atomic paid entitlement grant, outbox and receipt.
- **Acceptance:** Real DB double approval/race/duplicate ref/reused receipt/wrong amount/currency/recipient/partial/replay and rollback; no grant unless authoritative verified exact allocation, once only.

### SB-052 — Refunds, disputes and reversals [P0]
- **Depends:** SB-046, SB-048, SB-051.
- **Implement:** Explicit admin refund/reversal/chargeback with receipt/ref, amount, reason, entitlement adjustment, idempotent financial event, preserve history; no automatic external fund movement in manual mode.
- **Acceptance:** Partial/full refund, duplicate reversal, cancelled unpaid, invalid amount, entitlement policy and already delivered download warning; ledger values reconcile.

### SB-053 — Financial ledger and financial operating reports [P0]
- **Depends:** SB-045, SB-048, SB-051, SB-052.
- **Implement:** Separate gross sales, collected/settled, refunds, fees, discounts, commissions, service liability/recognized income, cost categories/tax input, cash and net operating estimates; date filters and CSV; no claim of accounting compliance.
- **Acceptance:** Fixture reconcile 100 orders/mixed refunds/fees/term revenue, rounding exact, unmatched excluded, totals source-linked; report definitions and owner verification.

### SB-054 — Billing notifications and receipts [P0]
- **Depends:** SB-008, SB-035, SB-046, SB-048, SB-051, SB-052.
- **Implement:** Transactional outbox email/in-app status and invoice/receipt data, configured SMTP or selected compliant provider, retry with dedupe, unsubscribe marketing separately; never send proof or private source data.
- **Acceptance:** Fake mail failures/retry/restart, exactly one receipt per event, expiry reminder, correct plan details, admin audit, local demo no outbound.

## F — subscriber and owner experience

### SB-055 — Public landing, sample and consent [P0]
- **Depends:** SB-008, SB-009, SB-042, SB-045.
- **Implement:** Arabic-original responsive landing, accurate coverage, sample/preview, pricing/term, terms/privacy and contact, waitlist or signup gated; analytics only privacy-safe.
- **Acceptance:** Browser phone/desktop, no unlicensed imagery or claims, sample cannot reveal paid/restricted records, versioned consent, clear empty/unavailable states.

### SB-056 — Account onboarding and membership portal [P0]
- **Depends:** SB-006, SB-008, SB-046, SB-055.
- **Implement:** Registration/invite, sign-in/reset/confirmation, onboarding use cases, profile, password, membership and expiry/usage; existing admin-created accounts migration, self-service support.
- **Acceptance:** E2E register/invite/login/reset/terms/suspend/expired/free; owner not exposed on public views; accessibility/RTL and responsive.

### SB-057 — Subscriber catalogue search UI [P0]
- **Depends:** SB-043, SB-046, SB-047, SB-056.
- **Implement:** Search and filters/price ranges/category/supplier/pagination/sort, product details incl price date/unit/evidence/availability and uncertainty; comparison table, legitimate contact links, favorites/saved searches.
- **Acceptance:** E2E Arabic/RTL mobile, filtered result count, compare unit/tier/date, correct paywall and empty/error, restricted source never visible.

### SB-058 — Subscriber export and private converter UI [P0]
- **Depends:** SB-015, SB-017, SB-020, SB-040, SB-044, SB-046, SB-047, SB-056, SB-057.
- **Implement:** Export selected data, job status/download queue, authorized private intake and grant confirmation, quota/cost preview before job, history/cancel/retry; separate private/shared areas.
- **Acceptance:** E2E XLSX/PDF/CSV, cancel/retry/restart, permission denied, unsupported source, no proof or private assets in sample, quotas visible.

### SB-059 — Purchase and renewal UI [P0]
- **Depends:** SB-048, SB-049, SB-050, SB-051, SB-052, SB-054, SB-056.
- **Implement:** Checkout plan summary, terms, unique payment instructions, submit/reference/proof, pending/rejected/matched status, receipt history/renewal/cancel/refund help; no false success before verified grant.
- **Acceptance:** E2E fake manual transfer pending->admin verify->entitlement->download, mismatch duplicate and expired order; correct accessible mobile flow.

### SB-060 — Admin navigation and operator permissions [P0]
- **Depends:** SB-006, SB-007, SB-008, SB-039, SB-042, SB-053.
- **Implement:** Distinct admin shell: catalogue/rights, import/review/jobs, provider/settings, customer/plans/payment/fees/usage/support/audit. Permission guards API and UI; owner invariant, explicit destructive confirmations.
- **Acceptance:** Nonadmin sees none and API denied; role-based view/actions, admin navigation tests, mobile useful; no placeholder dead links.

### SB-061 — Admin lead and supplier operations [P0]
- **Depends:** SB-011, SB-012, SB-015, SB-060.
- **Implement:** Bulk candidate import from permitted CSV/XLSX, normalize/qualify Egyptian suppliers, duplicate/multiple sources, statuses no reply/no contact/declined/approved, consent audience proof maintenance, source update date.
- **Acceptance:** Dry-run/batch errors, import duplicates/idempotency, no unauthorized leads published, revoked/expired rights removed from public visibility.

### SB-062 — Admin import, review and publication console [P0]
- **Depends:** SB-015, SB-016, SB-017, SB-028, SB-033, SB-040, SB-042, SB-044, SB-060, SB-061.
- **Implement:** Mapping preview, batch import, per-field review with evidence, corrections/split/merge, staged vs published, publish/rollback/revoke, quality KPIs and export preview; batch operations bounded.
- **Acceptance:** E2E import->review->approve->publish->subscriber search/export, bulk rollback/permission denial and stale review conflicts, no source evidence leak.

### SB-063 — Admin account, plan and entitlement console [P0]
- **Depends:** SB-045, SB-046, SB-047, SB-060.
- **Implement:** Manage plan versions, search accounts, grants/revocations/trials, limit usage/force logout and access changes with reasons, bulk invites/actions dry run.
- **Acceptance:** E2E plan edit keeps existing terms, role expiry, bulk preview/reject unsupported, audit, cross-account data denied.

### SB-064 — Admin payments and reconciliation console [P0]
- **Depends:** SB-049, SB-050, SB-051, SB-052, SB-053, SB-054, SB-060.
- **Implement:** Queue by reference/status, compare verified statement record vs order, masked proof, approve/reject/unmatch adjustment, duplicate/mismatch warnings, bulk CSV dry-run and safe review, refund/receipt/report exports.
- **Acceptance:** E2E duplicate and mismatches remain unpaid, exactly-once approval, refund, 200 synthetic records reconciled, file scoped, no real external finance actions.

### SB-065 — Feedback, support and data correction center [P0]
- **Depends:** SB-008, SB-028, SB-042, SB-054, SB-057, SB-060.
- **Implement:** Member ticket/report wrong offer/rights takedown, admin queue states and notes, correction workflow, FAQ and support/contact, privacy requests; never publish dispute/private info.
- **Acceptance:** E2E submit/review/correct/notify, audit, revocation immediate, one user cannot read another request.

### SB-066 — Growth funnel and referral measurement [P0]
- **Depends:** SB-008, SB-045, SB-048, SB-051, SB-052, SB-053, SB-055, SB-060.
- **Implement:** Opt-in lead records, source/campaign/referral attribution, derived funnel + paid activation and cohort metrics, manual partner agreement and commission rate/eligible settlement/refund adjustment; no bulk spam.
- **Acceptance:** Test unique/reference attribution, paid vs lead distinction, refund commission reversal, privacy opt-out, no misleading revenue or fake testimonials.

### SB-067 — Admin operational dashboard and batch controls [P0]
- **Depends:** SB-033, SB-037, SB-040, SB-041, SB-047, SB-051, SB-053, SB-060, SB-061, SB-062, SB-064, SB-065, SB-066.
- **Implement:** Quality/admin KPIs, pending review/jobs/permissions/payments/support, costs/spend/quotas/source health, cash/recognized result, alerts on failed jobs/stale data/grants; bulk actions confirm and idempotent.
- **Acceptance:** Test numbers against fixture totals + partial/failure; actionable linked queues and role scoping; 200 member workload manageable without manual file delivery.

### SB-068 — Accessibility, localization and UX regression [P0]
- **Depends:** SB-055, SB-056, SB-057, SB-058, SB-059, SB-060, SB-061, SB-062, SB-063, SB-064, SB-065, SB-066, SB-067.
- **Implement:** Audit complete Arabic RTL user/admin workflows, mobile, keyboard, contrast, numerals/currency/date, clean loading/empty/errors, consistent controls, responsive tables; expand real frontend tests.
- **Acceptance:** Automated UI suite plus documented visual checks phone/tablet/desktop and longest Arabic names; no clipping, dead controls or accidental English fallback.

### SB-069 — Publication and retention compliance walkthrough [P0]
- **Depends:** SB-012, SB-042, SB-044, SB-054, SB-055, SB-057, SB-058, SB-062, SB-065, SB-068.
- **Implement:** End-to-end test allowed and forbidden supplier/source/audience variants, consent version, withdrawal/takedown/expiry across search/export/cache/assets/alerts and retention on private/financial records.
- **Acceptance:** Automated negative matrix and owner-readable runbook, zero leaked fields/artifacts after revocation at server; already downloaded files limits disclosed.

## G — release engineering & validation

### SB-070 — Deployment and configuration runbook [P0]
- **Depends:** SB-003, SB-004, SB-040, SB-041, SB-054, SB-068, SB-069.
- **Implement:** Production-style single origin static Angular/API, TLS/reverse proxy, secrets/migrations/health/readiness, durable storage/worker, resource quotas and logs, choose cost-efficient hosting only after owner approval; documented local dev.
- **Acceptance:** Build production artifacts, staging clean startup behind proxy, DB migration and UI/API smoke including storage/restart; no public deployment or payment activation by task.

### SB-071 — Backup, restore and migrations acceptance [P0]
- **Depends:** SB-003, SB-041, SB-042, SB-051, SB-053, SB-070.
- **Implement:** Document encrypted backup and restore for DB/assets/keys consistent snapshot, migration rollback/forward recovery, retention, old private artifacts quarantine; rehearsed isolated restore.
- **Acceptance:** Fresh+upgrade production-like schema, backup restore and checksum, entitlement/settlement/jobs consistency, failure recovery; origin database untouched.

### SB-072 — CI, security, license and reproducibility [P0]
- **Depends:** SB-001, SB-002, SB-004, SB-010, SB-029, SB-038, SB-068, SB-070.
- **Implement:** Update CI for build/format, unit/integration/architecture/frontend, both supported DB engines, security/license/secrets/egress tests, fixtures safe; no mandatory paid tooling, live tests opt-in.
- **Acceptance:** CI pass at exact revision or explicit blocker, non-flaky tests, no license incompatible dependencies, no real secrets, no fake test count.

### SB-073 — Capacity, reliability and cost benchmark [P0]
- **Depends:** SB-033, SB-037, SB-040, SB-041, SB-043, SB-044, SB-047, SB-064, SB-067, SB-070, SB-072.
- **Implement:** Measure synthetic/authorized catalogues at pilot scale per Architecture, 10k offers, up to 200 distinct users/20 concurrent reads, order reconciliation and job concurrency, memory/storage/download time and simulated provider quota; estimate per published/converted offer.
- **Acceptance:** Record hardware/dataset/percentiles/throughput/limits and cost denominators; restore after crash; zero double charge/leak; if target fails fix or obtain explicit exception.

### SB-074 — Full commercial acceptance suite [P0]
- **Depends:** SB-046, SB-047, SB-051, SB-052, SB-053, SB-054, SB-058, SB-059, SB-062, SB-064, SB-068, SB-069, SB-070, SB-071, SB-072, SB-073.
- **Implement:** Run full integrated suite fresh database + upgrade + real API/Angular, guest->sign-up->sample->order->manual verification->activation->search/compare->export->renew/refund/expiry and private conversion with fake provider; admin source/import/review/publication/rights revoke.
- **Acceptance:** Record test evidence and screenshots sanitized; no skipped mandatory gates; failed/incomplete work remains open; verify actual runtime not merely build.

### SB-075 — Pilot operational checklist and evidence gate [P0]
- **Depends:** SB-033, SB-053, SB-066, SB-067, SB-069, SB-070, SB-073, SB-074.
- **Implement:** Prepare owner-run 5–10-customer pilot script and sample, supplier consent and data scope, pricing/term/refund, tax/legal/payment onboarding and provider live smoke checklist; all external approvals recorded separately; track support time and funnel.
- **Acceptance:** Synthetic pilot dry run passes; actual permission/payment/price/legal/production sign-offs remain external until owner supplies evidence; paid feature remains off otherwise.

### SB-076 — Final acceptance, handoff and safe release switch [P0]
- **Depends:** SB-071, SB-072, SB-073, SB-074, SB-075.
- **Implement:** Independent audit against all P0 tasks, report exact technical vs external statuses, risk fixes, operator runbook, backup/rollback, config and release check, final commit and ledger. Feature-disabled later work does not block pilot if gates independently valid.
- **Acceptance:** No open P0 technical defects for advertised flow, all test evidence revision-bound, owner release gate explicitly separate and locked until approval; no claim launch occurred.

## H — required future-ready improvements (P1, feature-disabled until approved)

### SB-077 — Hosted payment link and reconciliation adapter [P1]
- **Depends:** SB-049, SB-051, SB-052, SB-053, SB-054, SB-064, SB-076.
- **Implement:** Add one replaceable hosted-payment-link workflow using documented provider sandbox or fake and manual verified exported statement; optional signed webhook only if documented, validate signature/timestamp/event replay, reconciliation before grant; no live credential use.
- **Acceptance:** Contract/sandbox permitted fixtures success/failure/replay/wrong amount/refund and manual fallback; admin switch without code changes; real merchant onboarding external.

### SB-078 — Supplier self-service onboarding [P1]
- **Depends:** SB-011, SB-012, SB-015, SB-016, SB-017, SB-042, SB-060, SB-061, SB-062, SB-076.
- **Implement:** Optional restricted supplier role/portal invites, upload/map catalogue and choose publish/AI/media/price audience settings, draft approval/revoke, updated catalogue notifications, opt-in enquiry metrics, no exposure to other suppliers.
- **Acceptance:** Tests cross-supplier isolation, consent/revoke, private prices and multiple sheets, owner admin review before public publication; feature disabled if no operator approval.

### SB-079 — Replaceable storage/search/mail alternatives [P1]
- **Depends:** SB-035, SB-041, SB-043, SB-054, SB-070, SB-076.
- **Implement:** Implement credible second adapters or configurable provider-neutral standard interface (S3-compatible private assets, alternate SMTP/email transport, alternate DB/search implementation only where demand/benchmark justifies); migration/cutover safe and revert.
- **Acceptance:** Contract fake/integration tests across adapters, data scope/TTL and credentials preserved, config swap, no duplicate storage charges; defer live accounts and hosted search unless authorized.

### SB-080 — Extended local vision tooling [P1]
- **Depends:** SB-029, SB-035, SB-037, SB-038, SB-073, SB-076.
- **Implement:** Optional local multimodal provider with exact compatible model license, documented hardware footprint, strict schema/evidence, worker resource isolation, no network by default. If infeasible, preserve fallback and report measured limitation rather than force expensive hardware.
- **Acceptance:** Run benchmark if available, compare memory/runtime/precision with local OCR/remote; adapter contract tests with fake, no unsupported model advertised; kill switch and restricted inputs remain local.

### SB-081 — Partner self-service and cohort improvements [P1]
- **Depends:** SB-053, SB-066, SB-067, SB-076.
- **Implement:** Feature-gated partner dashboard/codes and eligible settled-refund-adjusted commissions, reusable cohort analytics/retention and opt-in lifecycle reminders; owner reconciliation only, no automated payouts.
- **Acceptance:** Refund/duplication/revoked partner/privacy tests, attribution transparent, no payment destinations exposed, meaningful cohort measures.

### SB-082 — Versioned independent integration seams [P1]
- **Depends:** SB-002, SB-007, SB-012, SB-043, SB-045, SB-046, SB-047, SB-076.
- **Implement:** Document versioned API contract, product search/offer references, service-specific quotas and authorization; optional future launch via delegated scoped token with explicit consent, disabled stub/contract, no other product coupling, shared DB, shared secrets or branding.
- **Acceptance:** Contract tests compatibility/versioning and unauthorized cross-product access denied, no external API requests, no inter-product login/payment linkage implemented.

### SB-083 — Post-pilot review and release maintenance [P1]
- **Depends:** SB-075, SB-076, SB-077, SB-078, SB-079, SB-080, SB-081, SB-082.
- **Implement:** Owner-guided post-pilot prioritization; implement retention/quality fixes based on anonymized feedback, monitor cost and permission expiry, refine pricing experiment via immutable plan versions. If no actual pilot evidence, create operational playbook and do not fabricate data.
- **Acceptance:** Document real feedback if approved/available or explicit external pending; versioned plan, measured regression run, independent P1 acceptance and outstanding approvals; no auto-launch.
