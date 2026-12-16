# Sanf Box — pilot-first engineering execution
Version 2.0 | 2026-12-16 | Original main baseline: `59d1deb47be32b60b4e2d3fc9cfeefed18df0a38`

## Current owner-aligned scope
Preserve the existing extraction-first .NET/C# and Angular tool and database-backed cache. Deliver image-rich, dated Word/PDF/Excel supplier files (one consolidated plus individual) and a small controlled one-off file sale pilot before building full subscriptions. Source entry, supplier directory, automatic evidence-based extraction, configurable field freshness and bounded selected comparisons/exports are core. Do not replace this with a manually curated permanent product catalogue or make routine human review mandatory.

**Read [PILOT-EXECUTION.md](PILOT-EXECUTION.md) first. It is the authoritative v2 decision, mandatory pilot contract, ordered SP-001..SP-015 execution backlog and pilot ledger.** The original 83-task SB register remains recorded for later reconciliation; it is not the gate for the first sale. In case of contradiction v2 takes precedence on scope, ordering, automatic quality, caching, and primary electronic payment for the later commercial portal.

Recommended reading:
1. [Pilot-first plan and milestones](PILOT-EXECUTION.md).
2. [Source baseline findings](BASELINE-AUDIT.md) — recheck current code.
3. [Original architecture contracts](ARCHITECTURE.md) — apply security, integrity, portability and quality rules relevant to current scope, subject to v2 overrides.
4. [Original commercial model](PRODUCT.md), [83-task requirements register](BACKLOG.md) and [old SB ledger](LEDGER.md) — deferred expansion inputs; do not execute their former all-P0 release order or mark any SB closed on partial pilot evidence.

## Engineering handoff
- Work on `execution/commercial-launch` latest published revision. Do not touch main or unrelated repositories. Read AGENTS/repo instructions; recheck HEAD and existing progress on each session.
- Implement SP-001 first, then earliest eligible incomplete SP milestone by dependencies. Preserve existing working pieces; no rewrite. Where blocked, record exact evidence, blocker and safe next independent milestone.
- Before code, establish reproducible baseline build/test + actual API/Angular + SQL Server smoke. For each milestone implement complete scoped path and tests normal/negative/boundary; actual SQL migration/runtime verification if touched; relevant regression; record evidence and limitations in pilot ledger; commit and publish a logically complete milestone or narrower coherent checkpoints. Close only after all acceptance passes. Do not pretend build alone proves runtime; unavailable SQL/provider/live test is explicit partial/blocked.
- Use synthetic or explicitly authorized sanitized fixtures; no live platform requests, paid model use, publication, outreach, real payment/deployment or unsafe production data without owner approval. No production secrets/actual supplier/customer details in Git. External go-live checks separate from technical readiness.
- Keep provider adapters selectable, local first where reliable; no mandatory infrastructure rewrite; maintain Arabic RTL, current PDF/DOCX with pictures and source links. Pilot security/access/quality requirements cannot be deferred. Do not silently change scope or acceptance.
- When session ends, checkpoint. Continue eligible pilot work only when explicitly authorized to execute; stop at SP-015 handoff. Do not automatically start future-stage subscription, full directory search, ratings, gateway activation or other product integrations. Request owner approval for next phase and actual commercial activation after pilot evidence.
- Report SP milestones completed/partial/blocked, original SB closure counts separately, latest commit SHA, test results, runtime/migration/deploy steps, open blockers and owner gates. Current docs are planning only, not implementation authorization or closure evidence.

## Public repository safety
As the original planning noted, a private branch in a public repository is not private. Do not commit original supplier sheets, actual contact lists, customer/payment evidence, personal details, business secrets or private financial targets. Owner controls repository visibility before storing sensitive artifacts.
