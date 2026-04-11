using EfcToXamarinAndroid.Core.Configs.ManagerCore;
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

    public ImportExportService(IFileService fileService, IDataService dataService, IUIService uiService, AppConfiguration appConfiguration)
    {
        _fileService = fileService;
        _dataService = dataService;
        _uiService = uiService;
        _appConfiguration = appConfiguration;
    }

    public async Task ProcessPdfFileAsync(string filePath, Func<Task> refreshDataCallback)
    {
        try
        {
            var configManager = ConfigurationManager.ConfigManager;
            var configuration = configManager.BankConfigurationFromJson;

            var dataItems = await _dataService.ParsePdfToDataItemsAsync(filePath, configuration.Banks);
            await DatesRepositorio.AddDatas(dataItems);
            await refreshDataCallback();

            await _uiService.ShowToastAsync($"Файл обработан. Найдено транзакций: {dataItems.Count}.");
        }
        catch (Exception ex)
        {
            await _uiService.ShowToastAsync("Произошла ошибка при обработке файла.");
        }
    }

    public async Task ExportDataAsync()
    {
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
                await _uiService.ShowToastAsync($"Данные экспортированы в {fileName}");
            }
            else
            {
                await _uiService.ShowToastAsync("Ошибка экспорта данных.");
            }
        }
        catch (Exception ex)
        {
            await _uiService.ShowToastAsync("Ошибка экспорта данных.");
        }
    }

    public async Task ImportDataAsync(Func<Task> refreshDataCallback, Func<int, int, string> formatMessageCallback)
    {
        try
        {
            var filePath = await _fileService.PickFileAsync("Выберите файл для импорта", [".xml"]);
            if (!string.IsNullOrEmpty(filePath))
            {
                var dataItems = await _dataService.ParseXmlToDataItemsAsync(filePath);
                if (dataItems != null && dataItems.Any())
                {
                    var success = await DatesRepositorio.AddDatas(dataItems.ToList());
                    if (success)
                    {
                        await refreshDataCallback();
                        await _uiService.ShowToastAsync(formatMessageCallback(dataItems.Count, dataItems.Count));
                    }
                    else
                    {
                        await _uiService.ShowToastAsync("Ошибка: Не удалось сохранить данные в базу (БД заблокирована или ошибка записи).");
                    }
                }
                else if (dataItems != null)
                {
                    await _uiService.ShowToastAsync("Файл прочитан, но записей не найдено (возможно, пустой или дубликаты).");
                }
                else
                {
                    await _uiService.ShowToastAsync("Ошибка: Не удалось парсить файл (неверный формат).");
                }
            }
            else
            {
                await _uiService.ShowToastAsync("Импорт отменен.");
            }
        }
        catch (Exception ex)
        {
            await _uiService.ShowToastAsync($"Ошибка импорта данных: {ex.Message}");
        }
    }

    public async Task ImportPdfAsync(Func<Task> refreshDataCallback)
    {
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
                await _uiService.ShowToastAsync("База данных очищена.");
            }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException
                                    || ex is Microsoft.EntityFrameworkCore.DbUpdateException
                                    || ex.InnerException is Microsoft.Data.Sqlite.SqliteException)
            {
                var hardConfirmed = await _uiService.ShowConfirmationDialogAsync(
                    "Критическая ошибка БД",
                    "База данных повреждена (malformed). Обычная очистка невозможна. Выполнить ПОЛНЫЙ сброс файла базы данных?");

                if (hardConfirmed)
                {
                    var success = DatesRepositorio.HardResetDatabase();
                    await _uiService.ShowToastAsync(success
                        ? "База данных удалена. Перезапустите приложение."
                        : "Ошибка удаления файла.");
                    await refreshDataCallback();
                }
            }
        }
    }
}
