# a115 tasks

Roles (operator, 2026-12-24): the manager (Fable) splits the work, writes and checks this change, and verifies the end result. Implementers (Opus) write code and tests. Each implementer has an adversarial reviewer of its own. After them one gstack review of the whole. Trivial changes need no review.

Code lives in the repository `axicultus-cloud` (branch `feat/billing`, worktree under `D:\claude-work\axicultus-cloud\`). This repository holds the change documents only.

## Phase 0. Baseline
Goal: the contract is written and the accounts service is green before billing touches it.
- [x] 0.1 Read the subscription side of the accounts service (`accounts.subscriptions`, `set_subscription`, `licence_expiry`, the church lock) and write proposal, design and spec.
- [x] 0.2 Baseline in the worktree: `cargo test` of the workspace passes before any change (39 tests in `services/accounts`).

## Phase 1. Money on request (one implementer, one reviewer)
Goal: an admin registers a card, starts, changes, cancels and resumes a subscription, and reads receipts; every charge goes through the provider interface.
Scope: `services/accounts` (`src/billing/`, `migrations/0002_billing.sql`, routes, `AppState`, `set_subscription`), `docs/billing-api.md`. No renewal job.
- [x] 1.1 Tests first: price table, period ends from the anchor (31st, leap year, year interval), proration, VAT split.
- [x] 1.2 `PaymentProvider` and the test provider; `PAYMENT_PROVIDER` read at start, the service refuses to start without it.
- [x] 1.3 Schema `billing`; one pending payment per church.
- [x] 1.4 Payment method: register, replace, delete.
- [x] 1.5 Start: claim, charge, settle (design.md section 4); declined, unknown, double request.
- [x] 1.6 Change (upgrade now with the prorated difference, the rest at the period end), cancel, resume.
- [x] 1.7 Receipts: list, one receipt, the number, the snapshot of names.
- [x] 1.8 Admin only; another church's payment is not found; a removed admin's waiting request is refused.
- [x] 1.9 `docs/billing-api.md`; proposals made on the way into `docs/decisions.md`.
DoD: all tests of the workspace pass; each rule taken out makes a test fail; no test waits on a sleep.
Constraints: no real provider, no refund, no mail, no web; the licence rules of the accounts service are not changed.

## Phase 2. Money by itself (one implementer, one reviewer)
Goal: the service renews a subscription at the period end, retries a declined charge, ends the subscription after the last retry, and settles a payment whose answer was lost.
Scope: `billing::run_due`, the loop in `main.rs`, `POST /v1/billing/subscription/retry`, the pending-payment reconcile.
- [x] 2.1 Tests first: renewal keeps the anchor day; the change noted for the period end is applied; the new period starts at the old end also after a late approval.
- [x] 2.2 Declined at the end, +1, +3 and +7 days; the fourth ends the subscription; `paid_until` does not move meanwhile.
- [x] 2.3 A payment with no answer: found paid, found declined, not found (failed after 10 minutes, charged again).
- [x] 2.4 Two jobs at once, and a job beside an admin's request: one charge.
- [x] 2.5 The loop in `main.rs` (one run a minute); a run that fails is logged and the next one still runs.
DoD and constraints as in phase 1.

## Phase 3. Review of the whole
- [x] 3.1 gstack review of the net change of the branch.
- [x] 3.2 Fixes, and a review of the fixes when they change a rule.

## Phase 4. Verification and hand-in
- [x] 4.1 The manager reads the net change and holds each requirement and scenario of the spec against a test.
- [x] 4.2 An Opus agent commits and pushes `axicultus-cloud`, archives this change into `openspec/specs/billing`, and ticks 1.3 in `openspec/changes/a090-cloud-service/tasks.md`.
  Done 2026-12-25: `axicultus-cloud` main 17d78d2 (merge of `feat/billing`).

## What was done (2026-12-24 to 2026-12-25)
Branch `feat/billing` of `axicultus-cloud`, head 4979ff7. Workspace tests: 196 passed, 0 failed (the manager ran them on the head).
- Phase 1 and phase 2: implemented, each with its adversarial review.
- Phase 2 had four fix rounds after its reviews. They added three requirements to the spec: a payment that was paid and gave no period is held for the operator; failed orders are asked for once more before a new charge; a request that waits 5 seconds for a locked church answers 503 `church_busy`.
- 3.1: the review of the net change said MERGE, with four LOW findings in documents and one SQL comment. 3.2: all four fixed (the operator's listing, the way without renewal made safe, a warning for a closed renewal, the migration comment). No review of this round: it changed no rule of the service.
- 4.1: each of the 30 scenarios of the spec has a test; the reviewers took out 51, 18 and 8 rules and the tests caught each.

Open for the owner (proposals, `docs/decisions.md` of `axicultus-cloud`):
- How long a late paid start or upgrade is given by itself: one day (`LATE_IS_GIVEN`).
- A failed renewal of a church that cancels and starts anew is not asked for again (proposal 30).
- The owner's list in `docs/decisions.md` (prices with VAT, a year for ten months, retry days, receipt numbers).
Not checked: a real payment provider, two processes of the service at once, load.
