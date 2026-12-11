# Development Log: Fixes & Decisions

This log tracks significant technical decisions, bug fixes, and "lessons learned" to prevent regression and help future agents understand the rationale behind the current implementation.

## 📝 How to update this log
When you complete a task that involves a non-obvious fix, a change in architecture, or a resolution to a recurring issue:
1.  Add a new entry at the **top** of the relevant section.
2.  Include the Date, the Problem, the Root Cause (if applicable), and the Solution/Decision.
3.  Reference specific files if necessary.

---

## 🛠 Bug Fixes & Regressions
*List of fixes for bugs that were difficult to diagnose or might recur.*

### [2026-11-29] - Keyboard-Safe Filters and MCC Dictionary Sync
- **Problem**: On Android, the soft keyboard covered filter controls and autocomplete results, while MCC code and description inputs could diverge or suggest only values already used by transactions.
- **Decision**: Make the filter drawer a full-width, internally scrollable sheet on phones with a fixed action footer. Use Android `AdjustPan` plus a Blazor focus handler that directly scrolls the active field to the top of the drawer, and constrain autocomplete height. Use the canonical MCC dictionary as the primary mapping source.
- **Fix**: Synchronize code/description in both directions, prefer configured dictionary entries over historical transaction values, and populate MCC suggestions from the dictionary.
- **Key gotcha**: A document-level focus listener with `visualViewport` did not reliably move fields in the MAUI WebView; invoke the scroll helper directly from the drawer's Blazor `focusin` event.
- **Keyboard spacer (updated)**: The `focusin` spacer in `pullToRefresh.js` applies only to text-like, editable inputs (not switches/checkboxes or readonly date pickers) and only when a soft keyboard is plausible (coarse pointer, or `visualViewport.height` already shrunk). The spacer height is recomputed from `visualViewport` on resize (`innerHeight - visualViewport.height`) while the field stays focused, instead of the previous fixed 55%-of-viewport guess at focus time.
- **Files**: `MauiWithMudBlazorUi/Platforms/Android/MainActivity.cs`, `EfcToXamarinAndroid.UI/Components/Pages/FilterDrawer.razor`, `EfcToXamarinAndroid.UI/Components/Pages/FinItemPage.razor`, `EfcToXamarinAndroid.UI/Services/ItemOperationsService.cs`

### [2026-11-23] - Global Search in Filter Drawer
- **Problem**: The filter drawer had free-text description search and incomplete guidance; the user wanted global search grouped with the other filters, not on the transaction list.
- **Decision**: Keep global search in `FilterService` so both the virtualized list and recalculated statistics use the same filter pipeline, but edit/apply it in the filter drawer together with other filters. Search descriptions, categories, tags, senders, receipt/error text, MCC, amount, and date while preserving selected operation tabs and other active filters.
- **Fix**: Add a global search field in the filter drawer, autocomplete suggestions for operation descriptions, bounded/sorted suggestions for categories and tags, and helper text for period and amount filters.
- **Key gotcha**: When the drawer opens, populate its search field from `ActiveGlobalSearch`; applying or clearing the drawer updates that query along with other filters.
- **Files**: `EfcToXamarinAndroid.UI/Services/FilterService.cs`, `EfcToXamarinAndroid.UI/Components/Pages/Counter.razor`, `EfcToXamarinAndroid.UI/Components/Pages/FilterDrawer.razor`, `FinAiFeature.Tests/FilterServiceTests.cs`

### [2026-11-22] - Mobile Forms and Dialog Import
- **Problem**: Long obligation, SMS-rule, receipt-rule, and QR-rule forms opened as constrained dialogs on phones. Receipt-rule import also passed parameters that did not match the dialog component, so its prompt and action label could be lost.
- **Decision**: Centralize form dialog sizing in `ResponsiveDialogOptions`: use full-screen presentation at CSS viewport widths up to 600px and retain bounded dialogs on wider screens. Apply the same behavior to path/file pickers and make QR parameter rows wrap on narrow screens.
- **Fix**: Add a dedicated multiline JSON import dialog with matching `Title`, `Message`, `Value`, and `ButtonText` parameters. Keep the existing path picker because it is also used by file services.
- **Key gotcha**: Both MAUI and WebDebugger hosts already load `pullToRefresh.js`; keep viewport helpers there (rather than adding another script include) so both hosts use the same sizing decision.
- **Files**: `EfcToXamarinAndroid.UI/Services/ResponsiveDialogOptions.cs`, `EfcToXamarinAndroid.UI/wwwroot/js/pullToRefresh.js`, `EfcToXamarinAndroid.UI/Components/Dialogs/JsonImportDialog.razor`, `EfcToXamarinAndroid.UI/Components/Pages/Obligations.razor`, `EfcToXamarinAndroid.UI/Components/Pages/SmsRules.razor`, `EfcToXamarinAndroid.UI/Components/Pages/ReceiptRules.razor`

### [2026-11-22] - Debt Obligations and Pull-to-Refresh
- **Problem**: The transaction page used an unresolved `MudPullToRefresh` tag (`RZ10012`), so the gesture did not refresh transaction sources. Debt tracking also needed to keep personal debts, loans, and installment plans out of ordinary income/expense totals.
- **Decision**: Store obligations, installment schedules, and payment allocations in separate EF tables. Keep currencies independent; estimate monthly interest as nominal annual rate divided by 12; allocate regular payments to interest before principal; and recast remaining installments after early principal payments without shortening the agreed term. Flexible personal debts do not receive an automatic schedule.
- **Reminders**: Schedule Android notifications three days before and on the next unpaid due date, advance to later installments after each alarm, restore alarms after reboot/package replacement, and use generic notification text without names or amounts to avoid exposing financial details on the lock screen. Android 13+ notification permission is requested when upcoming payments exist. `SetAndAllowWhileIdle` avoids exact-alarm access, so Android battery management may delay delivery.
- **Pull-to-refresh**: Replace the unknown MudBlazor tag with a touch gesture that activates only when the transaction list is at its top; keep the carousel swipe area separate and route refresh through `ProcessSmsDataAsync()` so SMS sources are actually read.
- **Obligations UI**: Keep the registry visually compact like the transaction list; open a dedicated dialog for add/edit and expand a row only for payment entry and the installment schedule. Once any payment is recorded, prevent edits to schedule-defining terms so payment history and balances cannot be silently rewritten.
- **Key gotchas**: Apply the new SQLite migration through the existing `DataItemContext` migration path; do not treat principal repayment as an ordinary expense; do not sum balances across currencies; and retain fully paid schedule rows/payment history when recalculating future installments.
- **Files**: `EfcToXamarinAndroid/Models/ObligationScheduleCalculator.cs`, `EfcToXamarinAndroid.UI/Services/ObligationService.cs`, `EfcToXamarinAndroid.UI/Components/Pages/Obligations.razor`, `EfcToXamarinAndroid.UI/Components/Pages/Counter.razor`, `MauiWithMudBlazorUi/Platforms/Android/Services/AndroidObligationReminderService.cs`

### [2026-11-22] - SMS Service Received Null Bank Configuration
- **Problem**: Existing Belarusbank SMS did not import on first app launch.
- **Root Cause**: `MainViewModel` constructed `SmsProcessingService` and `ImportExportService` with `_appConfiguration` before assigning the configuration loaded by `ConfigurationManager`. The null configuration caused SMS initialization to skip its initial scan and receiver registration.
- **Fix**: Load and validate `BankConfigurationFromJson` before constructing dependent services, and add a regression test that verifies the SMS service receives the loaded configuration. Startup failures remain visible through the existing UI error notification.
- **Files**: `EfcToXamarinAndroid.UI/ViewModels/MainViewModel.cs`, `EfcToXamarinAndroid.UI/Services/SmsProcessingService.cs`, `FinAiFeature.Tests/MainViewModelTests.cs`

### [2026-11-21] - SMS Not Parsed Automatically on Phone
- **Problem**: Historical SMS were not parsed automatically after installing the app, and pull-to-refresh only reloaded existing database/cache data.
- **Root Cause**:
  1. `CheckPermissionsAsync()` returned the permission status captured before requesting it, so denied-at-check statuses could block SMS processing even after the user granted access.
  2. SMS refresh used only `LoadFinanceItemsAsync()` and did not call the SMS reader.
  3. Incoming-SMS handling saved parsed transactions but did not refresh the UI callback.
- **Fix**:
  1. Re-check permission results returned by request calls and base SMS processing on the SMS permission only.
  2. Added a shared `ProcessSmsDataAsync()` refresh path that reads SMS, saves new transactions, reloads database state, and refreshes the UI.
  3. Bound the app-bar refresh button and `MudPullToRefresh` to source refresh.
  4. Made Android SMS address matching case-insensitive.
- **Key gotcha**: `DatesRepositorio.AddDatas()` filters duplicates and updates static in-memory lists; UI refresh must run after the add operation.
- **Files**: `EfcToXamarinAndroid.UI/Services/SmsProcessingService.cs`, `EfcToXamarinAndroid.UI/Components/Pages/Counter.razor`, `EfcToXamarinAndroid.UI/Components/Layout/MainLayout.razor`, `MauiWithMudBlazorUi/Platforms/Android/Services/AndroidSmsReader.cs`

### [2026-11-22] - Alfa-Bank Startup SMS Dialog
- **Problem**: Phone showed `Ошибка при запуске: Parsed operation type is null or empty. SmsNumber=Alfa-Bank`.
- **Root Cause**:
  1. The deployed APK was stale and contained the previous startup behavior.
  2. Historical SMS could contain an operation type not matched by the configured Alfa-Bank regex.
- **Fix**:
  1. SMS parsing now converts unknown operation types to `UNREACHABLE` instead of skipping or throwing.
  2. One malformed SMS is caught independently and does not interrupt startup.
  3. Startup exceptions no longer use a blocking alert dialog.
  4. Android release is built and deployed from a fresh ARM64 package.
- **Verification**: Fresh installed UI dump shows the main app content and no `Сообщение`/`Ошибка при запуске` dialog.

### [2026-03-31] - SQLite Database Corruption (Error 11: Malformed Disk Image)
- **Problem**: Database operations fail with `DbUpdateException` / `SqliteException (11): malformed disk image`. Hard reset UI dialog never appeared.
- **Cause (Root)**: `DeleteAllItems()` had a broad `catch (Exception) { return false; }` that silently swallowed the `SqliteException`. The `ClearDatabaseAsync` caller only saw `success=false` and never reached the `HardReset` dialog. Additionally, `File.Delete()` would also fail because SQLite's connection pool keeps file handles alive even after `Dispose()`.
- **Fix**:
  1. Removed the `try/catch` from `DeleteAllItems()` — now propagates `SqliteException` to callers.
  2. Broadened the catch in `ClearDatabaseAsync` to handle `SqliteException`, `DbUpdateException`, and `ex.InnerException is SqliteException`.
  3. Added `SqliteConnection.ClearAllPools()` in `HardResetDatabase()` before `File.Delete()` to release OS-level file locks.
  4. `HardResetDatabase()` now also deletes `.db-wal` and `.db-shm` auxiliary WAL files.
- **Key gotcha**: Never use broad `catch (Exception) { return false; }` in repository methods that are expected to surface errors to the UI layer.
- **Files**: `EfcToXamarinAndroid/Repository/DatesRepositorio.cs`, `EfcToXamarinAndroid.UI/ViewModels/MainViewModel.cs`


### [2026-03-31] - New Items Not Highlighted After Import (SMS / PDF / XML)
- **Problem**: After import, newly added transactions were not highlighted (green pulse effect absent).
- **Cause (Root)**:
  1. **Wrong Component**: `Counter.razor` uses `MyTItem.razor` for the list, but initial fixes were made in `MyItem.razor` (which is not used on the main screen). `MyTItem` had no highlighting logic.
  2. **ShouldRender Blocking**: `MyTItem.razor` uses a custom `ShouldRender()` optimization that didn't track `IsNewDataItem`, preventing visual updates even after the flag was set.
  3. **RefreshData Missing**: Some import paths (SMS/PDF) didn't call `RefreshData()`, leaving `VM.AllItems` stale.
- **Fix**:
  1. Implemented `IsNewItem` logic and `.new-transaction-item` / `.new-item-indicator` styles in `MyTItem.razor` and `MyTItem.razor.css`.
  2. Updated `MyTItem.ShouldRender()` to track `IsNewDataItem`.
  3. Added `RefreshData()` to all import methods in `MainViewModel`.
- **Key gotcha**: Always check which component is actually being used in the `ItemsProvider` before fixing UI logic.
- **Files**: `EfcToXamarinAndroid.UI/Components/Pages/MyTItem.razor`, `EfcToXamarinAndroid.UI/Components/Pages/MyTItem.razor.css`, `EfcToXamarinAndroid.UI/ViewModels/MainViewModel.cs`

### [2026-03-31] - Blazor Component Custom CSS Binding
- **Problem**: The `IsNewDataItem` visualization was not showing in the UI because custom CSS classes (`new-transaction-item`) were ignored by the `<MudPaper>` component.
- **Cause**: The standard HTML attribute `class` was used instead of the MudBlazor specific `Class` parameter.
- **Fix**: Replaced `class="..."` with `Class="..."` inside `<MudPaper>`. Always use the capitalized `Class` parameter for MudBlazor components.
- **Files**: `EfcToXamarinAndroid.UI/Components/Pages/MyItem.razor`

### [2026-04-03] - Parser Refactoring & Separation of Concerns
- **Problem**: `Parser.cs` was a monolithic class handling multiple responsibilities (SMS, PDF extraction). Also, `TryParseAnyDate` was duplicated in multiple files.
- **Root Cause**: Poor SRP (Single Responsibility Principle) in the initial architecture.
- **Solution**:
  1. Created `IParserStrategy<T>` interface.
  2. Implemented `SmsTransactionParser` and `PdfBankReportParser` as separate classes.
  3. Extracted shared date logic to `DateParsingHelper`.
  4. Updated `DataService` to use new strategy-based parsers.
  5. Moved unused legacy files to `cleanup_list.md` for deferred deletion.
- **Key gotcha**: `PdfPig` and `Tabula` are required for `PdfBankReportParser`. The original `Parser` code always used the first bank configuration for PDF Parsing; this behavior was preserved in `PdfBankReportParser`.
- **Files**: `EfcToXamarinAndroid/Parsers/SmsTransactionParser.cs`, `EfcToXamarinAndroid/Parsers/PdfBankReportParser.cs`, `EfcToXamarinAndroid/Parsers/DateParsingHelper.cs`, `EfcToXamarinAndroid/Services/DataService.cs`


---

## 🏛 Architectural Decisions
*Rationale for why certain patterns or libraries are used.*

### [2026-11-30] - Local Diagnostics, Feedback Collection and AI Digest
- **Context**: Crashes and user complaints were hard to reproduce because logs were scattered across `Console.WriteLine`, debugger output and platform handlers, and there was no way to export a useful report.
- **Decision**: Add an append-only JSONL diagnostics subsystem that is independent of SQLite and survives `HardResetDatabase`:
  - Storage lives in `{AppData}/diagnostics/{logs,feedback,exports}` via `IAppStoragePaths`, so Core stays MAUI-free.
  - `DiagnosticsService` implements `IAppLogger` and is the single facade for structured logs, breadcrumbs, correlation scopes, feedback, export and digest generation.
  - `DiagnosticsLoggerProvider` bridges `Microsoft.Extensions.Logging` (EF Core, ASP.NET, MAUI) into the same JSONL stream.
  - Rotation keeps 7 files x 2 MB by default (configurable), retention is 14 days.
  - Two privacy profiles: `Diagnostic` (default; keeps amounts, MCC and bank data) and `Strict` (also removes financial fields). Credentials, tokens, email, phones, cards and IBANs are always removed.
  - User feedback is stored as a self-contained record; optional attachments contain breadcrumbs, recent errors and recent logs.
  - Export produces a ZIP with `README.md`, logs, feedback and attachments; MAUI uses the share sheet, WebDebugger exposes `/api/diagnostics/export`.
  - AI analysis stays external: `Tools/DiagnosticsDigest` and `docs/AI_FEEDBACK_ANALYSIS.md` turn an export into a Markdown digest and a ready prompt.
- **Rationale**: Keeping diagnostics outside the finance database means a corrupt DB can still be reported. Append-only JSONL is crash-friendly and easy to inspect with `jq`. Redaction happens before serialization so raw secrets never reach disk.
- **Key gotcha**: `FlushAsync` must wait for the writer lock, not only for the channel to empty; otherwise a record can be dequeued but not yet written when the app suspends.
- **Files**: `EfcToXamarinAndroid/Diagnostics/*`, `MauiWithMudBlazorUi/MauiProgram.cs`, `WebDebugger/Program.cs`, `EfcToXamarinAndroid.UI/Components/Pages/Diagnostics.razor`, `Tools/DiagnosticsDigest/*`, `docs/DIAGNOSTICS.md`, `docs/AI_FEEDBACK_ANALYSIS.md`

### [2026-04-11] - MainViewModel Decomposition into 6 Services
- **Context**: `MainViewModel.cs` had grown to **1568 lines**, violating SRP and making testing nearly impossible. It mixed filtering, statistics calculation, data management, import/export, SMS processing, and item CRUD operations.
- **Decision**: Extracted 6 specialized services from MainViewModel:
  1. **FilterService** (~180 lines) — Date range, amount, description, MCC, tag, and duplicate filters.
  2. **StatisticsService** (~480 lines) — All statistical calculations: flow, dynamics, categories, predictions, daily budgets.
  3. **DataManagementService** (~200 lines) — Loading, deleting, duplicate resolution, virtualization cache.
  4. **ImportExportService** (~170 lines) — XML/PDF import-export, database clearing with corruption handling.
  5. **SmsProcessingService** (~130 lines) — SMS listening, permission checks, initialization.
  6. **ItemOperationsService** (~200 lines) — Item CRUD, receipt retry, MCC code lookups, tag retrieval.
- **Rationale**: Each service has a single responsibility and can be unit-tested in isolation. MainViewModel now acts as a thin orchestration layer (~408 lines, **-74%** reduction), delegating all business logic to services.
- **Architecture**:
  ```
  MainViewModel (orchestrator, ~408 lines)
      ├── IFilterService
      ├── IStatisticsService
      ├── IDataManagementService
      ├── IImportExportService
      ├── ISmsProcessingService
      └── IItemOperationsService
  ```
- **Testing**: Created 46 new unit tests (total: 52, 51 passing, 1 skipped). Tests cover FilterService, StatisticsService, and all MainViewModel public APIs via Moq + FluentAssertions.
- **Key gotcha**: `DatesRepositorio` is a static class that holds global state. Services interact with it directly rather than through DI. This is a legacy constraint that should be addressed in a future migration to proper EF Core DI patterns.

### [2026-04-11] - Final Cleanup & Optimization of MainViewModel
- **Context**: After the initial service extraction, MainViewModel was at ~408 lines. Several improvements were still needed to make it a truly thin orchestrator.
- **Changes**:
  1. **Extracted `ApplyDefaultPeriod`** into `StatisticsService` — moved ~50 lines of period calculation logic (Auto/Week/Month/HalfYear/Year) into the service that already handles time-based statistics.
  2. **Removed unused direct dependencies** — `_smsReader`, `_fileService`, `_dataService`, `_permissionService`, `_qrCodeService` fields removed from MainViewModel (they're already encapsulated in services).
  3. **Cleaned unused imports** — removed `EfcToXamarinAndroid.MigrationsHelper.Migrations`, `PermissionStatus` alias, and blank lines.
  4. **Removed `StatisticsByOperationType`** — unused property that was never referenced in any UI component.
  5. **Added `SubscribeToSmsReceived`** to `ISmsProcessingService` — eliminated direct `_smsReader.SmsReceived` access from ViewModel, completing the encapsulation boundary.
- **Result**: MainViewModel reduced from ~408 to **~335 lines** (**-79%** from original 1568 lines).
- **Final Architecture**:
  ```
  MainViewModel (~335 lines, pure orchestrator)
      ├── IFilterService           (FilterService ~180 lines)
      ├── IStatisticsService       (StatisticsService ~480 lines) + ApplyDefaultPeriod
      ├── IDataManagementService   (DataManagementService ~200 lines)
      ├── IImportExportService     (ImportExportService ~170 lines)
      ├── ISmsProcessingService    (SmsProcessingService ~130 lines) + SubscribeToSmsReceived
      └── IItemOperationsService   (ItemOperationsService ~200 lines)
  ```
- **Testing**: All 52 tests pass (51 passed, 1 skipped). No regressions introduced.
- **Files**: `EfcToXamarinAndroid.UI/ViewModels/MainViewModel.cs`, `EfcToXamarinAndroid.UI/Services/StatisticsService.cs`, `EfcToXamarinAndroid.UI/Services/Interfaces/ISmsProcessingService.cs`, `EfcToXamarinAndroid.UI/Services/SmsProcessingService.cs`

### [2026-04-10] - UI-Driven Duplicate Resolution (AutoResolveDuplicatesAsync)
- **Context**: Resolving duplicates was previously manual or implicitly missing an automatic batch processor. The user needed a way to resolve multiple found duplicates simultaneously based on their confidence score (diff in minutes).
- **Decision**: Added `AutoResolveDuplicatesAsync(DuplicateSeverity severity)` to `MainViewModel`. It re-applies a sliding-window algorithm (matching by sum/oldsum within 5 minutes) to group duplicated items. Then it selects exactly ONE item per group to keep, prioritizing items with Receipts or parsed PendingQrCodes, followed by MCC description, then earliest date.
- **Rationale**: Re-applying the sliding window during resolution instead of saving complex "Group IDs" in the database keeps the database schema clean and avoids migration overhead. The `DuplicateSeverity` enum allows users to trust the algorithm automatically only on the highest confidence matches.

### [2026-12-01] - Screenshot Attachments for Feedback
- **Context**: Text feedback and logs often miss visual layout defects, so users need to attach screenshots to a report.
- **Decision**:
  1. Added `IScreenshotPicker` per host: native `FilePicker` on MAUI, hidden browser `<input type="file">` via `finAi.pickImages` on WebDebugger.
  2. Screenshots are validated in Core (PNG/JPEG/WEBP/GIF signature, 3 images, 5 MB each, 12 MB total by default) and stored in `feedback/attachments/<id>/screenshots/`.
  3. The feedback dialog shows previews, allows removal and warns that images are not redacted.
  4. The ZIP export and digest include screenshot files/counts; the digest never embeds binary data.
- **Rationale**: Keeps diagnostics storage append-only and host-agnostic while making visual defects reproducible. Screenshot redaction is not reliable, so the UI requires explicit consent and manual review instead of pretending images are safe.

### [YYYY-MM-DD] - Short Description
- **Context**: 
- **Decision**: 
- **Rationale**: 

---

## ⚠️ Known Gotchas & Lessons Learned
*Tips to avoid common mistakes in this specific repository.*

- **Example**: Ensure that `DataItemContext` is always initialized with a valid path in MAUI, or migrations might fail during runtime.
