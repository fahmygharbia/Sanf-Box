# Sanf Box — owner-aligned pilot-first execution plan (v2)

Decision date: 2026-12-16. Planning-only revision. This document and START-HERE.md control execution order and pilot scope. The previous 83 SB tasks remain a long-term requirements register, not 83 prerequisites to first sale. Preserve their security/quality contracts where applicable; where business model, human-review workflow, release ordering or payment default contradict v2, v2 takes precedence. Do not mark an SB task closed from partial pilot evidence. Do not implement later-stage commercial modules without renewed owner approval.

## 1. Accepted product decisions

- First commercial product: sell a curated, dated supplier-file bundle; one consolidated file plus separate per-supplier files, all merchant segments. Test actual willingness to pay before finishing the full subscriber platform. No promised supplier/product counts, price guarantee, availability guarantee, margin or income results.
- Preserve the current extraction-first workflow: enter a channel handle/link or website, choose permitted date range, fetch/refresh available observations, extract and organize automatically, inspect results and download. Directory is an additional entry point, not a mandatory prerequisite for a private extraction. Existing links, pictures, contacts, Arabic RTL PDF/DOCX, and user-facing refusal for private/unsupported sources must be preserved. Add XLSX, not replace PDF/DOCX.
- Supplier directory grows continuously: one supplier can have multiple channels, websites, direct files and manual records. An operator can qualify a source submitted/searched by a user for public discovery under independent source/rights rules. A user's private file, extraction, or private price tier does not become shared automatically. Track interest by minimal aggregate metrics, not unnecessary raw user queries.
- Available authorized public sources, documented permitted interfaces and direct supplier-provided data; private Telegram channels, restricted groups and unsupported access are clearly refused without bypass, joining or charging a successful-use allowance. Public technical reachability alone is not permission for commercial redistribution/model processing. Facebook page/group connector is enabled only for an actually supported permitted route; authorized supplier export/manual import is a valid alternative. No mass harvesting or automatic private-source enrollment.
- User can extract one supplier, a bounded selected group, or a selected/search-filtered comparison. Never expose or export the entire directory/underlying cache to one ordinary account. Administrative pilot bundle creation is a separate audited privilege with bounded authorized sources, not a bypass for subscriber access.
- SKU/product code/variant identifier (supplier-specific) is distinct from category/subcategory (classification). Preserve both original and normalized values, optional fields remain unknown, never convert code into category; same SKU from two suppliers is not global identity. Preserve images, links, unit/carton/quantity/tier/currency, price evidence, availability and time. Contact opens authorized business channel, with editable ready-to-send message and original product link; do not auto-send.
- Automatic, evidence-based extraction and review; local parser/OCR first where reliable, compatible AI for complex cases, schema and evidence validation, retry/fallback only allowed by policies and budgets. No routine human approval required per query. Operator optional exceptions/corrections, quality sampling, suppression, supplier consent and pilot batch quality gate. Uncertain fields explicitly unknown, ambiguous identity quarantined/labelled, no invented price or product. No silent publication of unlicensed data.
- Approvals from owner: cross-supplier product search uses a lightweight query/index then verifies or refreshes the relevant sources; keep extraction history/downloads for a configurable limited time; allow private direct source use without waiting for directory inclusion (separate public qualification); future monthly subscription with bounded search/extraction quotas and optional top-up. Exact limits/price/terms are not approved yet.
- The eventual commercial portal uses electronic payment as primary path, server-verified successful payment then exactly-once entitlement activation; manual reconciliation for pilot and exceptions by authorized admin only. No gateway provider selection/real payment onboarding yet. Do not require subscription billing to deliver a small manual file pilot.
- Ratings/reviews: possible later optional feature, OFF by default. Do not implement ratings in pilot. Later design must include eligibility, moderation/reporting/dispute, anti-abuse, no fake reviews/verified-supplier claims, and supplier/operator response where appropriate. Admin can enable/disable feature, hide/unhide supplier or source, suppress records independently, with reason/audit and immediate server-side enforcement. Hiding is not deletion; no retroactive promise to revoke already downloaded files.
- Standalone Egyptian product; no other product brand, account integration, or dependency. Remain within current C#/.NET and Angular stack. No rewrite or new mandatory paid infrastructure.

## 2. Database-backed cache — mandatory design, not permanent static catalogue

Keep efficient DB-backed reuse. Existing PackBuild.cs probes supplier signal, checks TTL, and may return a cached pack; EfPackCacheStore currently replaces one entry per supplier kind/value. Preserve useful behavior, but final artifact cache must not be the only reusable data layer. Introduce scoped structured observations and reusable extraction evidence (where lawful), media identity, and separately generated artifacts. Prefer SQL Server currently wired by API; do not add PostgreSQL runtime as pilot blocker, record it unsupported until separately verified. Existing data/schema preserved through migration.

- Source check policy: per source type/supplier, configurable refresh/check interval, explicit next-check time, source signal/cursor and last successful check. Suggested initial default for active sources: 6h (12h option), subject to synthetic performance/cost tests and owner operational config. Distinguish TTL from scheduling and source update rate; use bounded refresh worker, active/recently requested sources prioritized. Never force every source call for one search. Admin can pause, skip, recheck selected source, set interval or max attempts, disable source/provider. User-requested refresh is rate/permission/usage bounded; stale-result fallback explicit.
- Field granularity: price, stock, min/order/carton quantity and tier are independently refreshable; suggested active offer check every 6h/12h as configurable. Identity, name, classification and stable image allowed longer reuse (e.g., 7 days as tentative setting only) and invalidated immediately on changed evidence/content hash, correction, revoked permission or parser/model revision. Source fetch/check may reveal changed text, image, deletion; never assume a stable picture means stable price. Record published/observed/last-checked/effective times and field-specific unknown/stale state, not false live-stock claims. Deleted/withdrawn item suppress/invalidate only with evidence; a partial crawl cannot establish deletion.
- Store distinct evidence/cache scopes: canonical source, authorization grant and audience/tier, user/tenant where private, retrieval window/range & cursor, source revision/hash, parser/model/processing version. Never reuse an authorized private response in shared or different-account result. Share identical permitted public-scope work only with correct authorization, not all content. Media re-use by verified digest within rights; no repeated AI for unchanged input, no duplicate parallel builds. Changes in output filters/formats regenerate artifacts from valid structured cache, not fetch all sources. Revocation or suppression immediately blocks new access, scheduled cleanup based on retention. Previously delivered artifacts have a recorded issue date; never silently update a purchased historical file.
- Normal read: fresh scoped cached observations -> search/filter and present timestamp -> separately schedule bounded due refresh. Stale: display date/stale state, trigger eligible refresh, show update status; require refresh or explicit stale acceptance for operator package if relevant old data. Cold source: bounded job, explicit partial/unavailable/no-results. Source failure never extends freshness, erases previous price or fabricates stock. Each individual cache hit, refresh/no-change, content change, AI reuse, fallback, rate/cost, and latency is measurable. Keep source revision/field timestamps distinct from generated-file date.
- Comparison: find candidate products/suppliers using DB index, filter authorized fields and tiers BEFORE counts/facets, verify only relevant stale/due source subset. Display source freshness/unknowns, same specification/variant/price unit/currency/MOQ comparison. No automatic ranking as "best" based only on raw price. Selected rows/filters and explicit snapshot bind export exactly to what user selected.

## 3. Immediate scope: initial supplier-file pilot

Internal operator path: authorized source or manual entry/upload -> auto extraction -> structured result with source/image/field status -> optional exception correction -> selected suppliers/categories/rows -> preview -> generate per-supplier and consolidated PDF/DOCX/XLSX (and ZIP containing separate files when chosen) -> versioned dated package/sample -> controlled delivery after confirmed sale. Existing extraction screen and admin reused; no need for redesigned full subscriber dashboard.

Public pilot: simple sample/offer page or approved direct sales channel, actual sample and coverage/date, explicit price/format/usage/terms. Lead/order register and controlled delivery with one-off purchase record/unique reference, manual verification against actual receiving statement and buyer-specific access, no full recurring billing. Do not request personal bank login/PIN/OTP; owner approves legitimate payment method, legal/tax/terms, scope and deployment before real sale. Manual pilot is practical, not future payment default. Do not operate unapproved live data, provider spend, publication, contact outreach or real payments during engineering. Prepare demo with synthetic fixtures only.

### 4. Executable pilot backlog

15 independently verifiable milestones, all initially NOT_STARTED. IDs SP-001..SP-015 are pilot gates and cross-reference SB requirements, not extra counted closures of the original 83. Each milestone can use narrower commits/tasks as needed but must close only with actual evidence and a published revision. Start earliest eligible by dependencies. If genuine external blocker: mark blocked and proceed on independently eligible offline work. Do not add unrelated scope, fully build future subscriptions or wait for ratings. Agent stops at SP-015 and hands off for owner acceptance. Original SB register remains for phase 2 reconciliation. Recheck current repo code before making changes; not every baseline finding is still present.

### SP-001 — Baseline and regression reproduction
- Depends: none. Trace SB-001–004, SB-070–072.
- Implement: pin HEAD, inspect AGENTS/README/current API/CLI/Angular routes/migrations/jobs/cache, restore/build/test existing stack with disposable SQL Server and configured OCR; list actual supported formats and adapters, benchmark current authorized/synthetic fixtures, record failures, fix startup blockers only. No rewrite or new DB provider.
- Acceptance: record exact SHA, .NET/Node/OCR/Arabic data, actual API+Angular+CLI startup, existing PDF/DOCX output and test results; missing runtime/SQL explicit BLOCKED, no fake pass.

### SP-002 — Pilot security and controls
- Depends: SP-001. Trace SB-004–010, SB-012.
- Implement: scoped account/admin authorization for jobs, files, cache, source URLs, progress, cancel, hub; egress SSRF/DNS/redirect, credentials, upload safety, CSRF/rate limit; production-disabled switches for commercial, external model, public feature, source kind/supplier and artifact. Existing owner invariant; clear source-private/forbidden reason. Use synthetic/authorized fixtures.
- Acceptance: isolation matrix for two accounts and admin; private channel rejected without retry/join; loopback/redirect & oversized uploads refused; auth denied on direct URL/API, gated feature no side effects; audit actor/reason; old unscoped artifacts quarantine. No known high/critical exposed issue.

### SP-003 — Supplier & source management
- Depends: SP-002. Trace SB-011–015, SB-061.
- Implement: one supplier with many typed sources, optional supplier with no online source, business contact and original links, tags/category/geography, identity dedup, permission and audience/price tiers, source discovery/qualification and status. Admin add/edit/hide/unhide/pause contact/source/supplier; source and supplier controls enforced in API/jobs/cache.
- Acceptance: manual vendor with no URL, duplicate handle aliases, user-proposed source private until eligible; multiple sources; allowed/denied/expired/revoked source; hidden supplier omitted from search/count/export/job; unhide audited no automatic rights bypass.

### SP-004 — Canonical result and freshness model
- Depends: SP-003. Trace SB-013–014, SB-031–032.
- Implement: structured scoped DB product, source observation, offer, price tier, image/field evidence, source-original SKU and independent category, separate variant, minimum sale quantity, unit/carton, currency, contact/source timestamps and freshness state; safe migration; no invented fields.
- Acceptance: real SQL persistence roundtrip/upgrade (SQL Server); same SKU across suppliers, category distinct, nullable price/stock, EGP vs unknown currency, multi-tier, new price vs old, out-of-order observations, absent new field and stock unknown; scoped queries no leak.

### SP-005 — Direct input and file import
- Depends: SP-003, SP-004. Trace SB-015–017.
- Implement: operator manual product entry (image upload optional), CSV/XLSX mapping (Arabic/English aliases), PDF/DOCX import and images, supplier file version, validation preview, duplicate detection and row/field errors, safe attachment handling and source provenance; user private import route may stay disabled until later UX.
- Acceptance: supplier with direct XLSX only, PDF scan/text, DOCX and image batch, manual SKU/category/import price tier, ambiguous header, malformed/excess input, formula/macro no execution, repeated file idempotency, isolation and permission; no need for Telegram link.

### SP-006 — Source acquisition and lifecycle
- Depends: SP-002, SP-003, SP-004. Trace SB-018–020.
- Implement: keep handle/link/store input, allowed Telegram path and explicit private rejection, existing web connectors, source date range/post count caps, pagination/variants/partial handling, permitted Facebook page/group import path where viable (otherwise clear unsupported; direct files work), typed source result and safe checks. Preserve current supplier download behavior through shared use case.
- Acceptance: fixtures per supported existing adapter, multiple pages/variants, private/unavailable no-success charge, cap and failed later page partial, no claim of full history; source checked only when eligible. No live platform mass requests.

### SP-007 — Automated extraction and image logic
- Depends: SP-004, SP-005, SP-006. Trace SB-021–027, SB-029.
- Implement: classify irrelevant vs product/offer/unknown, normalize Arabic/mixed digits, evidence-aware album/adjacency/caption grouping, multi-item collage/variants, local OCR preprocessing/read price only with explicit evidence, keep text-only/image-only results, provider-independent validated vision schema with per-field uncertainty, group-level fallback and distinct SKU/carton/MOQ/price. Replace blanket no-image-price rule with evidence-based extraction; no manual approval in normal request.
- Acceptance: fixtures before/after-caption, separate irrelevant posts, repeated images, multiple photos/products, >10 images, OCR price/code confusion, image price, missing/corrupt images, conflicting offers, mixed partial success and malformed model responses; no silent loss or invented price; reproducible local vs alternative OCR benchmark, no mandatory remote spend.

### SP-008 — Configurable providers and budget
- Depends: SP-002, SP-007. Trace SB-035–039.
- Implement: selected OCR/vision adapter and compatible primary/explicit ordered fallback, existing Gemini/Cloudflare options, local-only, encrypted/masked keys, provider enable/disable, purpose/data authorization, versioned model/prompt, per-call and total quota/budget/rate/concurrency, typed errors. Keep local choice and operator config; no forced paid fallback.
- Acceptance: fake provider tests select Cloudflare before Gemini when configured, disabled provider never invoked, local-only no outbound, rate/timeout/schema/fallback/cost record, budget limits under simultaneous calls, rotate safely without rebuild, admin toggles API+UI; actual paid calls off.

### SP-009 — Automated quality, dedup and exception workflow
- Depends: SP-004, SP-007, SP-008. Trace SB-028–034.
- Implement: evidence-aware dedup across OCR/vision/structured source, preserve variants, source/tier/price revisions, reject false matches; automated validation statuses, optional operator exception/correction/suppress with audit and evidence, no per-job approval. Pilot package quality reports; held-out benchmark using diverse synthetic/authorized groups, old audit sample failure patterns, actual precision/recall denominators. Preserve existing useful output format.
- Acceptance: same product repeated dedups, same image different supplier/variant no merge, older price never replaces valid newer compatible price, source removal evidence; uncertain fields unknown; operator overrides checked and history retained; no mandatory manual workflow. Before selling, demonstrate owner-approved usable coverage and quality, record missing fields and failures. Existing Architecture benchmark targets retained as expansion-quality targets; pilot sample may be smaller with explicit uncertainty and owner review, never ship known wrong or unauthorized fields.

### SP-010 — Durable jobs, structured DB cache and freshness
- Depends: SP-002, SP-004, SP-006, SP-008, SP-009. Trace SB-040–041, SB-019, SB-031.
- Implement section 2 policies: persistent job/cancel/progress/lease/resume and worker queue; cache structured observations/media + artifacts separately; admin TTL/schedule config, source probe, per-field freshness, active source periodic refresh bounded by rate/budget, scoped hash/AI reuse, single-flight, stale/failure behavior and cleanup. No external cache service mandatory.
- Acceptance: real SQL tests concurrent workers/same source due refresh, restart/cancel/lease, warm cache no repeated network/AI, changed price updates while unchanged image reused, old currency/tier not overwritten, expired stale and source failure, changed image reprocess, revoked/hidden and cross-account cache denial; log timings and hit/refresh ratios on synthetic load. Source schedule configurable and paused sources never fetched.

### SP-011 — Results, scoped filters, comparison and media
- Depends: SP-009, SP-010. Trace SB-043, SB-057–058.
- Implement: preserve source extraction screen, list results and basic authorized directory, results filter/search by supplier/category/SKU/name/price/unit, limited selected supplier group, selected comparison, source link, contact draft/copy/open, image enlargement/zoom and allowed individual download with current entitlement/grant. Basic DB query for scoped comparison; do NOT build full global discovery UI/advanced alerting yet.
- Acceptance: responsive RTL, keyboard support, correct selected rows/units/timestamps, no links/contact invented, unauthorized asset or hidden supplier denied, search uses DB and only refreshes relevant due sources, no full directory scan or source fan-out, empty/partial/unknown states, photo zoom/close/download succeeds only permitted.

### SP-012 — Export, bundles and anti-bulk limits
- Depends: SP-010, SP-011. Trace SB-042, SB-044, SB-047, SB-058.
- Implement: preserve pictured/linked RTL DOCX and PDF; XLSX filterable with SKU and category separate, useful images/thumbs or authorized links, Unicode/formula safety. One supplier, bounded multi-supplier or selected filters/comparison; scope/entitlement before rows generation. Internal operator versioned consolidated+individual pack/ZIP, per-supplier manifest, date, coverage and limitations; immutable issue artifact and checksum, protected access and limited history downloads. Per-account source count/rows/images/export count/rate/parallel quotas (admin configurable finite defaults; actual limits validated, not hardcoded commercial plans), cumulative extraction/export budgets across endpoints, server-side pagination and no complete database export to ordinary users. Pilot purchased pack is explicit separately curated product, not unrestricted live directory dump.
- Acceptance: render/open PDF, DOCX, XLSX, ZIP manifest matches selected scope; comparison filtered export exact rows and evidence, media protected; unauthorized tiers excluded, injection cells safe, quotas atomic under concurrent/replay/cached requests, block cumulative sweeping/pagination bypass and all-supplier request; admin separately bounded audited bundle build. Fail/empty/private attempt no successful-use charge; actual upstream spend still recorded.

### SP-013 — Minimal operator console and sale presentation
- Depends: SP-003, SP-008, SP-010, SP-012. Trace SB-055, SB-060–062, SB-067–069.
- Implement: keep existing admin and add only pilot controls: add manual/source/import, extraction Jobs, cache freshness/TTL, exception quality, configure allowed providers and finite limits, versioned package draft/preview/sample/publish/unpublish, available formats/scope/date and manually approved price offer. Minimal Arabic public sample/offer page or owner-approved direct delivery export, feature hidden until owner enables. Ratings/advanced subscriber screens disabled.
- Acceptance: operator can go from supplier intake to real authorized synthetic pack and sample preview without code changes; nonadmin cannot change settings, unpublish/hidden supplier blocks new exposure, mobile and desktop flows coherent, no inert production controls; no misleading supplier count/promised live stock.

### SP-014 — One-off pilot order and controlled delivery
- Depends: SP-012, SP-013. Trace SB-045–055, SB-064–066.
- Implement: minimal order/lead register with one-off pack version and approved amount/currency, unique reference, pending/confirmed/rejected/refund status, manually verified settlement by authorized admin, safe optional redacted proof and limited history; grant download to correct buyer exactly once, explicit retention and support contact; basic sales/fulfillment and cost/time metrics. Do not build recurring plans or custom payment gateway yet. Design order boundary so later hosted electronic gateway is primary and manual exceptional.
- Acceptance: fake payment only, duplicate/reference/amount mismatch/parallel approval/unauthorized access, buyer receives only allocated pack after verification; no release by client screenshot alone, refunds/reversal recorded; gross receipts separate from fees/costs/refunds. No real transaction before owner/institution/legal approvals.

### SP-015 — Release candidate, pilot evidence and handoff
- Depends: SP-001..SP-014. Trace SB-010, SB-070–076, SB-083.
- Implement/verify: build, targeted and final regression, SQL migrations fresh+upgrade, clean API and Angular runtime, exporter visual inspection, capacity/cache/cost test with bounded synthetic inputs, backup/restore & configuration/deploy runbook. One operator workflow from source/file -> automatic result -> filtered and consolidated/individual image-rich pack -> preview/sample -> mock sale -> download. Include first-pilot checklist, owner-approved actual authorized data scope, terms/payment destination/trust, organic acquisition, support time, price experiment and refund policy. Feature flags OFF until approved. No active commercial subscriptions or all-directory bulk API.
- Acceptance: report exact revision/tests/errors/skips, quantitative observed quality/coverage/cache latency/cost (no made-up success), screenshots/sanitized sample and instructions. Owner approval and external data/payment/hosting/legal checks recorded separately. If a gate fails, mark blocked/partial and explain; no go-live claim. Hand off, stop before phase 2.

## 5. Later roadmap (not current execution authorization)
- Phase 2: refine broad directory search, filtered catalogue and comparisons across relevant cached sources, expanded user-facing extraction/import history, saved suppliers/searches and updates, bounded usage and top-ups. Advance when pilot evidence establishes value. Decide real retention/plan limits, pricing and exact source refresh thresholds using evidence.
- Phase 3: full self-registration, plans/versioned entitlements, hosted electronic checkout and verified signed/idempotent provider events/settlement, renewal/refund, admin support/permissions/reporting, manual exceptions; one-off packs remain separate. Adapt SB-045–054, SB-056–069 and move SB-077 into required commercial gateway launch scope, not optional after commercial subscriptions.
- Later: supplier self-service, optional ratings moderated and disabled by default, richer notifications, local/provider alternatives and independent future integrations. Reconcile remaining SB requirements against approved phase scope; preserve IDs and acceptance, never claim all 83 completed after pilot.

## 6. Pilot execution ledger (initial)
| ID | State | Evidence / tested SHA / commit |
|---|---|---|
| SP-001 | NOT_STARTED | — |
| SP-002 | NOT_STARTED | — |
| SP-003 | NOT_STARTED | — |
| SP-004 | NOT_STARTED | — |
| SP-005 | NOT_STARTED | — |
| SP-006 | NOT_STARTED | — |
| SP-007 | NOT_STARTED | — |
| SP-008 | NOT_STARTED | — |
| SP-009 | NOT_STARTED | — |
| SP-010 | NOT_STARTED | — |
| SP-011 | NOT_STARTED | — |
| SP-012 | NOT_STARTED | — |
| SP-013 | NOT_STARTED | — |
| SP-014 | NOT_STARTED | — |
| SP-015 | NOT_STARTED | — |

Pilot engineering complete: 0/15. Original SB complete: 0/83 (unchanged at planning baseline). All external go-live approvals pending. Update each milestone with actual test/migration/runtime evidence, exact tested SHA, commit and residual restrictions. Do not include actual supplier/contact details, raw private data, payment proofs, keys, private commercial targets, or other product names in this public repository.
