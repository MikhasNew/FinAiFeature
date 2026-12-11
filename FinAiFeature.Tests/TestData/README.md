# Test data corpora (synthetic only)

Sourcing policy (see docs/REGRESSION_TEST_PLAN.md decision §5.12): anonymized
REAL samples are preferred (real bank layouts catch template drift), synthetic
samples fill gaps. Current files are synthetic placeholders modelled on the
shipped bank templates in `EfcToXamarinAndroid/Configs/ConfigBank.json`.

Anonymization rules for real samples (mandatory, reviewed before commit):
- person/org names → equivalents of the same shape;
- card/account numbers → invented `****NNNN`, same format;
- phones, emails, URLs, tokens → removed or tokenized;
- dates → shifted by a fixed delta, intervals preserved;
- amounts → re-scaled/rounded if the value itself could identify, separators kept.
Raw samples are NEVER committed. No personal data in this folder, ever.

Owner decision (2026-12-12): real-derived corpora (device SMS dump, bank
statement, paper receipt) live LOCAL-ONLY outside the repo and are used to
derive expectations during test writing; only the synthetic placeholders in
this folder are committed.

Formats (consumed by future tests, see docs/REGRESSION_TEST_PLAN.md §2):

- `Money/amounts.tsv` — columns: `input<TAB>expectedDecimal` (invariant culture, `.` decimal).
- `Sms/sms-corpus.jsonl` — one JSON object per line:
  `{ "id", "bank", "sender", "smsTimeEpochMs", "text", "expected": { "date"|null, "sum"|null, "type", "balance"|0, "karta"|null } }`.
  `expected.sum == null` means the item must be quarantined as UNREACHABLE (decision §5.2).
  `expected.date == null` means date must fall back to `smsTimeEpochMs` (decision §5.1).
- `Email/payment-email.html` — synthetic HTML receipt body (tags/entities/line breaks).
- `Email/pdf-text.txt` — synthetic extracted PDF text (pages joined per current code path).
- `Qr/qr-corpus.jsonl` — one JSON object per line:
  `{ "id", "kind": "by-json"|"ikassa-url"|"fns"|"hex", "raw", "expected": { "totalSum"|null, "shopName"|null, "date"|null, "fn"|null, "fd"|null, "fp"|null } }`.
  For `by-json`, `raw` is a JSON string containing the API payload verbatim.
