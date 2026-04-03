# Technical Debt & Future Features

This log tracks planned features and optimizations deferred for future development.

## 🤖 Intelligent Features
- **AI Transaction Categorization**: Implement local or API-based classification (Food, Transport, etc.) using SMS text or receipt items.

## 📊 UI/UX Enhancements
- **Modern Dashboards**: Migrate from OxyPlot to MudBlazor/ApexCharts for animated, responsive charts.
- **Dark Mode Optimization**: Ensure all UI elements (including charts) respond correctly to system theme changes.

## 💾 Reliability & Data
- **Automatic Backups**: Add a service to export `DataItemContext.db` to cloud storage (Google Drive, etc.) or a ZIP file.
- **Solution Cleanup**: Rename `NavigationDrawerStarter.sln` to `FinAiFeature.sln` to reflect the new project name.

## 🏗 Refactoring Follow-ups
- **Legacy Removal**: Execute deletions in `cleanup_list.md` after manual verification is successful.
