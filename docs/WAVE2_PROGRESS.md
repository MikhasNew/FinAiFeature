# Wave 2 progress ledger

Baseline @0bb6ed7: 161 passed, 1 skipped (tag test), 162 total.

## Cluster A1 — float→decimal migration (§5.11, own commit)
- Status: DONE. Tests 161 passed / 1 skipped (same as baseline). Core+UI build.
- Note: EF snapshot updated float→decimal; historical migrations untouched (SQLite affinity + cluster D healing handles legacy REAL columns).
- Commit: 5f385d5.

## Cluster A2 — unified MoneyParser (W2-2)
- Status: DONE. Red: MoneyParserTests compile-fail (CS0103). Green: 189 passed / 1 skipped (+28).
- MoneyParser culture-independent; SMS/Receipt/PDF/FNS/QR parsers rewired; shipped ConfigBank Sum/Balance regexes made grouped-amount aware (plain `\d+` alternative kept).
