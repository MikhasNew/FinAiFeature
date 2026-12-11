# Regression test plan — upcoming fixes (wave 2) and infrastructure gaps

Status: PLAN (2026-12-12). Wave 1 (diagnostics/feedback P0/P1 from the code/UI/architecture/functional reviews) is being fixed by a subagent now; its added tests must be verified against §6 below when it returns. Wave 2 fixes (from the functional audits of SMS/email/QR, obligations/statistics, data layer, journeys) must NOT start until the corresponding red tests below exist and fail for the right reason.

Rules for all tests:
- Red first: test committed/present before the fix, failing on current code, green after.
- Synthetic or anonymized data only. No real personal data, cards, emails, SMS archives in the repo. (Note: embedded `ConfigBank.json:270` currently ships a real-looking personal email — remove as part of hygiene, see §7.)
- Deterministic: fixed dates/clocks, temp directories for DB/config files, no dependence on `Personal\ConfigBank.json` on the dev machine (current `ConfigurationManager` tests would touch the real file — see §1 blockers).
- Each fix lists: fixture/data needed → test cases (name-level) → level (Unit / Integration (real temp SQLite) / Component (bUnit) / Device-Manual).

---

## 1. Infrastructure blockers (prerequisites, do before wave-2 tests)

| # | Blocker | Why | Unblocking change |
|---|---|---|---|
| I1 | `DatesRepositorio` is static with hard-coded paths | Cannot unit-test AddDatas/dedup/delete/receipt-save/migration without touching real DB; current VM tests poke static lists via reflection | Instance seam: injectable path + instance methods, or a test-only subclass/factory with temp DB path. Minimal: path-override hook used by tests only. |
| I2 | `ConfigurationManager` reads/writes real `Personal\ConfigBank.json`, non-atomic | Corrupt-file and round-trip tests would clobber dev-machine config | Path-injectable ctor (temp dir) for tests; atomic write fix itself is W2-14. |
| I3 | No clock abstraction (`DateTime.Now` everywhere in reminders/stats/parsers) | Date-boundary and reminder tests flaky/impossible | `TimeProvider`/`IClock` seam in `ObligationService`, `AndroidObligationReminderService`, `StatisticsService`, parsers. |
| I4 | No component-test harness (bUnit absent) | Dialog/page journeys (create-dialog validation, delete rollback, Web false-success) untestable | Add bUnit to test project; render `FullScreenFinItemDialog`, `Counter`, `Obligations` with fake services. |
| I5 | No host-parity test possible (tests net8.0 reference Core+UI only; hosts are net9.0; registrations duplicated in `MauiProgram.cs`/`WebDebugger/Program.cs`) | DI drift (Obligations-in-Web crash) invisible | Extract shared `AddFinAiServices()` registration extension(s) into UI/Core (net8.0) used by both hosts; smoke test resolves every `@inject` type per host profile. Pragmatic interim: text-parsing test over both `Program.cs` files (fragile, temporary). |
| I6 | Concrete dependencies in ingestion (`EmailService` news IMAP client; `AndroidSmsReader` tied to ContentResolver; `QrCodeService` news `HttpClient`) | Email/SMS/QR logic untestable without network/device | Extract interfaces/minimal seams: IMAP session factory, SMS source (already `ISmsReader`), `HttpClient` injection/`IHttpClientFactory`. Tests use in-memory fakes. |
| I7 | No golden/corpus harness for parsers | SMS/email/QR template changes regress silently | `FinAiFeature.Tests/TestData/` corpus folders (§2) + data-driven `[Theory]` loaders. |

Suggested test-data layout (new):

```
FinAiFeature.Tests/TestData/
  Sms/          *.txt anonymized SMS bodies + expected parsed JSON (bank, date, sum, type, balance, karta)
  Email/        *.eml or MimeMessage builders + *.txt PDF-extracted text variants
  Qr/           *.json iKassa/BY payloads, FNS raw strings
  Money/        amount-string corpus (shared by all parsers)
  LegacyDb/     generator script + schema snapshots (NOT binary DBs committed if avoidable: generate via old model/EF migrations in test setup)
  Exports/      XML export samples (with receipts/obligations), single-feedback ZIP layout sample
  Configs/      ConfigBank variants: valid, truncated, missing nodes, legacy without Diagnostics
```

---

## 2. Wave-2 fixes → test data + cases

### W2-1 Email re-sync idempotency (Critical: duplicate expenses)
- Data: in-memory fake IMAP returning 2 messages (receipt matching an SMS txn, receipt without txn); processed-fingerprint store in temp dir.
- Cases: sync#1 creates/links once → sync#2 creates 0 new items; matched-receipt re-sync does not spawn duplicate; unmatched receipt re-sync does not duplicate; fingerprint survives simulated restart (new service instance, same temp store).
- Level: Integration (ReceiptProcessor + EmailService seams, I6).

### W2-2 Unified money parser (Critical: `1 500,50` → 1)
- Data: `TestData/Money/` corpus used by SMS sum/balance, `ReceiptParser` totals, `QrCodeService` string totals, `FnsQrParser` `s=`:
  `1 500,50` · `1 500,50` (NBSP) · `1 500,50` (narrow NBSP) · `1.500,00` · `150,50` · `150.50` · `12 500.00` · `0,99` · `1 234 567,89` · negative `-150,50` (refund policy TBD).
- Cases: each string → expected decimal; shipped bank regexes capture full amount (not truncated at space/comma); culture-independence: run theory under ru-RU and en-US (`[Theory]` with culture switch or invariant-only API).
- Level: Unit.

### W2-3 SMS missing/broken date (silently dropped)
- Data: `TestData/Sms/` messages per shipped bank (ASB/Mbank/Alfa/MTBANK) with: valid date; date pattern removed; unparseable date; `sms.Time` epoch supplied.
- Cases: no-date SMS → item created with date = sms.Time (or UNREACHABLE quarantine — decision needed, §5) and a surfaced/logged skip-count; never silently vanished. Date variants: 2-digit year, month names, `dd/MM` vs `MM/dd`.
- Level: Unit (parser) + Integration (processing service count reporting).

### W2-4 SMS sum failure / currency / labelled patterns / balance
- Data: SMS corpus: UAH/USD/EUR amounts; balance printed before sum; comma-decimal Alfa layout; labelled patterns `Karta:([0-9]{4})`, `Balance:([ 0-9.]+)` (group extraction); grouped balance `12 500.00`.
- Cases: unknown currency → quarantine (UNREACHABLE), NOT 0-sum item; config pattern miss → no first-amount fallback (logged); Karta/Balance take capture group (not whole match); balance uses shared money parser (W2-2).
- Level: Unit.

### W2-5 Sender normalization (live vs bulk)
- Data: sender variants: `Alfa-Bank` vs `alfa-bank`, leading/trailing spaces, `+375…` vs `375…`.
- Cases: same SMS processed identically via live-listener path and bulk path (parameterized over the 3 sites: `AbstractSmsReader`, `AndroidSmsReader`, `SmsTransactionParser`).
- Level: Unit (extracted single helper).

### W2-6 SMS init idempotency + dialog-dispose trap
- Data: fake `ISmsReader` counting subscriptions; bUnit host for `FullScreenFinItemDialog`.
- Cases: `InitializeAsync` ×3 → exactly 1 subscription, 1 initial scan; open+close item dialog → listening still active (no `VM.Dispose()` effect); `ProcessSmsDataAsync` restarts listening if stopped.
- Level: Unit (service) + Component (dialog).

### W2-7 SMS dedup (batch-internal, distinct same-minute)
- Data: temp SQLite via I1 seam; item batches: duplicate rows inside one scan; two genuine 100.00 purchases same minute on different cards; same pair at :00 vs :45.
- Cases: intra-batch duplicates collapse to 1; distinct purchases (different card/description) both kept or demoted to potential-duplicate queue (decision §5), never hard-dropped silently.
- Level: Integration.

### W2-8 Email HTML/PDF text extraction
- Data: `TestData/Email/`: HTML body with `<b>`, `&nbsp;`, `<br>`-separated fields; multipart with PDF whose extracted pages join lines.
- Cases: HTML stripped/entities decoded before regex; PDF pages joined with `\n`; body-truncated total (150) does not suppress correct PDF total (150.50) — higher-confidence/larger wins per decided rule.
- Level: Unit (extraction helpers) + Integration (EmailService with fake IMAP, I6).

### W2-9 Email batch resilience
- Data: fake IMAP: 3 good messages + 1 corrupt MIME + 1 corrupt PDF.
- Cases: good receipts still processed; per-message failures logged/reported in sync result (not generic success); Settings message reflects partial failure.
- Level: Integration.

### W2-10 Email scan window/watermark
- Data: fake IMAP with 25 matching messages arriving in 2 waves.
- Cases: wave2 sync after 25 arrivals imports oldest-first without loss; UIDVALIDITY change handled; no silent Take(20) cap.
- Level: Integration (may require extracting pagination logic first).

### W2-11 Receipt→transaction matching
- Data: candidate sets: same sum deposit vs purchase; BYN vs RUB same text sum; two purchases ±1h same sum; receipt with missing date/total.
- Cases: closest-in-time wins; currency mismatch never matches; deposit never receives expense receipt; dateless receipts quarantined, never year-0001 items; low-confidence matches require confirmation (decision §5) instead of auto-attach.
- Level: Unit (ReceiptProcessor with I1 seam).

### W2-12 QR errors, zero-total, retry preservation, pending kinds, FNS variants
- Data: `TestData/Qr/`: BY JSON payloads (string total `"1 500,50"`, missing Subject, ShopName present), iKassa URLs (query string, trailing slash), FNS strings: `t=20200810T1436&s=173,00&fn=…`, `t=yyyyMMddTHHmmss`, `fn/i/fp/n` present.
- Cases: network/HTTP500/no-config/parse/empty → distinct error kinds surfaced (no bare `null`); TotalSum==0 → NOT "successfully loaded"; retry preserves existing non-empty Description and Sum (ShopName fallback only fills empty); pending URL → retries via URL fetch; pending FNS → retries via fn mapping; pending hex → existing path; pending cleared only AFTER receipt persisted (with W2-16); FNS parser accepts no-seconds `t=` and comma `s=`.
- Level: Unit (parsers/service with fake HttpMessageHandler) + Integration (retry flow with temp repo).

### W2-13 Export completeness + import safety (Broken as backup)
- Data: temp DB seeded with: item+receipt+receipt items, debt obligation with installments/payments, in-session created item with attached receipt (cycle hazard), category fields; `TestData/Exports/` legacy XML with original Ids.
- Cases: export→wipe→import round-trip restores transactions AND receipts AND obligations (or, if product decision is warn-only, export explicitly warns and round-trip test asserts the documented subset — decision §5); in-session receipt graph does not throw (DTO, no back-refs); re-import own export into non-empty DB: Ids zeroed on import, no PK-collision batch failure, intra-file duplicates handled, partial results reported honestly (counts = imported/total, not parsed/parsed); overwriting longer existing file truncates correctly.
- Level: Integration (real temp SQLite + temp files).

### W2-14 Config atomicity + corruption fallback + ResetToDefault coherence
- Data: `TestData/Configs/`: valid, truncated mid-string, garbage, missing-Diagnostics legacy; temp-dir seam (I2).
- Cases: truncated primary → falls back to `.bak` → app config loads; both corrupt → embedded defaults; mid-write kill simulation (partial temp file) never corrupts primary (temp+replace); concurrent `Save()` from 2 threads/processes → no torn file, no lost update beyond last-writer-wins whole-object semantics (documented); `ResetToDefault()` → previously captured `AppConfiguration` references observe new values (same object identity or explicit refresh event with subscribers) — token-refresh-after-reset persists into the live object; `Lazy` exception poisoning gone (retry after fix loads).
- Level: Integration.

### W2-15 HardReset safety (busy ≠ malformed)
- Data: temp DB; hold an open SQLite connection (busy) vs actually corrupted file (garbage bytes); `PRAGMA integrity_check` outcomes.
- Cases: busy DB → reset dialog does NOT claim malformed; chosen reset renames files to `Cats.db.corrupt-<ts>` (recoverable) instead of `File.Delete`; `-journal` handled; integrity-ok DB never offered hard reset; clear-databases flow also clears/mentions debt obligations per decision (§5) with dialog text matching reality.
- Level: Integration.

### W2-16 Persistence atomicity + error propagation
- Data: temp DB with induced failures (locked DB / failing connection via I1 seam); parent+split-child update scenario; receipt replace scenario.
- Cases: `DeleteItem` DB failure → memory/UI rolled back, error surfaced (no phantom resurrection); `UpdateItemValue` split is one transaction (crash between parent/child impossible from API view); awaited child insert (no fire-and-forget); `SaveReceiptAsync` single transaction: failure keeps OLD receipt; `AddDatas` bool checked by PDF import (failure → honest toast/counts, W2-13 counts); ingestion callers check results (SMS/email/QR retry) instead of logging false success.
- Level: Integration.

### W2-17 Migration healing + first-touch obligations
- Data: legacy DBs generated per historical schema (I7 generator): pre-`UnreachableText` cols; `EnsureCreated`-created (tables, no history); receipts table without items/unique index; current schema. (Committing binary DBs is acceptable ONLY if generated from scripts in-repo and privacy-free.)
- Cases: app-start migration path (single entry point) succeeds from EACH legacy schema; missing columns added (not just history rows faked); already-existing tables/indexes tolerated; repeated migrate idempotent; `ObligationService` as first DB touch on fresh DB works (migrates or clear error); downgrade (EF9 DB opened by older build) — manual/device check documented.
- Level: Integration + Device-Manual (real upgrade install).

### W2-18 Statistics correctness
- Data: deterministic datasets (fixed dates relative to I3 clock): multi-month income/expense/refund rows; filter scenarios.
- Cases: empty filter result → ALL stat DTOs zeroed (regression for stale February numbers); previous-period uses SAME predicate as current (amount/global-search filters applied to both periods, only date window shifted); category % denominator = same-sign total (groceries 100% of expenses when salary present); mixed-sign group (expense + refund same merchant) grouped by (category, sign) deterministically; prediction: Feb with day-31 payday clamps to Feb 28/29 (no skipped month, sane DaysUntilIncome); balance source = unfiltered per-account latest (or explicitly labelled "as of <date>"); zero balance ≠ "no data"; dynamics bucket boundaries (month-end fractional seconds included); category grouping thresholds 21/60/730 days.
- Level: Unit (given dataset lists; existing StatisticsServiceTests style, but assert VALUES not NotNull).

### W2-19 Filter semantics
- Data: items with MCC codes/descriptions/tags in Title, amounts 1500.00, boundary dates 00:00:00 / 23:59:59.
- Cases: MCC-code filter applies (or API removed — decide §5; if kept: `SetMcc("5411")` filters and fires refresh); category filter matches drawer affordance (contains vs equals — decide §5) incl. partial text "прод"; all text filters trimmed; tag filter token-equality ("еда" does not match "победа" if token semantics chosen); global search finds UI-formatted amount "1500.00" and ISO date; date-range inclusive at both boundaries; amount boundary equality (>= min, <= max). Unskip+fix tag test in MainViewModelTests (fixture: title, not description).
- Level: Unit.

### W2-20 Auto-resolve duplicates safety (Critical)
- Data: pairs: distinct purchases same sum ≤5min (diff merchant/card), purchase+refund same sum, edited-by-user item vs its duplicate, true duplicates (same SMS re-import), severity RedOnly <1min pair.
- Cases: distinct pairs NOT auto-deleted; true duplicates grouped with correct keeper (user-edited preferred, receipt-loaded preference actually loaded); severity applied per pair distance (RedOnly deletes only <1min members); preview lists groups before confirm (component test Counter dialog); DB delete failure → reported, no false success count; undo/restore if soft-delete adopted (decide §5).
- Level: Unit (grouping) + Integration (delete path) + Component (preview/confirm).

### W2-21 Obligations lifecycle/linking/reminders
- Data: schedules (31st anchor, leap Feb, 600%×600mo overflow input, tiny principal, partial<interest payment, out-of-order installment payment); transactions near payment dates/amounts; clock-controlled due times (before/after 09:00, overdue).
- Cases: schedule sequences asserted per-month (not just final date); overflow rate → validation error, not exception; payment edit/delete/reversal incl. extra-principal recast undo; backdated payment via date picker; `DebtPayment` link to transaction (suggest-by-amount/date flow or explicit standalone label — decide §5) with divergence warning; default selected installment = earliest due; overdue installment gets catch-up reminder (immediate/next-9am), obligation created due-today 10:00 still reminds; permission/platform reminder status visible in UI; settled obligation archive/complete lifecycle.
- Level: Unit (calculator/service) + Component (page/dialog) + Device-Manual (real Android alarms, Doze).

### W2-22 Journeys: create dialog, startup, delete, settings, web parity
- Data: bUnit hosts (I4) with fake services; temp DB+config (I1/I2); permission-denied fake.
- Cases: FAB create opens EDITABLE dialog, Save blocked with inline error when Sum<=0 (no 0-sum OPLATA item); startup with SMS permission denied still loads existing DB items and shows recovery CTA; delete with DB failure rolls back UI + snackbar (no error-boundary blowup); settings single-save semantics with feedback + unsaved edits do not leak (clone-edit) — decide §5; Web: refresh/pull-to-refresh reports "SMS недоступен в web" instead of false success (count-based snackbar); Web file journeys either browser download/upload or labelled server-local debug mode; dark-mode persists across restarts/circuits; unknown route renders NotFound; Obligations page renders in Web profile (with W1 DI fix + I5 smoke test).
- Level: Component + Integration + Device-Manual (first-run on clean install, airplane mode journey set).

### W2-23 Host parity smoke test (enabler for W2-22 Web cases)
- Data: registration profiles from shared extension (I5).
- Cases: every `@inject` type in every page/dialog resolves under BOTH host profiles; placeholder/no-op services explicitly allow-listed with reason.
- Level: Unit (service-collection resolution).

---

## 3. Cross-cutting gaps (not tied to a single fix)

1. **No bUnit/component tests at all** — all Razor UX regressions (dialogs, drawer, pages) currently invisible to CI. (I4)
2. **No device/E2E harness** — Android-specific flows (live SMS listener, AdjustPan keyboard, reminders/Doze, file pickers, share sheet) have zero automated verification; maintain a short manual device checklist per release (clean install, upgrade install, airplane mode, permission deny, rotation, low-storage) until MAUI UI tests are feasible.
3. **Culture/format matrix missing** — money/dates run under device culture; tests must pin ru-RU/en-US (and ideally de-DE grouping) explicitly. DateParsingHelper ambiguity `dd/MM` vs `MM/dd` needs an explicit product rule + tests.
4. **No performance smoke tests** — 10k/50k-item datasets: list scroll/virtualize, filter apply, global search, stats recalc, duplicate scan timings; alert thresholds (e.g. stats < 2s at 50k) to catch O(n²) regressions.
5. **No concurrency tests** — parallel saves (config), parallel circuits (Web), SMS live+bulk races, double-tap submit/retry idempotency.
6. **No crash-injection habits** — kill-mid-write scenarios simulated at unit level (W2-14/16); real kill tests are device-manual.
7. **Backup/restore drill absent** — export→wipe→import on fresh install incl. obligations/receipts (realizes W2-13 on device).
8. **Upgrade/downgrade matrix absent** — one install per historical schema (W2-17) before any migration-touching release.
9. **Accessibility checks manual only** — icon-button labels, focus order in drawer/dialogs, touch targets ≥40px; consider a checklist in PR template rather than automation initially.
10. **Test hygiene debt**: `MainViewModelTestBase.CleanupRepository()` never called (static leak between tests); reflection-on-privates asserts; NotNull-only statistics asserts; tests must never read/write real `Personal\ConfigBank.json` (I2) — audit existing tests touching `ConfigurationManager`.

---

## 4. Wave-1 verification checklist (tests the running subagent was asked to add — verify on return)

- Screenshot-only feedback: no breadcrumbs/preview/recent-errors in stored context (DiagnosticsServiceTests).
- LogFatal: exactly one main-log record + one crash file per fatal (service-level, not store-level).
- Channel overflow: Enqueue beyond capacity → FlushAsync completes promptly (no timeout burn).
- Export: flush-before-copy (just-logged record present in ZIP); Diagnostic→Strict switch re-redacts legacy full export; manifest mode matches content.
- Redactor: quoted JSON secrets, cvv/pin/otp/jwt, lowercase IBAN, Amex 4-6-5, `bank` in Strict, invalid mode → Strict.
- MCC: canonical miss preserves counterpart; clear/null/empty don't resurrect history pairs; duplicate descriptions preserve existing code.
- FilterDrawer: parent re-render while open doesn't reset edits.
- FeedbackDialog: data-URL cached (no per-render base64); preview `contain`.
- Diagnostics page: attachment race (stale completion ignored); load-failure ≠ empty state.
- Pickers: oversized file doesn't discard valid ones; cancel vs error distinguished; JS size precheck.
- Digest: single-feedback ZIP layout readable (or explicit error); manifest privacy mode read.
- FeedbackStore: path containment; orphan cleanup on failed submit; corrupt line doesn't kill single export.
- Web: Obligations services registered; export endpoints loopback-only.
- ZIP: GUID-suffixed names; no double generation on Web; full-export confirm with screenshot count.

---

## 5. Product decisions (taken 2026-12-12, owner: agent at user's request)

1. **SMS without date (W2-3):** parse date if possible; else fall back to `sms.Time` when epoch > 0; else create UNREACHABLE item dated `DateTime.Now`. Never drop silently — log + surface skipped/quarantined count.
2. **SMS without recognized sum/currency (W2-4):** quarantine as UNREACHABLE (excluded from totals), never a 0-sum typed item. Currencies other than BYN/RUB also quarantine until a currency field exists (separate migration wave). Refunds: normalize `|Sum|` at ingestion, direction expressed by operation type only (no signed sums in statistics).
3. **Dedup (W2-7):** exact-key dedup (date+sum+card+sender) drops; fuzzy collisions (minute+sum) are KEPT and flagged as potential duplicates, never hard-dropped. Batch-internal duplicates checked against the accumulator too.
4. **Receipt matching (W2-11):** auto-attach only high-confidence (compatible currency, type OPLATA preferred, closest time wins, single clear candidate). Ambiguous/low-confidence → suggest to user, do not auto-attach.
5. **Export (W2-13):** full backup — include receipts/receipt-items and debt obligations via DTO graph (no back-references). Currency field on transactions: DEFERRED to its own migration wave (documented limitation until then, see decision 2).
6. **Filters (W2-19):** category = case-insensitive contains (matches drawer autocomplete); tag = case-insensitive token equality over Title chips; all text inputs trimmed.
7. **Auto-resolve duplicates (W2-20):** phase 1 = strict criteria (same type + normalized merchant/card) + group preview with per-group confirm + DB-verified deletes with reported failures. Soft-delete+undo deferred to its own migration wave.
8. **Obligations (W2-21):** implement nullable `TransactionId` FK linking + candidate suggestion (amount/date) in payment recording UI; payment edit/delete and backdating (date picker) IN scope.
9. **Settings (W2-22):** single Save button with feedback snackbar now; clone-edit deferred (pages binding the live config is a larger refactor, tracked as follow-up).
10. **Web host (W2-22):** explicitly label WebDebugger as server-local debug mode (visible notice); browser-native file journeys deferred.
11. **Money type (W2-18):** migrate `float` sums to `decimal` FIRST in wave 2 (own commit, before statistics fixes) so statistics tests assert exact values.
12. **Test data (all):** hybrid — anonymized REAL samples preferred (real bank SMS/email/QR layouts catch template drift that purely synthetic corpora miss), synthetic fills gaps. Owner decision (2026-12-12): real-derived corpora are stored LOCAL-ONLY outside the repo (`C:\Users\admin\FinAiTestData\`: sanitized SMS dump from device via adb — ASB.by/Mbank/BELARUSBANK/Alfa-Bank/BNB-BANK, 2103 messages; sanitized M-Belarusbank statement rows; paper-receipt transcription) and are NEVER committed. The repo's `FinAiFeature.Tests/TestData/` holds synthetic placeholders only. Anonymization before any future use: names → equivalents; card/account numbers → invented `****NNNN` keeping format; phones/emails/URLs removed; dates shifted by a fixed delta preserving intervals; amounts re-scaled where the value itself could identify.

    **Finding from real statement (feeds W2-13):** `PdfBankReportParser` returns 0 rows for a real M-Belarusbank statement PDF. Root cause verified by Tabula dump: 11-column tables ARE detected (~77 data rows), but the first header cell text is `Номеркарты` (embedded line break, no space) while `ConfigBank.json` `FirstColumnName` is `Номер карты` — exact string match fails. Parser also only ever uses `bankConfigurations[0]`. Fix direction: whitespace-normalized header comparison + template selection among configs; test: real statement (local corpus) → 77 items.

Additional: dark-mode choice persists across restarts (platform Preferences / localStorage) instead of always starting dark (W2-22).

---

## 6. Suggested sequencing

1. **I1–I7 seams/harnesses** (extract registration extension, path/clock seams, bUnit, fake IMAP/HTTP) — characterization tests for current behavior where behavior is intentionally preserved.
2. **P0 wave-2 red tests**: W2-2 (money), W2-1 (email idempotency), W2-13 (export round-trip), W2-14 (config corruption), W2-15 (HardReset busy), W2-18 (stats stale/prev-period), W2-20 (auto-resolve safety), W2-3/W2-4 (SMS corpus).
3. Implement fixes per cluster with tests green; each cluster = separate commit.
4. **P1**: W2-5…W2-12, W2-16, W2-17, W2-19, W2-21, W2-22, W2-23.
5. Device-manual checklist run (@installed build) before release: clean install, upgrade from previous release DB, airplane-mode journeys, permission deny paths, backup/restore drill.

Untested-risk summary carried over from audits: parsers corpus realism, ingestion idempotency/lifecycle, receipt matching, QR error taxonomy, migration from every historical schema, kill-mid-write, SQLITE_BUSY multi-process, backup/restore of DB+config (Android Auto Backup currently includes secrets — policy decision needed, out of test scope until decided).
