# Project Guide: FinAiFeature / NavigationDrawerStarter

This document provides a summary of the project structure and key components to assist AI agents in navigation and analysis.

## 🚀 Overview
**FinAiFeature** is a financial management application for Android, built using .NET. Its primary purpose is to automate expense tracking by parsing banking SMS and receipts (including QR code parsing).

## 🛠 Technology Stack
- **Framework**: .NET MAUI / Xamarin.Android
- **UI Architecture**: Blazor Hybrid with [MudBlazor](https://mudblazor.com/)
- **Database**: SQLite with Entity Framework Core (EF Core)
- **Data Parsing**: Custom SMS and PDF/Image Parser logic
- **Visualization**: OxyPlot for financial charts

## 📂 Project Structure

### 1. `EfcToXamarinAndroid` (Core Logic)
Contains the business logic, data models, and infrastructure.
- **`Models/`**: Database entities (`DataItem`, `Receipt`, `ReceiptItem`).
- **`Parsers/`**: Logic for extracting data from SMS and documents (`FnsQrParser.cs`, `ReceiptParser.cs`).
- **`Repository/`**: Data access layer.
- **`DataItemContext.cs`**: EF Core Database Context.

### 2. `EfcToXamarinAndroid.UI` (UI Library)
Razor Class Library containing the shared Blazor components.
- **`Components/Pages/`**: Main application views (e.g., `ReceiptRules.razor`, dashboard).
- **`ViewModels/`**: State management for UI components.

### 3. `MauiWithMudBlazorUi` (Main Application - MAUI)
The primary entry point if using the MAUI version.
- **`MauiProgram.cs`**: Dependency injection and app configuration.
- **`Platforms/Android/`**: Android-specific implementations.

### 4. `NavigationDrawerStarter` (Legacy/Original UI)
Traditional Xamarin.Android implementation using XML layouts and Activities.
- **`MainActivity.cs`**: Entry point for the Xamarin.Android version.
- **`Resources/layout/`**: Traditional Android XML layouts.

### 5. `FinAiFeature.Tests`
Unit tests for parsers and core logic.

## 🗃 Key Data Models
- **`DataItem`**: Represents a single financial transaction (expense/income).
- **`Receipt`**: Detailed information from a scanned or parsed receipt.
- **`ReceiptItem`**: Individual items within a receipt.

## 🔍 Critical Files for Navigation
- [DataItemContext.cs](file:///d:/repo/NavigationDrawerStarterAiFeate-master/EfcToXamarinAndroid/DataItemContext.cs): Database schema.
- [SmsTransactionParser.cs](file:///d:/repo/NavigationDrawerStarterAiFeate-master/EfcToXamarinAndroid/Parsers/SmsTransactionParser.cs): SMS parsing engine.
- [PdfBankReportParser.cs](file:///d:/repo/NavigationDrawerStarterAiFeate-master/EfcToXamarinAndroid/Parsers/PdfBankReportParser.cs): PDF report parsing engine.
- [MauiProgram.cs](file:///d:/repo/NavigationDrawerStarterAiFeate-master/MauiWithMudBlazorUi/MauiProgram.cs): Service registration.
- [_Imports.razor](file:///d:/repo/NavigationDrawerStarterAiFeate-master/EfcToXamarinAndroid.UI/_Imports.razor): Shared namespaces for Blazor.

## 🛠 Custom Skills for Agents
The repository contains specialized instructions for AI agents in `.agent/skills/`:
- **`clean-code/`**: Standards for concise and maintainable code.
- **`code-refactoring-refactor-clean/`**: Expert patterns for SOLID design.
- **`csharp-pro/`**: Advanced C# and async/await optimization.
- **`dotnet-architect/`**: Backend architecture and DI patterns.
- **`ui-ux-designer/`**: Design tokens and accessibility standards.
- **`powershell-windows/`**: Specialized PowerShell patterns for Windows environments.

## 🤖 AI Agent Tips
- Read the instructions in `.agent/skills/<skill_name>/SKILL.md` before performing related tasks.
- Follow [Android deployment and troubleshooting](../docs/ANDROID_DEPLOYMENT.md) when building, installing, or debugging on a device.
- Follow the repository's [Copilot instructions](../.github/copilot-instructions.md) when handling sensitive data.
- **Maintain the Development Log**: After completing a task with non-obvious fixes or technical decisions, **ALWAYS update [DECISION_LOG.md](file:///d:/repo/NavigationDrawerStarterAiFeate-master/.agent/DECISION_LOG.md)**. This prevents regression and helps your successor avoid your mistakes.
- UI changes should primarily happen in `EfcToXamarinAndroid.UI` (Razor files).
- The application stores its SQLite database on the device; check `DataItemContext` for path logic.
- Use `grep_search` in `EfcToXamarinAndroid/Parsers` when debugging data extraction issues.
