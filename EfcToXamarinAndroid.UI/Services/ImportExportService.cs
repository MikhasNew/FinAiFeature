using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using MudBlazor;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса импорта/экспорта данных: XML, PDF, очистка БД.
/// </summary>
public class ImportExportService : IImportExportService
{
    private readonly IFileService _fileService;
    private readonly IDataService _dataService;
    private readonly IUIService _uiService;
    private readonly AppConfiguration _appConfiguration;
    private readonly IAppLogger? _logger;

    public ImportExportService(IFileService fileService, IDataService dataService, IUIService uiService, AppConfiguration appConfiguration, IAppLogger? logger = null)
    {
        _fileService = fileService;
        _dataService = dataService;
        _uiService = uiService;
        _appConfiguration = appConfiguration;
        _logger = logger;
    }

    public async Task ProcessPdfFileAsync(string filePath, Func<Task> refreshDataCallback)
    {
        _logger?.Breadcrumb("import.pdf", new Dictionary<string, object?>
        {
            ["fileName"] = System.IO.Path.GetFileName(filePath)
        });

        try
        {
            var configManager = ConfigurationManager.ConfigManager;
            var configuration = configManager.BankConfigurationFromJson;

            var dataItems = await _dataService.ParsePdfToDataItemsAsync(filePath, configuration.Banks);
            var saved = await DatesRepositorio.AddDatas(dataItems);
            await refreshDataCallback();

            _logger?.LogInfo("Import.PdfCompleted", "PDF import completed",
                new Dictionary<string, object?> { ["items"] = dataItems.Count, ["saved"] = saved });

            // Honest reporting (W2-16): a failed save is not a success toast.
            await _uiService.ShowToastAsync(saved
                ? $"Файл обработан. Найдено транзакций: {dataItems.Count}."
                : $"Файл прочитан ({dataItems.Count} транзакций), но сохранить в базу не удалось.");
        }
        catch (Exception ex)
        {
            _logger?.LogError("Import.PdfFailed", ex, "PDF import failed",
                new Dictionary<string, object?> { ["fileName"] = System.IO.Path.GetFileName(filePath) });
            await _uiService.ShowToastAsync("Произошла ошибка при обработке файла.");
        }
    }

    public async Task ExportDataAsync()
    {
        _logger?.Breadcrumb("export.xml");

        try
        {
            var downloadsPath = await _fileService.PickFolderAsync();
            if (string.IsNullOrEmpty(downloadsPath))
            {
                await _uiService.ShowToastAsync("Экспорт отменен.");
                return;
            }

            var fileName = $"FinReport{DateTime.Now:yyyy_MM_dd_HH_mm_ss}.xml";
            var filePath = System.IO.Path.Combine(downloadsPath, fileName);

            var success = await _dataService.SaveDataItemsToXmlAsync(filePath);

            if (success)
            {
                _logger?.LogInfo("Export.Completed", "Data exported to XML",
                    new Dictionary<string, object?> { ["fileName"] = fileName });
                await _uiService.ShowToastAsync($"Данные экспортированы в {fileName}");
            }
            else
            {
                _logger?.LogWarning("Export.Failed", "Data export returned failure");
                await _uiService.ShowToastAsync("Ошибка экспорта данных.");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError("Export.Crashed", ex, "Data export failed");
            await _uiService.ShowToastAsync("Ошибка экспорта данных.");
        }
    }

    public async Task ImportDataAsync(Func<Task> refreshDataCallback, Func<int, int, string> formatMessageCallback)
    {
        _logger?.Breadcrumb("import.xml");

        try
        {
            var filePath = await _fileService.PickFileAsync("Выберите файл для импорта", [".xml"]);
            if (!string.IsNullOrEmpty(filePath))
            {
                // Full backup import (W2-13): items+receipts+obligations, Ids
                // zeroed/remapped, honest imported/total counts.
                var result = await BackupService.ImportAsync(DatesRepositorio.DbFullPath, filePath);
                if (result.ItemsTotal > 0 || result.ObligationsImported > 0)
                {
                    await DatesRepositorio.SetDatasFromDB();
                    await refreshDataCallback();
                    _logger?.LogInfo("Import.XmlCompleted", "XML import completed",
                        new Dictionary<string, object?>
                        {
                            ["imported"] = result.ItemsImported, ["total"] = result.ItemsTotal,
                            ["errors"] = result.Errors.Count
                        });
                    var message = formatMessageCallback(result.ItemsImported, result.ItemsTotal);
                    if (result.Errors.Count > 0)
                        message += $" Ошибок: {result.Errors.Count}.";
                    await _uiService.ShowToastAsync(message);
                }
                else if (result.Errors.Count > 0)
                {
                    await _uiService.ShowToastAsync("Ошибка: Не удалось прочитать файл (неверный формат).");
                }
                else
                {
                    await _uiService.ShowToastAsync("Файл прочитан, но записей не найдено (возможно, пустой или дубликаты).");
                }
            }
            else
            {
                await _uiService.ShowToastAsync("Импорт отменен.");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError("Import.XmlFailed", ex, "XML import failed");
            await _uiService.ShowToastAsync($"Ошибка импорта данных: {ex.Message}");
        }
    }

    public async Task ImportPdfAsync(Func<Task> refreshDataCallback)
    {
        _logger?.Breadcrumb("import.pdf.pick");

        try
        {
            var filePath = await _fileService.PickFileAsync("Выберите PDF файл для импорта", [".pdf"]);
            if (!string.IsNullOrEmpty(filePath))
            {
                await ProcessPdfFileAsync(filePath, refreshDataCallback);
                await refreshDataCallback();
            }
            else
            {
                await _uiService.ShowToastAsync("Импорт отменен.");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError("Import.PdfPickFailed", ex, "PDF import failed");
            await _uiService.ShowToastAsync("Ошибка импорта PDF.");
        }
    }

    public async Task ClearDatabaseAsync(Func<Task> refreshDataCallback)
    {
        var confirmed = await _uiService.ShowConfirmationDialogAsync(
            "Очистка базы данных",
            "Данное действие необратимо удалит все транзакции из базы данных. Продолжить?");

        if (confirmed)
        {
            try
            {
                await DatesRepositorio.DeleteAllItems();
                _logger?.LogInfo("Database.Cleared", "All transactions were deleted by the user");
                await _uiService.ShowToastAsync("База данных очищена.");
            }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException
                                    || ex is Microsoft.EntityFrameworkCore.DbUpdateException
                                    || ex.InnerException is Microsoft.Data.Sqlite.SqliteException)
            {
                _logger?.LogError("Database.ClearFailed", ex, "Database clear failed");
                // W2-15: busy ≠ malformed — only integrity_check may claim corruption.
                var health = EfcToXamarinAndroid.Core.Infrastructure.DatabaseHealth.CheckIntegrity(DatesRepositorio.DbFullPath);
                if (health == EfcToXamarinAndroid.Core.Infrastructure.DatabaseHealthStatus.Busy)
                {
                    await _uiService.ShowToastAsync("База данных сейчас занята (другая операция). Закройте приложение и повторите.");
                    return;
                }
                if (health != EfcToXamarinAndroid.Core.Infrastructure.DatabaseHealthStatus.Malformed)
                {
                    await _uiService.ShowToastAsync("Не удалось очистить базу данных. Повторите попытку.");
                    return;
                }

                var hardConfirmed = await _uiService.ShowConfirmationDialogAsync(
                    "Критическая ошибка БД",
                    "Проверка целостности подтвердила повреждение базы данных (malformed). Обычная очистка невозможна. Выполнить ПОЛНЫЙ сброс файла базы данных? Файл будет переименован в .corrupt-* и сохранён.");

                if (hardConfirmed)
                {
                    var success = DatesRepositorio.HardResetDatabase();
                    _logger?.LogWarning("Database.HardReset", success
                        ? "Database file was hard-reset"
                        : "Database hard reset failed");
                    await _uiService.ShowToastAsync(success
                        ? "База данных сброшена (файл сохранён как .corrupt-*). Перезапустите приложение."
                        : "Ошибка удаления файла.");
                    await refreshDataCallback();
                }
            }
        }
    }
}
