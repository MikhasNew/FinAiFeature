# Wave 2 progress ledger

Baseline @0bb6ed7: 161 passed, 1 skipped (tag test), 162 total.

## Cluster A1 — float→decimal migration (§5.11, own commit)
- Status: DONE. Tests 161 passed / 1 skipped (same as baseline). Core+UI build.
- Note: EF snapshot updated float→decimal; historical migrations untouched (SQLite affinity + cluster D healing handles legacy REAL columns).
- Commit: 5f385d5.

## Cluster B — SMS pipeline (W2-3..W2-7)
- Status: DONE. Red: 14 failing incl. real corpus 1312/2073 items (761 silently dropped). Green: 211 passed / 1 skipped (+22).
- W2-3 date fallback (text → sms.Time epoch → UNREACHABLE dated Now, logged). W2-4 quarantine for unknown currency/no-sum, no first-amount fallback on configured-pattern miss, capture-group Karta/Balance, |Sum| normalization. W2-5 SmsSenderNormalizer single helper (parser/live/bulk/learn). W2-6 idempotent InitializeAsync, listening restart in ProcessSmsDataAsync, FullScreenFinItemDialog no longer disposes shared VM. W2-7 DeduplicateBatch (exact-key drop vs accumulator+DB, fuzzy kept+flagged).
- Seams: DatesRepositorio.DbPathOverride + ClearStaticDataForTests; LocalDataFactAttribute (FINAI_TESTDATA_LOCAL).
- Note: pre-existing currency theory pattern fixed (lookahead trailing-space quirk). Test parallelization disabled assembly-wide (static repo state).
- bUnit dialog test deferred to cluster G (service-level restart test covers trap recovery).
- Commit: e21a333 (cluster B). MAUI Debug build OK after B+C.

## Cluster C — Email + QR (W2-1, W2-8..W2-12, cert audit M15)
- Status: DONE. Green: 226 passed / 1 skipped (+15).
- W2-1/W2-10: ProcessedEmailStore fingerprints (UIDVALIDITY:UID), oldest-first selection, no Take(20). W2-8: EmailTextExtractor.StripHtml, PDF pages joined with \n, largest-total confidence rule. W2-9: per-message try/catch + LastFetchFailures partial reporting. W2-11: ReceiptMatcher (expense-only, closest-time, high-confidence-only auto-attach, ambiguous→NeedsReview, dateless→skip) + ReceiptProcessingResult. W2-12: QrFetchResult typed errors (Network/Http/Parse/Empty/ZeroTotal), HttpClient injection ctor, dialog zero-total not success, RetryReceiptMerger preservation, PendingQrClassifier dispatch (URL/FNS/hex), FnsQrParser no-seconds t= + fn/i/fp/n.
- ServerCertificateValidationCallback removed from both IMAP sites (M15).
- Note: DataItem still has no currency field (§5.5 deferred) — matcher cannot currency-check typed items; documented in ReceiptMatcher.
- Commit: 5dad7dd (cluster C).

## Cluster D — Data layer (W2-13..W2-17)
- Status: DONE. Green: 243 passed / 1 skipped (+17). MAUI Debug + WebDebugger build OK.
- W2-14: ConfigurationManager path ctor, atomic temp+File.Replace(+.bak), primary→.bak→embedded fallback chain, Lazy-poisoning removed (retrying lock), ResetToDefault preserves AppConfiguration identity. Shipped ConfigBank real-looking email replaced with placeholder.
- W2-15: DatabaseHealth.CheckIntegrity (integrity_check; busy≠malformed), HardReset renames to .corrupt-<ts> (incl -journal), clear-dialog claims malformed only when integrity_check=Malsformed.
- W2-16: DeleteItem bool+memory rollback, UpdateItemValue single-transaction (memory after commit), SaveReceiptAsync single-transaction bool, PDF import checks AddDatas, SMS ingestion checks results, honest counts. Optimistic delete UI rollback verified at service level (cluster G integration).
- W2-13: BackupService DTO export/import (items+receipts+obligations, no cycles), Ids zeroed+remapped, chunked inserts, legacy DataItem[] XML accepted, FileMode.Create truncation fix.
- W2-17: DatabaseMigrator single entry (column/index healing, per-effect history injection, HealsEnsureCreated), ObligationService first-touch migration, PDF header whitespace-normalization + template selection (real statement → 77 ops ✓).
- Busy-lock integration test replaced by classification unit test (SQLite locks are process-scoped; in-process second connection cannot block) — noted limitation.
- Commit: edbf387 (cluster D).

## Cluster E — Statistics/filters/duplicates (W2-18..W2-20)
- Status: DONE. Green: 259 passed / 0 skipped (+16; previously-skipped tag test now passes).
- W2-18: ClearStats resets ALL DTOs; prev-period via FilterService.ApplyFilters(ignoreDate) = same predicate; category % per-sign denominator + (category,sign) grouping; Feb-31 clamp both branches (SafeDate); balance from unfiltered pool + BalanceAsOf label; half-open dynamics buckets; TimeProvider seam in StatisticsService.
- W2-19: MCC filter implemented; category = contains (trimmed); tag = token equality; global search finds F2 amounts + ISO dates; all text inputs trimmed.
- W2-20: DuplicateResolver strict criteria (type+normalized merchant+card+sum, 5min, per-pair severity), keeper prefers user-edited, GetDuplicateGroupsPreview exposed (VM + Counter confirm shows counts), DeleteTransactionsAsync returns actually-deleted count with UI rollback, AutoResolve returns DB-verified count.

## Cluster A2 — unified MoneyParser (W2-2)
- Status: DONE. Red: MoneyParserTests compile-fail (CS0103). Green: 189 passed / 1 skipped (+28).
- MoneyParser culture-independent; SMS/Receipt/PDF/FNS/QR parsers rewired; shipped ConfigBank Sum/Balance regexes made grouped-amount aware (plain `\d+` alternative kept).

## Cluster F — Obligations (W2-21)
- Status: DONE. Green: 271 passed / 0 skipped (+12). MAUI Debug build OK.
- DebtPayment.TransactionId nullable FK (+ExtraPrincipal marker) with migration 20261212120000 (SQLite: column+index only, FK app-level for existing DBs); candidate suggestion SuggestTransactionsAsync (amount, ±3d, excludes linked) wired in Obligations UI.
- Payment edit/delete/backdate: UpdatePaymentAsync/DeletePaymentAsync reverse installment splits; extra-principal recast payments rejected for amount-edit/delete. Date picker in payment form + inline payment edit/delete.
- ObligationReminderCalculator extracted (Advance/Due/CatchUp incl. overdue + due-today-10:00); Android alarm service consumes plans.
- Schedule overflow → ArgumentException validation. Earliest-due default installment. Archive/Complete lifecycle (Complete requires zero outstanding); settled flexible due block hidden.
- Preceding commits: e21a333 (B), 5dad7dd (C), edbf387 (D), dc41dc7 (E), cd77812 (F).

## Cluster G — Journeys/UI (W2-22)
- Status: DONE. Green: 279 passed / 0 skipped (+8, incl. 2 real bUnit component tests — bUnit 2.15.2 restored successfully).
- Create dialog: editable-by-default for new items (Id=0), inline Sum>0 alert blocks save, service-level guard in ItemOperationsService (ArgumentException). bUnit verifies FinItemPage Editable rendering contract (MudDialog shell cannot render standalone in bUnit; dialog-level Submit path covered by service guard + code).
- Startup: DB loads even when SMS permission denied (test: seeded item visible + callback fired); SmsPermissionDenied state + retry CTA banner/button in Counter.
- Web: ISmsReader.SmsAvailable (WebSmsReader=false), ProcessSmsDataAsync reports "SMS недоступен в web" + count-based snackbars in MainLayout/Counter pull-refresh, server-local debug chip in appbar (VM.IsWebDebugHost).
- Dark mode persisted via localStorage (finai-darkmode) in MainLayout. NotFound route in both Routes.razor. Settings main Save() now shows success snackbar (single-save; clone-edit deferred per §5.9).
- Note: Moq<ISmsReader> defaults SmsAvailable=false (default-interface member) — existing permission test setups updated.
- Commit: c730f7b (cluster G). WebDebugger + MAUI Debug build OK.

## Cluster H — Host parity (W2-23)
- Status: DONE. Green: 281 passed / 0 skipped (+2).
- Shared FinAiServiceRegistration.AddFinAiSharedServices (Singleton|Scoped) in UI project; both MauiProgram.cs and WebDebugger/Program.cs refactored to it; platform reminder registered after shared NoOp in MAUI. Smoke test resolves every @inject type under both profiles (platform fakes + allow-list documented in test summary).
