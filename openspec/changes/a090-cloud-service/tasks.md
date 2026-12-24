# a090 tasks

Planning only. Nothing here is started; implementation happens in a new repository (design.md section 11, item 6).

## 0. Before building

- [ ] 0.1 Replace the cost estimates (design.md section 2) with measured token use from the a089 rehearsal: per task (weekly preparation, one score) input, cached input and output tokens, on the model used.
- [ ] 0.2 Legal checks by a professional (design.md section 10): score copyright, personal data (processing by a third party, transfer abroad), open-source obligations when MuseScore and homr are shipped.
- [ ] 0.3 Operator decisions still open (design.md section 11).
- [x] 0.4 Verify current versions of React, Next.js and the Rust crates against their documentation (the architect's knowledge ends June 2026). Done 2026-12-23: the versions are in `docs/decisions.md` of the repository `axicultus-cloud`.

## 1. Accounts, licences, devices, billing (enough to sell the 기본 tier)

- [x] 1.1 Accounts and licences service: church account, members and roles, device registration by hardware hash, signed licence, renewal with server time. Done 2026-12-23 in the repository `axicultus-cloud` (commit c7d6202): contract in `docs/accounts-api.md`; proposals that wait for the operator, deferred work and the record of ten review rounds in `docs/decisions.md`.
- [x] 1.2 Licence check in Axicultuss and Axicultus: at start only, never during a show; states valid, warning, expired, grace (show only), locked; time rules of design.md section 3. Done 2026-12-24 as change a114 (spec `openspec/specs/licence`). The check is built in but off: no server address and no production key are in the programs (`LicenceCheckOptions.BuiltIn` is null), so a PC behaves as before until both are set. Known gaps and the operator's open decisions: design.md of a114 in the archive.
- [x] 1.3 Billing through a payment provider: monthly and annual, extra PCs on 프로, receipts. (a115, axicultus-cloud main 17d78d2, 2026-12-25)
- [ ] 1.4 Web: public pages, sign-up and sign-in, console pages for devices and billing. Ask the operator which UI/UX skill to use before starting (design.md section 7).

## 2. Sync

- [ ] 2.1 Sync service: lists, versions, conflicts (design.md section 4).
- [ ] 2.2 Client outbox in both apps: local first, upload when connected.
- [ ] 2.3 Web: the service order pages (view, edit within the limits, history, conflicts).

## 3. Cloud model (the 표준 tier)

- [ ] 3.1 Model gateway service: authentication by licence, metering, allowance and credits.
- [ ] 3.2 Agent client in the program for churches without their own LLM; tools stay local (Axicultus.Mcp).
- [ ] 3.3 Web: AI usage page.

## 4. Scores (the 프로 tier)

- [ ] 4.1 Song counting: accepted songs only, redraws of the same song within the free count.
- [ ] 4.2 Pricing of extra songs fixed from 0.1.

## 5. Operator console and service status

- [ ] 5.1 Operator pages: churches, subscriptions, devices, usage and cost, discounts, notices, support.
- [ ] 5.2 Status page and notices.

## 6. Church community (operator, 2026-12-16; design.md section 12, proposals not yet accepted)

- [ ] 6.0 The six choices of design.md section 12 are decided (operator, 2026-12-16, table "운영자가 정한 것"). Left: the four items under "정하지 않은 것" and the personal-data review for member data.
- [ ] 6.1 Home page tool (templates) and boards on the web.
- [ ] 6.2 Community: member sign-up and approval, groups, calendar, notifications.
- [ ] 6.3 Mobile app (React Native), one app for all churches.
- [ ] 6.4 Daily devotional (QT): passage and text per day, reading plan, sharing in small groups, morning reminder; only after the Bible text licence is settled.
