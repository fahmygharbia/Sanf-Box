# Execution ledger — commercial launch

> **V3 update:** This is the original 83-task SB ledger; the 15 SP pilot milestones are in [PILOT-EXECUTION.md](PILOT-EXECUTION.md) and 24 SF follow-on milestones in [DELIVERY-LEVELS.md](DELIVERY-LEVELS.md). Track actual completion separately; planning does not close any task.

Baseline: 59d1deb47be32b60b4e2d3fc9cfeefed18df0a38. Snapshot: 2026-12-16. This is a planning commit, not implementation, testing or deployment. All 83 IDs start NOT_STARTED. Technically completed 0/83; independently verified 0/83; commercial launch externally unapproved. Existing functionality is not counted as closure until reviewed against task acceptance.

Status values: NOT_STARTED | IN_PROGRESS | PARTIAL | BLOCKED | TECH_COMPLETE | INDEPENDENT_PASS. For each change record tested SHA, task-specific test commands/results, relevant SQL migrations/engine evidence, artifact/screenshot refs sanitized, code commit link, residual limitations, next step. For live/owner checks track separately, never count as engineering closure. Do not overwrite historical evidence. No fake tests or manual counts based on code alone.

| ID | Phase | Priority | Task | State | Tested SHA / verification evidence / commit | External gate / blocker |
|---|---|---|---|---|---|---|
| SB-001 | A | P0 | Reproduce baseline and inventory | NOT_STARTED | — | — |
| SB-002 | A | P0 | Enforce module and dependency rules | NOT_STARTED | — | — |
| SB-003 | A | P0 | Selectable database runtime and migration safety | NOT_STARTED | — | — |
| SB-004 | A | P0 | Configuration and secrets hygiene | NOT_STARTED | — | — |
| SB-005 | A | P0 | Safe outbound network and upload boundaries | NOT_STARTED | — | — |
| SB-006 | A | P0 | Authentication and server roles | NOT_STARTED | — | — |
| SB-007 | A | P0 | Resource ownership and legacy endpoints | NOT_STARTED | — | — |
| SB-008 | A | P0 | Privacy, terms and auditable actions | NOT_STARTED | — | — |
| SB-009 | A | P0 | Feature and operational kill switches | NOT_STARTED | — | — |
| SB-010 | A | P0 | Security baseline release gate | NOT_STARTED | — | — |
| SB-011 | B | P0 | Supplier directory and lead qualification | NOT_STARTED | — | — |
| SB-012 | B | P0 | Permission grants and audience policy | NOT_STARTED | — | — |
| SB-013 | B | P0 | Canonical catalogue and field provenance | NOT_STARTED | — | — |
| SB-014 | B | P0 | Price tier and unit semantics | NOT_STARTED | — | — |
| SB-015 | B | P0 | Secure import intake, staging and mapping | NOT_STARTED | — | — |
| SB-016 | B | P0 | Spreadsheet import adapters | NOT_STARTED | — | — |
| SB-017 | B | P0 | Document and image input adapters | NOT_STARTED | — | — |
| SB-018 | B | P0 | Authorized structured web connectors | NOT_STARTED | — | — |
| SB-019 | B | P0 | Pagination, completeness and update signals | NOT_STARTED | — | — |
| SB-020 | B | P0 | Telegram source policy and supplied-content route | NOT_STARTED | — | — |
| SB-021 | C | P0 | Normalize source events and classification | NOT_STARTED | — | — |
| SB-022 | C | P0 | Evidence-aware grouping and image mapping | NOT_STARTED | — | — |
| SB-023 | C | P0 | Local OCR and image preparation | NOT_STARTED | — | — |
| SB-024 | C | P0 | Multi-product collage and variants | NOT_STARTED | — | — |
| SB-025 | C | P0 | Price extraction with evidence | NOT_STARTED | — | — |
| SB-026 | C | P0 | Vision structured contract and schema validation | NOT_STARTED | — | — |
| SB-027 | C | P0 | Hybrid group-level extraction pipeline | NOT_STARTED | — | — |
| SB-028 | C | P0 | Field review and manual correction workflow | NOT_STARTED | — | — |
| SB-029 | C | P0 | Local alternatives benchmark | NOT_STARTED | — | — |
| SB-030 | C | P0 | Deduplicate with scope and variant identity | NOT_STARTED | — | — |
| SB-031 | C | P0 | Price history, freshness and staleness | NOT_STARTED | — | — |
| SB-032 | C | P0 | Catalogue taxonomy and search-ready normalization | NOT_STARTED | — | — |
| SB-033 | C | P0 | Quality metrics and eligibility gates | NOT_STARTED | — | — |
| SB-034 | C | P0 | Regression suite for sample failure patterns | NOT_STARTED | — | — |
| SB-035 | D | P0 | Provider registry and capability routing | NOT_STARTED | — | — |
| SB-036 | D | P0 | Credentials, model catalogue and validation | NOT_STARTED | — | — |
| SB-037 | D | P0 | Provider quota, usage and cost controls | NOT_STARTED | — | — |
| SB-038 | D | P0 | Local and remote adapters contract tests | NOT_STARTED | — | — |
| SB-039 | D | P0 | Provider administration and operational controls | NOT_STARTED | — | — |
| SB-040 | D | P0 | Durable jobs, leasing and progress | NOT_STARTED | — | — |
| SB-041 | D | P0 | Revision-aware cache and asset storage | NOT_STARTED | — | — |
| SB-042 | D | P0 | Publish catalogue versions atomically | NOT_STARTED | — | — |
| SB-043 | D | P0 | Shared catalogue search and comparison API | NOT_STARTED | — | — |
| SB-044 | D | P0 | Export snapshots and usable XLSX/CSV | NOT_STARTED | — | — |
| SB-045 | E | P0 | Plans and versioned offers | NOT_STARTED | — | — |
| SB-046 | E | P0 | Subscription and entitlement lifecycle | NOT_STARTED | — | — |
| SB-047 | E | P0 | Persistent quotas and usage reservations | NOT_STARTED | — | — |
| SB-048 | E | P0 | Checkout and order state machine | NOT_STARTED | — | — |
| SB-049 | E | P0 | Payment port and approved manual destination | NOT_STARTED | — | — |
| SB-050 | E | P0 | Payment submission and evidence intake | NOT_STARTED | — | — |
| SB-051 | E | P0 | Reconciliation and exactly-once activation | NOT_STARTED | — | — |
| SB-052 | E | P0 | Refunds, disputes and reversals | NOT_STARTED | — | — |
| SB-053 | E | P0 | Financial ledger and financial operating reports | NOT_STARTED | — | — |
| SB-054 | E | P0 | Billing notifications and receipts | NOT_STARTED | — | — |
| SB-055 | F | P0 | Public landing, sample and consent | NOT_STARTED | — | — |
| SB-056 | F | P0 | Account onboarding and membership portal | NOT_STARTED | — | — |
| SB-057 | F | P0 | Subscriber catalogue search UI | NOT_STARTED | — | — |
| SB-058 | F | P0 | Subscriber export and private converter UI | NOT_STARTED | — | — |
| SB-059 | F | P0 | Purchase and renewal UI | NOT_STARTED | — | — |
| SB-060 | F | P0 | Admin navigation and operator permissions | NOT_STARTED | — | — |
| SB-061 | F | P0 | Admin lead and supplier operations | NOT_STARTED | — | — |
| SB-062 | F | P0 | Admin import, review and publication console | NOT_STARTED | — | — |
| SB-063 | F | P0 | Admin account, plan and entitlement console | NOT_STARTED | — | — |
| SB-064 | F | P0 | Admin payments and reconciliation console | NOT_STARTED | — | — |
| SB-065 | F | P0 | Feedback, support and data correction center | NOT_STARTED | — | — |
| SB-066 | F | P0 | Growth funnel and referral measurement | NOT_STARTED | — | — |
| SB-067 | F | P0 | Admin operational dashboard and batch controls | NOT_STARTED | — | — |
| SB-068 | F | P0 | Accessibility, localization and UX regression | NOT_STARTED | — | — |
| SB-069 | F | P0 | Publication and retention compliance walkthrough | NOT_STARTED | — | — |
| SB-070 | G | P0 | Deployment and configuration runbook | NOT_STARTED | — | — |
| SB-071 | G | P0 | Backup, restore and migrations acceptance | NOT_STARTED | — | — |
| SB-072 | G | P0 | CI, security, license and reproducibility | NOT_STARTED | — | — |
| SB-073 | G | P0 | Capacity, reliability and cost benchmark | NOT_STARTED | — | — |
| SB-074 | G | P0 | Full commercial acceptance suite | NOT_STARTED | — | — |
| SB-075 | G | P0 | Pilot operational checklist and evidence gate | NOT_STARTED | — | — |
| SB-076 | G | P0 | Final acceptance, handoff and safe release switch | NOT_STARTED | — | — |
| SB-077 | H | P1 | Hosted payment link and reconciliation adapter | NOT_STARTED | — | — |
| SB-078 | H | P1 | Supplier self-service onboarding | NOT_STARTED | — | — |
| SB-079 | H | P1 | Replaceable storage/search/mail alternatives | NOT_STARTED | — | — |
| SB-080 | H | P1 | Extended local vision tooling | NOT_STARTED | — | — |
| SB-081 | H | P1 | Partner self-service and cohort improvements | NOT_STARTED | — | — |
| SB-082 | H | P1 | Versioned independent integration seams | NOT_STARTED | — | — |
| SB-083 | H | P1 | Post-pilot review and release maintenance | NOT_STARTED | — | — |

## External release checklist (separate from technical progress)
- [ ] Owner controls repository visibility and production credentials; production identity/terms/privacy/support published.
- [ ] Supplier rights, approved scope, data retention and audience rules for actual pilot data; no restricted/unauthorized platform content.
- [ ] Actual quality benchmark (authorized) and advertised catalogue coverage accepted by owner; no fake counts.
- [ ] Payment destination and institution terms approved, lawful commercial registration/tax and invoicing requirements confirmed; real test only if authorized.
- [ ] Actual offer price, term, quota, refund and cost budget approved. Payment method live smoke, consent and activation verified; owner authorizes go-live.
- [ ] Deployment environment actual startup, TLS, migrations, backup/restore, security and smoke accepted; capacity assumptions reviewed.
- [ ] Marketing sample and partner permissions approved; no paid ad spend without explicit owner authorization.

Release state: BLOCKED pending technical work and owner/external gates. No credentials, original supplier files, personal payment or customer data here.
