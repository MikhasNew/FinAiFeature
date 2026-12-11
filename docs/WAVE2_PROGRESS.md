# Wave 2 progress ledger

Baseline @0bb6ed7: 161 passed, 1 skipped (tag test), 162 total.

## Cluster A1 — float→decimal migration (§5.11, own commit)
- Status: DONE. Tests 161 passed / 1 skipped (same as baseline). Core+UI build.
- Note: EF snapshot updated float→decimal; historical migrations untouched (SQLite affinity + cluster D healing handles legacy REAL columns).
