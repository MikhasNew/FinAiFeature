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
- **Files**: `EfcToXamarinAndroid.UI/Services/`, `EfcToXamarinAndroid.UI/Services/Interfaces/`, `FinAiFeature.Tests/FilterServiceTests.cs`, `FinAiFeature.Tests/StatisticsServiceTests.cs`, `EfcToXamarinAndroid.UI/ViewModels/MainViewModel.cs`

### [2026-04-10] - UI-Driven Duplicate Resolution (AutoResolveDuplicatesAsync)
- **Context**: Resolving duplicates was previously manual or implicitly missing an automatic batch processor. The user needed a way to resolve multiple found duplicates simultaneously based on their confidence score (diff in minutes).
- **Decision**: Added `AutoResolveDuplicatesAsync(DuplicateSeverity severity)` to `MainViewModel`. It re-applies a sliding-window algorithm (matching by sum/oldsum within 5 minutes) to group duplicated items. Then it selects exactly ONE item per group to keep, prioritizing items with Receipts or parsed PendingQrCodes, followed by MCC description, then earliest date.
- **Rationale**: Re-applying the sliding window during resolution instead of saving complex "Group IDs" in the database keeps the database schema clean and avoids migration overhead. The `DuplicateSeverity` enum allows users to trust the algorithm automatically only on the highest confidence matches.

### [YYYY-MM-DD] - Short Description
- **Context**: 
- **Decision**: 
- **Rationale**: 

---

## ⚠️ Known Gotchas & Lessons Learned
*Tips to avoid common mistakes in this specific repository.*

- **Example**: Ensure that `DataItemContext` is always initialized with a valid path in MAUI, or migrations might fail during runtime.
