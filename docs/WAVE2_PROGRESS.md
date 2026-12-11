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

## Cluster A2 — unified MoneyParser (W2-2)
- Status: DONE. Red: MoneyParserTests compile-fail (CS0103). Green: 189 passed / 1 skipped (+28).
- MoneyParser culture-independent; SMS/Receipt/PDF/FNS/QR parsers rewired; shipped ConfigBank Sum/Balance regexes made grouped-amount aware (plain `\d+` alternative kept).
