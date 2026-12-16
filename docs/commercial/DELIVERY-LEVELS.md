# Sanf Box — complete staged engineering delivery (v3)

Owner direction, 2026-12-16: after the owner starts implementation, deliver the MVP early and CONTINUE engineering through the full standalone product while MVP operations can proceed independently. Keep new functions disabled until their technical and operational gates pass. No automatic deployment, real spend, source acquisition, payment activation or publication. Owner controls real operation, price, provider approval and release; these external gates do not stop independent offline engineering.

Precedence: START-HERE.md, this staged execution order and UX-EXPERIENCE.md, then PILOT-EXECUTION.md for pilot implementation requirements. Original SB backlog, architecture and product are preserved for full-scope verification; compatible requirements remain mandatory. V3 supersedes any instruction to terminate after SP-015 or wait for approval before ordinary later-level implementation after execution is started, but not approval for live operations.

## Levels and release boundaries
| Level | Milestones | Deliverable | Activation |
|---|---|---|---|
| 0 — Foundation | SP-001–002 | Existing runtime, security and scopes | Internal tests |
| 1 — Extraction and files | SP-003–012 | Sources/imports, auto extraction, DB cache, media, filtered and dated Word/PDF/XLSX/ZIP | Internal operator sample/bundle when eligible |
| 2 — MVP / first sales | SP-013–015 | Simple bilingual storefront, admin packages, one-off manual pilot sale/delivery | Owner may use after independent MVP gates; continue engineering |
| 3 — Member workspace | SF-001–006 | Account, directory, relevant-source search, bounded extraction/history, saved items, support | Trial/invite only if authorized |
| 4 — Commercial subscriptions | SF-007–015 | Plans/features, quotas, coupons, hosted electronic gateway, renewals, receipts and full admin | Primary electronic method after verified gateway + external go-live |
| 5 — Expansion and efficiency | SF-016–021 | Supplier portal, optional ratings, updates, partners, replaceable infrastructure/local models | Each separately feature-gated |
| 6 — Full closure | SF-022–024 | Complete security/capacity/CI/runtime/visual acceptance, reconcile 83 legacy requirements, handoff | Owner controls actual activation |

15 SP + 24 SF milestones = 39 engineering milestones. They are not additional counts of the original SB-001..083 tasks. Each unit may use smaller coherent commits; close only on actual verification. Original 83 IDs and ledger retained; do not claim them closed merely because mapped. Original compatible criteria remain mandatory; if obsolete/conflicting, record exact amended requirement or owner-approved disposition, not fake closure.

## Working while MVP operates
- Work only on latest execution/commercial-launch, read repo/AGENTS instructions and current ledger. Earliest eligible by level and dependencies. Do not restart or rewrite current tool; preserve working behavior. One modifying execution at a time; coherent published milestones/checkpoints. If technical blocker, document and fix or move to independent eligible scope; never bypass required dependency. External-only gate: record engineering evidence separately, leave flag OFF, continue offline eligible work. Stop only on explicit owner stop, full handoff, or genuine absence of eligible work; do not stop after MVP.
- After Level 2 maintain backwards-compatible API/DB/exports and operate development separate from any running MVP instance. Additive migrations, expand/migrate/contract when appropriate, upgrade/fresh isolated DB tests, backup and restore/rollback plan; no production data changes without explicit authorization. Preserve buyer's original immutable issue date and snapshot. Release revisions recorded, feature gates at API/UI/worker before side effects; staff can hide functions/sources/suppliers, auditable. No flag enabled just because implementation exists.
- Each milestone: normal/negative/boundary/concurrency/replay tests, actual runtime + SQL verification for affected persistence, scoped regression, rendered UI in AR/EN and themes where affected, evidence/test commands/results, exact tested SHA and commit, unresolved limitation. Publish coherent closure and update ledger; never use build alone or fabricate results. Level gate includes previous-level regression and next eligible task, external gate separate. Feature-hidden work may continue while owner validates pilot; no auto production deployment.
- Prefer free/local methods where sufficient, interchangeable provider contracts, encryption/secrets, honest costs and metrics. Source grants, allowed interfaces, data/AI/media/export scopes and rights govern every fetch/inference/read/notification. No private supplier/customer/payment/credentials in Git, no unauthorized live provider calls or mass collection. Standalone product; no cross-product branding/account/database/payment coupling.

## Levels 0–2
Execute SP-001–015 in PILOT-EXECUTION.md, applying UX-EXPERIENCE.md, including Arabic and English, System/Light/Dark, toasts, exact absolute date/time in UI and files. SP-015 technical close hands off MVP release evidence then proceeds to SF-001; owner activation, actual authorized data/payment/hosting/legal evidence remain separate. Valid authorized sample/lead validation can happen as soon as appropriate; no real paid orders before operational approval. No requirement to finish subscription modules first.

## Level 3 — member workspace

### SF-001 — Self-registration, onboarding, preferences and account [depends SP-002, SP-013, SP-015]
Trace SB-006, SB-008, SB-055–056, SB-068.
Implement: self-registration/invite, versioned consent, verification/reset/session revoke, limited trial/invite access, profile/password/security, account privacy requests, localized language/theme/notification preferences and membership status. Preserve old account migration; onboarding starts with extraction. Existing owner invariant; admin never exposed.
Acceptance: actual Angular/API/SQL guest->register/invite->login->consent->trial->reset/suspend/expiry, replay/CSRF/privilege isolation, Arabic/English and System/Light/Dark persistence, fake transactional mail, no scope bypass.

### SF-002 — Directory expansion and indexed relevant-source discovery [depends SP-010–012, SF-001]
Trace SB-011–014, SB-032, SB-041–043, SB-057, SB-061.
Implement: DB search/filter/paginate/facets by eligible supplier, product names, SKU, category, variant, price/unit/currency/MOQ/freshness; compare compatible observations and verify/refresh ONLY relevant due sources, not entire directory. Source suggestions/aggregate demand leads qualified separately; private submitted source default private; permitted public directory listing. No complete directory dump.
Acceptance: Arabic/English codes, uncertain/mismatched items, authorized scope BEFORE counts/facets, hidden/revoked excluded, synthetic 10k offer indexed query and bounded refresh; partial/stale date labelled, no private price/contact/asset leakage or broad upstream fan-out.

### SF-003 — Member conversion, usage, history and selected export [depends SP-010–012, SF-001–002]
Trace SB-015, SB-017, SB-040–044, SB-047, SB-058.
Implement: account-authorized own source/file inputs, job/history/download queue, selected suppliers/filters/comparison and permitted media access; finite trial/invite quota with policy seam for future plan permissions, atomic reservation/release, date/source/post/row/image/format/concurrency limits, retained limited history, cancel/retry, scope and purge. Controls survive cache hits and page/API/CLI retries; no unlimited lookup/export.
Acceptance: E2E permitted new source or private file; unsupported/private/empty/failure no success-use, retry/cancel/restart, atomic concurrency and quota preview, cumulative sweep prevention, same logical work not double charged, expired files denied and no cross-account access.

### SF-004 — Member home, saved items and account UX [depends SF-001–003]
Trace SB-056–058, SB-068.
Implement: simple subscriber page with resume, history/downloads, saved products/suppliers/searches/comparisons, usage and current membership, profile/security/preferences, editable contact draft and source link, localized actual dates; no not-ready buttons. Keep navigation readable and concise.
Acceptance: search->save->compare->selected file on actual UI, saved revoked references denied, correct per-account state and restore settings, empty/loading/partial/toast and persistent status, mobile/desktop AR/EN RTL/LTR dark/light/system and keyboard.

### SF-005 — Support, staff permissions and admin controls [depends SP-002, SP-013, SF-001–004]
Trace SB-006–009, SB-060–062, SB-065, SB-067.
Implement: in-app tickets/FAQ/report product/supplier/takedown/privacy, status/assignment/conversations, safe private bounded attachments; granular configurable staff roles (supplier/source, jobs/providers, publication, account management, plans, coupons, support, finance/reconciliation/refunds, feature controls and audit). Staff grants/invites/revokes reason/audit, owner and last capable operator invariant. Distinct from member plan access. Feature/supplier/source/product hide/unhide and rights removal enforced backend; no support bypass.
Acceptance: two account/ticket isolation, allowed-vs-denied staff action incl direct API, role revoke active use, no self-escalation/last-owner removal, correction and withdrawal immediately prevent new read/export, private attachment and audit, accessible UI.

### SF-006 — Workspace integrated gate [depends SF-001–005]
Trace SB-056–058, SB-060–062, SB-065, SB-068–069.
Verify/repair fresh and upgrade isolated DB, real API/Angular, guest->account->source/directory->result/filter/compare/export->history/support; old buyer delivery immutable; feature gates off/on, access denied, expired, quota and withdrawal cases, visual localization/theme. Record actual test and release limits; no invite activation without authorization.

## Level 4 — commercial subscriptions

### SF-007 — Versioned plans, feature permissions and admin editor [depends SF-005–006]
Trace SB-045–046, SB-063.
Implement: draft/publish/archive immutable plan/offer version and price exact minor units/currency, one-off bundles separate from subscription and top-ups, configurable term, explicit trial/free/paid; granular entitlement feature matrix: direct source/file, directory search, source/supplier count, days/posts/images/rows/jobs, compare, PDF/DOCX/XLSX formats, download/media, export count/concurrency, history/retention, add-ons/support. Finite global safeguards even if plan expensive. Admin edit preview/version, previously purchased terms unchanged. Plan permission is not staff role or supplier grant; intersect rights. Staff plan-edit permission separate.
Acceptance: domain+SQL+API+UI draft/version/archive invalid plan/limit/price, exact old entitlement, default-deny and feature-by-feature tests across jobs/assets/cache/search/export, no private data permission override, unauthorized direct editor denied; correct display matrix.

### SF-008 — Entitlement, quotas, credits and lifecycle [depends SF-003, SF-007]
Trace SB-046–047, SB-063.
Implement: account paid/free/trial grants bound to bought plan version; start/expiry, renewal/cancel/suspension/upgrade/downgrade explicit terms and effective dates; top-up credits and expiry, atomic reservations across features/accounts/provider limits, refund/reversal reason, manual admin grant/revoke with audit, bulk dry run. One-off artifact entitlement separate from ongoing plan. Subscriber view consumed/reserved/available/reset time.
Acceptance: real SQL race at last credit, expiry/period boundary, concurrency/replay/retry/empty/cancel/failed provider/reservation cleanup, no double spend; old plan/renew/revoke, correct cached use and actual provider cost even if logical charge released; feature enforcement in all paths.

### SF-009 — Coupons and discounts [depends SF-005, SF-007]
NEW explicit owner feature; trace SB-045, SB-048, SB-053, SB-063, SB-066.
Implement: authorized coupon admin creation/edit/preview/disable, unique normalized code, status, percent/fixed EGP exact rounding and bounded discount (no negative result), eligible plan/offer/version (one-off/initial subscription/renewal/top-up individually), effective start/end absolute UTC displayed local, total/per-account cap, optional min spend/max discount/new/existing eligibility, default one coupon/no stacking, coupon reservation and exactly-once redemption only on verified completion, expire/release pending/cancel, explicit refund/reversal reinstatement policy. No coupon beyond plan permissions/rights/staff role; historic price/discount snapshot retained. Checkout displays original, discounted and final amount; hide other promotion data.
Acceptance: real DB last redemption race, duplicate/replay, wrong plan/version/account/type/currency, expired/paused/cap, percent/fixed rounding, nonstacking, explicit free order rule, release/reversal policy, unauthorized admin and audit. Never double-discount/activate.

### SF-010 — Checkout, one-off orders and renewal intent [depends SF-007–009]
Trace SB-045, SB-048–050, SB-059.
Implement: server price/coupon calculation, immutable plan/offer/order quote and term/version, amount/currency, optional approved tax fields, consent, unique order/ref/idempotency/expiry and payment attempt; explicit one-off, subscription, top-up, renewal; cancellation/release reservations. Hosted checkout presentation and pending/error/state history; no client redirect/screenshot activation. Free grant only explicit approved rule.
Acceptance: invalid/tampered pricing/coupon, duplicate/wrong account, stale/archived terms, expired order, exact quote snapshot, free vs paid, retry and status state; no false success/entitlement before settlement.

### SF-011 — Electronic gateway primary, replaceable adapter [depends SF-010, SP-008]
Trace SB-049–051, SB-077 (required for commercial subscription gate, not optional later).
Implement: payment provider-neutral port capabilities (hosted link/session, verified status/events, settlement, refund), documented actual adapter with contract tests/fake or approved sandbox; electronic checkout primary when operationally approved, manual exceptional/pilot admin path, encrypted rotating credentials, health, enable/disable. Verify authenticated event signature/timestamp, replay/amount/currency/reference and actual provider state; redirect alone never proof. No raw card/PIN/OTP, live money or unapproved credentials. If provider not selected/account unavailable, finish safe port/fake/contract engineering, log external live-adapter gap and keep commercial activation blocked.
Acceptance: documented contract fixtures plus authorized sandbox if available, signed replay/out-of-order/failure/timeout/wrong ref/amount/currency, provider switch/disable no network, API/SQL pending state and manually verified exceptions. No unsupported claim.

### SF-012 — Settlement, reconciliation, refunds and finance [depends SF-008, SF-010–011]
Trace SB-050–053, SB-064.
Implement: authoritative gateway/receiving statement verification, one receipt one allocation, atomic order+entitlement+coupon redemption+outbox; manual masked optional proof not sole evidence, mismatches/partial/overpaid/reused reference queue with audited resolution; safe statement import dry run. Refund/reversals/chargebacks adjust rights/discount/financial record once; gross/disc/settled/fees/commission/refund/liability/recognized revenue/cash/cost/tax input/net estimates separate. No automatic external fund movement without authorization.
Acceptance: real SQL races and duplicate/replay, wrong amount/currency/status, rollback atomicity, refund/chargeback/reversal and coupon policy, >=100 mixed synthetic financial records exact reconciliation, scoped masked proofs, unauthorized finance denied.

### SF-013 — Subscriber billing, renewal, receipts and notifications [depends SF-008, SF-010–012]
Trace SB-054, SB-056, SB-059, SB-068.
Implement: account plan/expiry/feature limits/usage, available top-ups and upgrade/downgrade/renew/cancel, coupon quote + hosted electronic checkout, verified pending/fail/paid status, history/invoice or receipt per approved policy; in-app transactional + configurable email outbox retry/dedupe, expiry reminders, marketing opt-in independent. No auto-renew charges without explicit consent, mandate and supported approved provider; configurable policy. Simple bilingual responsive.
Acceptance: actual E2E plan->coupon->fake verified electronic payment->feature permission->use/top-up/renew/cancel->refund/expiry, exact times and price, failed notification retry no duplicates, old purchased file unchanged, clear toast and persistent status.

### SF-014 — Admin commercial console and operating dashboard [depends SF-005, SF-007–013]
Trace SB-053–054, SB-060, SB-063–067.
Implement: admin grouped account invites/revoke/usage, plan versions/feature matrix, coupons/campaigns, verified payment/exception/refund/statement reconcile, receipt/financial export, support and provider/cache/jobs/source/rights metrics, opt-in funnel and cost/operating reports; role-scoped edit price/plan, coupon creation, grant, reconcile, refund, finance, feature toggle, audit separately; preview safe bulk operations. No confusing internal jargon for merchant. No private payment data in logs/repo.
Acceptance: UI/API role matrices with no self-escalation, plan/coupon lifecycle, 200 synthetic reconciliation events and metrics exact, idempotent bulk/action confirmation/audit, support isolation, locale/theme mobile, no proof leakage.

### SF-015 — Commercial technical release gate [depends SF-007–014]
Trace SB-045–069, SB-074–077.
Verify/repair full real API/Angular/SQL fresh+upgrade, guest->account->coupon->hosted fake verified settlement->entitlement->search/extract/export->renew/top-up->refund/expiry, old MVP/invite intact, roles, stale/cache/rights/anti-bulk, UI AR/EN and themes. External actual gateway/institution/terms/tax/owner price/renewal/hosting approval separate; feature off until approved. Record exact evidence and continue eligible expansion.

## Level 5 — optional expansion, implemented gated

### SF-016 — Supplier self-service and publication [depends SF-005–006, SF-015]
Trace SB-011–012, SB-015–017, SB-042, SB-061–062, SB-078.
Implement: invited restricted supplier role, own sources/files/manual data, mapping/consent/rights/audience/AI/media/tier and withdrawal; draft vs permitted shared publication, automatic extraction and exceptions/owner permission approval; basic opt-in enquiry metrics, no unproven verification claims.
Acceptance: two suppliers isolated, multiple sources/different tiers/private files, draft/withdraw/revoke cache/index/new export, approval/audit; portal feature off blocks API/job.

### SF-017 — Optional supplier ratings and moderation [depends SF-005, SF-016]
NEW explicit postponed owner feature; trace SB-065.
Implement: default-OFF flag, configurable eligible authenticated reviewers (do not claim verified purchase without evidence), structured rating/comment, anti-spam/rate/duplicate, report/moderation/dispute/correction/supplier reply; hide/unhide with reason, scope and public aggregate/count/date basis, no fake reviews or private disclosure. No paid rating bias.
Acceptance: repeat abuse/false verification/blocked user/report/dispute/reply/visibility, arithmetic on eligible published values, hide supplier or feature blocks counts, API and alerts; role privacy and AR/EN.

### SF-018 — Saved-source/search change notifications [depends SF-002–004, SF-008, SF-013, SP-010]
Trace SB-031, SB-041, SB-054, SB-057, SB-067.
Implement: opt-in saved supplier/product/search updates, evidenced price/availability/new observation differences, due scoped active cache refresh, notify only authorized nonhidden sources/relevant results, bounded member/provider quotas, schedule/preferences and separate marketing consent. Unknown/partial not proof sold out/deleted.
Acceptance: unchanged no duplicate, out-of-order and unknown/failed update, stale timestamp, revoke/expired consent suppress at send/read, budget/rate and feature gate, fake in-app/email outbox dedupe.

### SF-019 — Partner, funnel and cohort growth [depends SF-012–015]
Trace SB-066–067, SB-081, SB-083.
Implement: opt-in leads, attribution and paid conversion/funnel, gated partner invite/code/dashboard and agreed eligible commission on settled refund-adjusted orders, manual payout review only, coupon/referral explicit interactions, cohorts and support/cost metrics; privacy-safe aggregates/no scraped profiles/spam.
Acceptance: referral duplicate/code/revoked partner/coupon/refund, exact commission and totals, opt-out/role scope, no auto payout/fake business evidence.

### SF-020 — Replaceable infrastructure, DB and independent seams [depends SF-015, SP-008, SP-010, SF-002, SF-013]
Trace SB-002–004, SB-035–039, SB-041, SB-043, SB-054, SB-079, SB-082.
Implement: verified concrete alternate or provider-neutral standard for private storage (local and compatible S3), mail SMTP + compatible alternative, DB/search SQL Server currently wired and verify optional PostgreSQL runtime/migrations before enabling (if unsupported require explicit owner disposition, no fake support); scoped credential config/cutover/rollback. Versioned independent API for offer/search/usage references, authorization, retention and version contract only; no external coupling/actual integration.
Acceptance: adapter swap integration/contract, scoped assets/keys/TTL, tested fresh+upgrade for every enabled DB engine, migration rollback safe, config disable and recovery, no cross-product access/real outbound; actual external account checks owner gate.

### SF-021 — Local extraction alternatives and cost/quality [depends SP-007–010, SF-015, SF-020]
Trace SB-029, SB-033, SB-035–039, SB-073, SB-080.
Implement: benchmark practical OCR/local multimodal against same diverse held-out synthetic/authorized dataset, actual hardware/license/resource and accuracy, versioned strict schema evidence, provider portability/order/fallback/caps, worker isolation. Prefer local if accuracy sufficient; no mandatory GPU or paid fallback, record measured infeasibility and tested fallback; no unproven claims.
Acceptance: reproducible quality/recall/runtime/memory/cost denominators and variants, local/remote fake contract and disabled provider, bounded concurrency, correct data and rights, Architecture broader auto-publication thresholds enforced if evidence insufficient restrict/hold.

## Level 6 — full closure and handoff

### SF-022 — Security, capacity, CI, migration and operational reliability [depends SF-015–021]
Trace SB-010, SB-033–034, SB-068–073.
Implement/repair: threat model and negative identity/IDOR/SSRF/CSRF/XSS/queue/cache/hub/asset/coupon/payment tests, dependency/license/secrets, production-style API/Angular/worker, TLS/health/config, consistent DB/assets/keys backup+restore, safe fresh/upgrade supported-engine migrations, CI and deployment runbook. Synthetic 10k offers, 200 accounts/20 concurrent active searches and financial/queue stress, measured p95/quota/cost, >=200 authorized/synthetic held-out groups for broader extraction gate with actual exact price/unit/tier/identity precision/recall from Architecture, no guesses. Fix or record blocker; owner approves noncritical performance exceptions only.
Acceptance: actual restore/run/migration/regression/CI revision and resource/latency/cost evidence, no cross-scope or double charge, all security/rights/retention gates and no known high/critical exposed defect.

### SF-023 — Complete functional, operational and visual acceptance [depends SF-001–022]
Trace SB-055–076.
Implement/fix: independent full E2E levels, MVP+flag disabled/enabled, guest registration->extract/import->directory/search/compare/photo zoom->selected dated PDF/DOCX/XLSX ZIP->coupon->hosted verified payment->entitlement/limits->renew/top-up/refund/expiry->support; supplier/ratings gated; all admin roles and revoke/hide/cache/provider/no unauthorized content; real API/Angular, fresh+upgrade DB and actual file checks, AR/EN RTL/LTR and System/Light/Dark on mobile/desktop, absolute dates and snapshots. Preserve earlier live-compatible APIs/data. Real payment/provider/permissions/hosting/feedback external approvals not faked.
Acceptance: all applicable engineering paths tested at exact revision, screenshots/sanitized artifacts, fix observed issues/retest, refusal/disabled/partial honest, no hidden defect in advertised scope; owner go-live separate.

### SF-024 — Individual legacy reconciliation and final handoff [depends SF-023]
Trace ALL SB-001..083 and SP-001..015/SF-001..024.
Implement: audit every SB ID vs original requirement/accepted amended scope, link precise commits/test evidence and independent closure, correct remaining omissions and reverify, owner-approved disposition for obsolete/conflicting requirements; do not count mapping as closure. Document actual pilot feedback if authorized/available or explicitly pending, maintenance/provider/rights/quality/pricing playbook, status ledger and exact revision, runbooks and feature/operational gates. Stop only when eligible engineering complete or remaining genuine external-only blockers explained; no auto-release.
Acceptance: 83-row task-by-task reconciliation, 39 milestone closure evidence/remaining blockers separately, independently verified functional runtime/regression/migrations, precise handoff and approved exceptions. No fake 83/83 claim.

## Active SF ledger
| ID | Level | State | Tested SHA / evidence / commit / remaining blocker |
|---|---:|---|---|
| SF-001 | 3 | NOT_STARTED | — |
| SF-002 | 3 | NOT_STARTED | — |
| SF-003 | 3 | NOT_STARTED | — |
| SF-004 | 3 | NOT_STARTED | — |
| SF-005 | 3 | NOT_STARTED | — |
| SF-006 | 3 | NOT_STARTED | — |
| SF-007 | 4 | NOT_STARTED | — |
| SF-008 | 4 | NOT_STARTED | — |
| SF-009 | 4 | NOT_STARTED | — |
| SF-010 | 4 | NOT_STARTED | — |
| SF-011 | 4 | NOT_STARTED | — |
| SF-012 | 4 | NOT_STARTED | — |
| SF-013 | 4 | NOT_STARTED | — |
| SF-014 | 4 | NOT_STARTED | — |
| SF-015 | 4 | NOT_STARTED | — |
| SF-016 | 5 | NOT_STARTED | — |
| SF-017 | 5 | NOT_STARTED | — |
| SF-018 | 5 | NOT_STARTED | — |
| SF-019 | 5 | NOT_STARTED | — |
| SF-020 | 5 | NOT_STARTED | — |
| SF-021 | 5 | NOT_STARTED | — |
| SF-022 | 6 | NOT_STARTED | — |
| SF-023 | 6 | NOT_STARTED | — |
| SF-024 | 6 | NOT_STARTED | — |

Milestones at planning baseline: SP 0/15, SF 0/24, combined 0/39. Original SB technical 0/83; independently verified 0. No feature commercially activated by these documents. Update SP/SF and legacy evidence without duplicate counts.
