namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис импорта/экспорта данных: XML, PDF, очистка БД.
/// </summary>
public interface IImportExportService
{
    /// <summary>Обрабатывает PDF файл банка и сохраняет транзакции.</summary>
    Task ProcessPdfFileAsync(string filePath, Func<Task> refreshDataCallback);

    /// <summary>Экспортирует данные в XML файл.</summary>
    Task ExportDataAsync();

    /// <summary>Импортирует данные из XML файла.</summary>
    Task ImportDataAsync(Func<Task> refreshDataCallback, Func<int, int, string> formatMessageCallback);

    /// <summary>Импортирует PDF файл через диалог выбора файла.</summary>
    Task ImportPdfAsync(Func<Task> refreshDataCallback);

    /// <summary>Очищает базу данных (с обработкой коррупции).</summary>
    Task ClearDatabaseAsync(Func<Task> refreshDataCallback);
}
