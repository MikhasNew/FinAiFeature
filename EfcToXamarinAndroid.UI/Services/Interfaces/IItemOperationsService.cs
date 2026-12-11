using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.UI.Components.Models;

namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис операций с элементами: CRUD, чеки, MCC коды, теги.
/// </summary>
public interface IItemOperationsService
{
    /// <summary>Возвращает FinanceItem по ID из репозитория.</summary>
    Task<FinanceItem> GetFinItem(int id);

    /// <summary>Сбрасывает FinanceItem к значениям из репозитория.</summary>
    Task ResetFinItem(FinanceItem item);

    /// <summary>Обновляет или создаёт DataItem и связывает с Receipt.</summary>
    Task UpdateItemValueAsync(
        int id,
        FinanceItem item,
        Receipt? receipt = null,
        string? pendingQrCode = null,
        Func<Task>? refreshDataCallback = null,
        bool learnSmsOperationType = false);

    /// <summary>Повторяет попытку получения чека по QR-коду.</summary>
    Task<bool> RetryReceiptAsync(FinanceItem item, Func<Task> refreshDataCallback);

    /// <summary>Возвращает список всех тегов из репозитория.</summary>
    Task<List<string>> GetTags();

    /// <summary>Возвращает уникальные MCC коды для типа операции.</summary>
    IEnumerable<int> GetMccCodes(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems);

    /// <summary>Возвращает уникальные описания MCC для типа операции.</summary>
    IEnumerable<string> GetMccDeskriptons(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems);

    /// <summary>Возвращает MCC код по описанию.</summary>
    int GetMccCodesByDeskription(
        string type,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes);

    /// <summary>Возвращает описание MCC по коду.</summary>
    string GetMccDeskriptonsByCode(
        int type,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes);

    /// <summary>Пытается найти MCC код по описанию; при промахе возвращает false и не меняет результат.</summary>
    bool TryGetMccCodeByDescription(
        string? description,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes,
        out int code,
        int? currentCode = null);

    /// <summary>Пытается найти описание MCC по коду; при промахе возвращает false.</summary>
    bool TryGetMccDescriptionByCode(
        int code,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes,
        out string? description);

    /// <summary>Возвращает уникальные описания для типа операции.</summary>
    IEnumerable<string?> GetDeskriptions(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems);

    /// <summary>Словарь MCC кодов из конфигурации.</summary>
    Dictionary<int, string> MccCodes { get; }
}
