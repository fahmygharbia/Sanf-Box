# Sanf Box — commercial engineering execution
Version 1.0 | 2026-12-16 | Baseline main: `59d1deb47be32b60b4e2d3fc9cfeefed18df0a38`

## Objective
Turn the existing experimental Egyptian wholesale catalogue tool into a standalone, maintainable, commercially usable product. Preserve the working .NET 10/C# and Angular stack; repair and extend it rather than restarting. Deliver a compliant shared supplier catalogue, private authorized catalogue conversion, administration, subscription entitlements, manual-payment reconciliation and future provider portability. **The entire backlog is the implementation scope**; release gates govern what can be exposed, not permission to abandon later tasks.

Read in this order:
1. [Product, commercial model and operating policy](PRODUCT.md).
2. [Baseline findings and evidence](BASELINE-AUDIT.md).
3. [Architecture and mandatory contracts](ARCHITECTURE.md).
4. [Dependency-ordered tasks](BACKLOG.md).
5. [Execution ledger](LEDGER.md).

## Execution instructions (handoff)
- Work on `execution/commercial-launch` from this branch's latest published revision. Do not touch main or unrelated repositories. Recheck HEAD and any existing instructions/checkpoints at each session.
- Implement the earliest eligible incomplete task, in order within each wave. Dependencies are hard; if blocked, document exact cause, evidence and next action, then continue on the next eligible task. No artificial 10-task batching.
- Before any code edits, establish build/test baseline and inspect current code (it may have changed since the review). Reuse existing working pieces. Verify current behavior before asserting known defects still exist.
- For each task: read its requirements, implement the complete path (domain/application/infrastructure/API/UI as relevant), test normal/negative/boundary cases, verify migrations and actual DB behavior if touched, run relevant regression tests, update ledger with task ID, test names/results, exact source/commit and residual limitations, commit and publish one logically complete task. If a test cannot run, mark blocked/partial and never claim PASS.
- Keep local, fake and contract tests deterministic; do not use unlicensed external content or live provider calls to produce fixtures. Never start paid usage, acquire data, send external messages, activate production payments, or deploy without owner's explicit operational approval. Test offline and in isolated disposable DB. Production secrets and sample supplier/customer data must never be committed.
- Stop only at genuine external dependency or an explicit owner stop; when eligible tasks remain, continue. Leave a recovery checkpoint before session end. Do not declare commercial readiness from build alone.
- If a task proves already satisfied, record exact tests and evidence rather than duplicate implementation. New findings get stable IDs after existing IDs; do not silently change the approved scope, remove acceptance criteria or set status to complete without evidence.
- Only release when all P0 release criteria and applicable owner/legal/provider gates pass. P1 tasks are required engineering deliverables but may remain feature-disabled pending operational approval, capacity and validated demand.
- On completion report total tasks, technical completions, independent verification, blockers, test results, last published commit, migration/deployment instructions and outstanding external gates. Do not pretend the source audit is runtime proof.

## Privacy of this planning branch
The repository was public when these documents were prepared. These documents deliberately contain no raw supplier lists, private files, personal payment details, actual contact data, secrets, private financial targets or other product codenames. Use synthetic or explicitly licensed sanitized fixtures. A private branch does not make a public repository private; owner must control repository visibility before storing sensitive implementation artifacts.