# Project Instructions

## Protect sensitive data

- Never print, copy, commit, or send credentials, OAuth secrets, API keys, access tokens, OTPs, or private-key material. Do not inspect secret-file contents unless the user explicitly requests a task that requires it; use the corresponding `*.template.json` files for examples.
- Treat SMS, bank statements, receipts, transaction descriptions, account/card identifiers, local SQLite databases, and device backups as private financial data. Use synthetic or redacted samples in tests, logs, screenshots, and bug reports.
- Do not send project files, device data, screenshots, logs, or diagnostics to external services unless the user explicitly asks and the data has been reviewed and appropriately redacted.
- Keep debugging output minimal and scoped to the app/process and error under investigation. Never log full SMS bodies, credentials, or transaction payloads.
- Do not commit generated screenshots, UI hierarchy dumps, `logcat` output, exported SMS, databases, APK signing keys, or device backups.
- Do not uninstall the app, clear its storage, or overwrite its local database during deployment without explaining the data-loss risk and obtaining explicit user approval.
- Preserve secret files as ignored local configuration. Commit only sanitized templates; check `git status` and staged file names before committing, without printing secret contents.

## Android deployment

Follow [docs/ANDROID_DEPLOYMENT.md](../docs/ANDROID_DEPLOYMENT.md) for build, install, device verification, and safe troubleshooting steps.
