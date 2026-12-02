# Local Diagnostics and Feedback

The app keeps a local, append-only diagnostics trail and collects user feedback so a
problem can be reported and analyzed later without a backend. Nothing is sent over the
network automatically.

## Where data lives

All diagnostics live under the application data folder, outside the finance SQLite
database, so `HardResetDatabase` never deletes them:

```
{AppDataDirectory}/diagnostics/
  logs/
    app-YYYYMMDD-001.jsonl   # structured log segments
    crash-*.json             # one file per fatal exception
  feedback/
    feedback.jsonl           # one feedback record per line
    attachments/<feedbackId>/
      context.json           # breadcrumbs, recent errors, preview
      logs.jsonl             # snapshot of recent logs
      screenshots/           # user-selected images (stored as-is)
        screenshot-1.png
  exports/
    diagnostics-*.zip        # generated export archives
```

`{AppDataDirectory}` is `FileSystem.AppDataDirectory` on MAUI. In `WebDebugger` it is
`%LOCALAPPDATA%/FinAiFeature/web` (Linux/macOS: the platform local application data
folder), so the web host uses the same layout under `diagnostics/`.

Every JSONL line is one self-contained JSON object with `schema: 1`. A feedback record
may contain a `screenshots` array with `fileName`, `contentType` and `sizeBytes` for each
stored image.

## Privacy modes

| Mode | Default | Amounts / MCC / bank | Passwords, tokens | Email, phones, cards, IBAN |
|------|---------|----------------------|-------------------|----------------------------|
| `diagnostic` | yes | kept | removed | removed |
| `strict` | no | removed | removed | removed |

Redaction happens **before** a record is serialized, so raw secrets never reach disk.
It applies to messages, event names, screens, exception messages, context dictionaries
and breadcrumbs. The same rules apply to exported files and to feedback text.

The mode is stored in `AppConfiguration.Diagnostics` and can be changed on the
`/diagnostics` page or in **Settings → Diagnostics and feedback**.

## What is logged

- Unhandled exceptions from MAUI, Android (`UnhandledExceptionRaiser`), Blazor
  (`AppErrorBoundary`), JavaScript (`JsErrorBridge`) and ASP.NET Core.
- `Microsoft.Extensions.Logging` messages at or above `MinimumFrameworkLevel`
  (warning by default), including EF Core.
- Explicit application events: SMS import, receipt/QR processing, email sync,
  XML/PDF import and export, database changes, item edits.
- Breadcrumbs (last 30 actions) and correlation scopes for multi-step operations.

Log rotation keeps 7 segments of 2 MB by default and deletes files older than 14 days.
Both values are configurable (`MaxLogFiles`, `RetentionDays`).

## Using the UI

- **Settings → Diagnostics and feedback** – enable/disable collection, choose the
  privacy mode, set file/retention limits, open the diagnostics page, submit feedback.
- **`/diagnostics`** – recent errors, recent logs, feedback list, settings, export,
  digest preview, copy-to-clipboard and clear.
- Each feedback entry can be shared as a separate ZIP with only its saved snapshot.
  The share action previews the included feedback and metadata first; screenshots
  are excluded by default and have a separate, explicit share action. Nothing is
  uploaded automatically.
- **Feedback dialog** – type (bug/idea/UX/other), rating, what happened, what was
  expected, optional contact, consent checkbox, an option to attach diagnostics and
  up to three screenshots.
- **App bar** – a feedback shortcut is available from the main layout.

### Screenshots

The feedback dialog can attach PNG, JPEG, WEBP or GIF images:

- MAUI uses the native image/file picker (`FilePickerFileType.Images`).
- WebDebugger opens the browser file dialog through `finAi.pickImages` in
  `diagnostics.js`.
- Default limits: 3 images, 5 MB per image and 12 MB total. Only image content with a
  valid file signature is accepted; the original file name is discarded and files are
  stored as `screenshot-1.*`, `screenshot-2.*`, ...
- Screenshots are **not** redacted. The UI shows a preview and warns the user to check
  for personal data before saving. The consent checkbox covers the images as well.

When a screenshot is attached without diagnostics, the record still gets an attachment
folder with `context.json` (screen, platform, privacy mode) and `screenshots/`.

## Exporting

- MAUI: **Export** on `/diagnostics` creates a ZIP and opens the system share sheet.
- WebDebugger: the same button navigates to `/api/diagnostics/export`, which streams
  the ZIP.
- The ZIP contains a `README.md`, all log segments, crash files, feedback, attachment
  folders and screenshot images. `manifest.json` includes a `screenshotFiles` count.

## Building an AI digest

The repository ships a small console tool that turns an export folder or ZIP into a
Markdown digest suitable for an LLM:

```bash
dotnet run --project Tools/DiagnosticsDigest -- path/to/export-folder --out digest.md
# or
dotnet run --project Tools/DiagnosticsDigest -- path/to/diagnostics-2026-11-30.zip --max-chars 60000
```

The digest groups errors by fingerprint, shows occurrence counts, representative
messages, top stack frames, the last breadcrumbs and user feedback. See
[AI_FEEDBACK_ANALYSIS.md](AI_FEEDBACK_ANALYSIS.md) for the recommended prompt and
workflow.

## Adding logging in code

Inject `IAppLogger` (or use the `DiagnosticsRuntime.Current` fallback in static code):

```csharp
public sealed class MyService
{
    private readonly IAppLogger? _logger;

    public MyService(IAppLogger? logger = null) => _logger = logger;

    public async Task RunAsync()
    {
        using var scope = _logger?.BeginCorrelation("my-op");
        _logger?.Breadcrumb("my-op.start");

        try
        {
            // ...
            _logger?.LogInfo("MyOp.Completed", "Operation finished",
                new Dictionary<string, object?> { ["items"] = 10 });
        }
        catch (Exception ex)
        {
            _logger?.LogError("MyOp.Failed", ex, "Operation failed");
            throw;
        }
    }
}
```

Guidelines:

- Use stable event names (`Area.Action`, e.g. `Email.SyncFailed`).
- Put variable data into `context`, not into the event name.
- Never log secrets or raw PII; the redactor is a safety net, not a license.
- Diagnostics calls must never throw and must not change application behavior.

## Configuration

`AppConfiguration.Diagnostics` (`DiagnosticsSettings`):

```json
{
  "Enabled": true,
  "PrivacyMode": "diagnostic",
  "MaxLogFiles": 7,
  "RetentionDays": 14
}
```

## Limitations

- No automatic upload; the user must export and share the ZIP manually.
- Logs are best-effort: a hard process kill can lose the last queued record.
- Redaction is pattern-based; unusual secret formats should still be avoided in logs.
- Screenshot images cannot be redacted automatically. They are stored as selected and
  must be reviewed by the user before an export is shared.
