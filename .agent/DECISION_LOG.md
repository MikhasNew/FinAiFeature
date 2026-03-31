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

### [2026-03-31] - Blazor Component Custom CSS Binding
- **Problem**: The `IsNewDataItem` visualization was not showing in the UI because custom CSS classes (`new-transaction-item`) were ignored by the `<MudPaper>` component.
- **Cause**: The standard HTML attribute `class` was used instead of the MudBlazor specific `Class` parameter.
- **Fix**: Replaced `class="..."` with `Class="..."` inside `<MudPaper>`. Always use the capitalized `Class` parameter for MudBlazor components.
- **Files**: `EfcToXamarinAndroid.UI/Components/Pages/MyItem.razor`

### [YYYY-MM-DD] - Short Description
- **Problem**: 
- **Cause**: 
- **Fix**: 
- **Files**: [Link to file]

---

## 🏛 Architectural Decisions
*Rationale for why certain patterns or libraries are used.*

### [YYYY-MM-DD] - Short Description
- **Context**: 
- **Decision**: 
- **Rationale**: 

---

## ⚠️ Known Gotchas & Lessons Learned
*Tips to avoid common mistakes in this specific repository.*

- **Example**: Ensure that `DataItemContext` is always initialized with a valid path in MAUI, or migrations might fail during runtime.
