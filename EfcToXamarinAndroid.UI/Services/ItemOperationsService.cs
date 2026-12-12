using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Enums;
using EfcToXamarinAndroid.Core.Parsers;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using EfcToXamarinAndroid.UI.Components.Models;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса операций с элементами: CRUD, чеки, MCC коды, теги.
/// </summary>
public class ItemOperationsService : IItemOperationsService
{
    private readonly IQrCodeService _qrCodeService;
    private readonly IAppLogger? _logger;

    public ItemOperationsService(IQrCodeService qrCodeService, IAppLogger? logger = null)
    {
        _qrCodeService = qrCodeService;
        _logger = logger;
    }

    public Dictionary<int, string> MccCodes =>
        MccConfigurationManager.ConfigManager.MccConfigurationFromJson;

    public async Task<FinanceItem> GetFinItem(int id)
    {
        var item = await DatesRepositorio.GetDataItem(id);
        return new FinanceItem
        {
            Id = item.Id,
            Date = item.Date,
            Sum = item.Sum,
            Description = item.Descripton,
            Title = item.Title,
            MccDescription = item.MccDeskription,
            MCC = item.MCC,
            UnreachableText = item.UnreachableText,
            UnreachableOperationType = item.UnreachableOperacionTyp,
            SmsAddress = item.SmsAdress,
            OperationType = item.OperacionTyp,
            IsNewDataItem = item.IsNewDataItem,
            Balance = item.Balance,
            PendingQrCode = item.PendingQrCode
        };
    }

    public async Task ResetFinItem(FinanceItem item)
    {
        var oldItem = await DatesRepositorio.GetDataItem(item.Id);
        item.Id = oldItem.Id;
        item.Date = oldItem.Date;
        item.Sum = oldItem.Sum;
        item.Description = oldItem.Descripton;
        item.Title = oldItem.Title;
        item.MccDescription = oldItem.MccDeskription;
        item.MCC = oldItem.MCC;
        item.UnreachableText = oldItem.UnreachableText;
        item.UnreachableOperationType = oldItem.UnreachableOperacionTyp;
        item.SmsAddress = oldItem.SmsAdress;
        item.OperationType = oldItem.OperacionTyp;
        item.IsNewDataItem = oldItem.IsNewDataItem;
        item.Balance = oldItem.Balance;
        item.PendingQrCode = oldItem.PendingQrCode;
    }

    public async Task UpdateItemValueAsync(
        int id,
        FinanceItem item,
        Receipt? receipt = null,
        string? pendingQrCode = null,
        Func<Task>? refreshDataCallback = null,
        bool learnSmsOperationType = false)
    {
        _logger?.Breadcrumb(id == 0 ? "item.create" : "item.update", new Dictionary<string, object?>
        {
            ["id"] = id,
            ["hasReceipt"] = receipt != null,
            ["learnSmsType"] = learnSmsOperationType
        });

        // Create-dialog validation (W2-22): no zero-sum typed items on create.
        if (id == 0 && item.Sum <= 0)
            throw new ArgumentException("Сумма должна быть больше нуля.", nameof(item));

        var existingItem = id == 0 ? null : await DatesRepositorio.GetDataItem(id);
        if (learnSmsOperationType &&
            existingItem?.OperacionTyp == OperacionTyps.UNREACHABLE &&
            item.OperationType != OperacionTyps.UNREACHABLE &&
            !string.IsNullOrWhiteSpace(existingItem.UnreachableOperacionTyp) &&
            !string.IsNullOrWhiteSpace(existingItem.SmsAdress))
        {
            await LearnSmsOperationTypeAsync(
                existingItem.SmsAdress,
                existingItem.UnreachableOperacionTyp,
                item.OperationType);
        }

        DataItem dataItem = new DataItem(item.OperationType, item.Date);
        dataItem.Sum = item.Sum;
        dataItem.Descripton = item.Description;
        dataItem.Title = item.Title;
        dataItem.MccDeskription = item.MccDescription;
        dataItem.MCC = item.MCC;
        dataItem.UnreachableText = item.UnreachableText;
        dataItem.IsNewDataItem = item.IsNewDataItem;
        dataItem.Balance = item.Balance;
        dataItem.PendingQrCode = pendingQrCode;

        int dataItemId = id;

        if (id == 0)
        {
            if (receipt != null)
            {
                dataItem.Date = receipt.ReceiptDate;
            }
            var added = await DatesRepositorio.AddDatas(new List<DataItem> { dataItem });
            if (!added)
                throw new InvalidOperationException("Не удалось сохранить операцию в базу данных.");

            var addedItem = DatesRepositorio.DataItems
                .OrderByDescending(x => x.Id)
                .FirstOrDefault(x =>
                    x.Sum == dataItem.Sum &&
                    x.Date == dataItem.Date &&
                    x.Descripton == dataItem.Descripton);

            if (addedItem != null)
            {
                dataItemId = addedItem.Id;
            }
        }
        else
        {
            await DatesRepositorio.UpdateItemValue(id, dataItem);
        }

        if (receipt != null && dataItemId != 0)
        {
            receipt.DataItemId = dataItemId;
            await DatesRepositorio.SaveReceiptAsync(receipt);
        }

        if (refreshDataCallback != null)
        {
            await refreshDataCallback();
        }

        _logger?.LogInfo("Item.Saved", id == 0 ? "Item created" : "Item updated",
            new Dictionary<string, object?>
            {
                ["id"] = dataItemId,
                ["hasReceipt"] = receipt != null
            });
    }

    private static async Task LearnSmsOperationTypeAsync(
        string smsAddress,
        string unreachableOperationType,
        OperacionTyps operationType)
    {
        var configurationManager = ConfigurationManager.ConfigManager;
        var bank = configurationManager.BankConfigurationFromJson.Banks.FirstOrDefault(x =>
            SmsSenderNormalizer.Matches(x.SmsNumber, smsAddress));
        if (bank == null)
            throw new InvalidOperationException($"Не найдена конфигурация SMS для отправителя {smsAddress}.");

        string[] templates;
        Action<string[]> updateTemplates;
        switch (operationType)
        {
            case OperacionTyps.OPLATA:
                templates = bank.PaymentTemplates ?? Array.Empty<string>();
                updateTemplates = value => bank.PaymentTemplates = value;
                break;
            case OperacionTyps.ZACHISLENIE:
                templates = bank.DepositTemplates ?? Array.Empty<string>();
                updateTemplates = value => bank.DepositTemplates = value;
                break;
            case OperacionTyps.NALICHNYE:
                templates = bank.CashTemplates ?? Array.Empty<string>();
                updateTemplates = value => bank.CashTemplates = value;
                break;
            default:
                throw new InvalidOperationException($"Нельзя связать SMS-фразу с типом операции {operationType}.");
        }

        if (!templates.Contains(unreachableOperationType, StringComparer.OrdinalIgnoreCase))
        {
            updateTemplates(templates.Append(unreachableOperationType).ToArray());
            configurationManager.Save();
        }

        await DatesRepositorio.ReclassifySmsTransactionsAsync(
            smsAddress,
            unreachableOperationType,
            operationType);
    }

    public async Task<bool> RetryReceiptAsync(FinanceItem item, Func<Task> refreshDataCallback)
    {
        if (string.IsNullOrEmpty(item.PendingQrCode)) return false;

        _logger?.Breadcrumb("item.receipt.retry", new Dictionary<string, object?>
        {
            ["id"] = item.Id
        });

        try
        {
            // Dispatch by payload kind (W2-12): URL → URL fetch, FNS → fn-mapped
            // transaction lookup, hex [legacy] → transaction-code lookup.
            var code = item.PendingQrCode;
            Receipt? receipt;
            switch (PendingQrClassifier.Classify(code))
            {
                case PendingQrKind.Url:
                    receipt = await _qrCodeService.GetReceiptByUrlAsync(code);
                    break;
                case PendingQrKind.Fns:
                {
                    var fns = FnsQrParser.Parse(code);
                    var txCode = fns.TransactionCode ?? fns.Fn;
                    if (string.IsNullOrEmpty(txCode)) return false;
                    receipt = await _qrCodeService.GetReceiptByTransactionCodeAsync(fns.Date ?? item.Date, txCode!);
                    break;
                }
                case PendingQrKind.Hex:
                {
                    var hex = FnsQrParser.Parse(code);
                    if (string.IsNullOrEmpty(hex.TransactionCode)) return false;
                    receipt = await _qrCodeService.GetReceiptByTransactionCodeAsync(hex.Date ?? item.Date, hex.TransactionCode);
                    break;
                }
                default:
                    return false;
            }

            if (receipt != null && receipt.TotalSum > 0)
            {
                // Preserve user-entered Description/Sum (W2-12).
                RetryReceiptMerger.Apply(item, receipt);

                await UpdateItemValueAsync(item.Id, item, receipt, null, refreshDataCallback);
                item.PendingQrCode = null; // cleared only after the receipt is persisted
                _logger?.LogInfo("Item.ReceiptRetried", "Receipt attached after retry",
                    new Dictionary<string, object?> { ["id"] = item.Id });
                return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"RetryReceiptAsync Error: {ex.Message}");
            _logger?.LogWarning("Item.ReceiptRetryFailed", "Receipt retry failed", ex,
                new Dictionary<string, object?> { ["id"] = item.Id });
        }
        return false;
    }

    public async Task<List<string>> GetTags()
    {
        return DatesRepositorio.GetTags();
    }

    public IEnumerable<int> GetMccCodes(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems)
    {
        if (filteredItems.TryGetValue(type, out var mccList))
        {
            var mccs = mccList.Select(x => x.MCC).Distinct();
            if (mccs != null)
                return mccs;
        }
        return Enumerable.Empty<int>();
    }

    public IEnumerable<string> GetMccDeskriptons(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems)
    {
        if (filteredItems.TryGetValue(type, out var mccDiskrList))
        {
            var mccDs = mccDiskrList.Select(x => x.MccDescription).Distinct();
            if (mccDs != null)
                return mccDs;
        }
        return Enumerable.Empty<string>();
    }

    public int GetMccCodesByDeskription(
        string type,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes) =>
        TryGetMccCodeByDescription(type, allItems, mccCodes, out var code) ? code : 0;

    public string GetMccDeskriptonsByCode(
        int type,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes) =>
        TryGetMccDescriptionByCode(type, allItems, mccCodes, out var description)
            ? description ?? string.Empty
            : string.Empty;

    /// <summary>
    /// Код по описанию без изменения входных данных при промахе: возвращает false,
    /// когда описание пустое/не найдено, чтобы вызывающий сохранил текущее значение.
    /// При дублях в каноническом словаре (одинаковое описание у нескольких кодов)
    /// сохраняется <paramref name="currentCode"/>, если он уже соответствует описанию.
    /// </summary>
    public bool TryGetMccCodeByDescription(
        string? description,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes,
        out int code,
        int? currentCode = null)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(description))
        {
            return false;
        }

        var trimmed = description.Trim();
        mccCodes ??= new Dictionary<int, string>();
        allItems ??= Enumerable.Empty<FinanceItem>();

        if (currentCode is > 0 &&
            mccCodes.TryGetValue(currentCode.Value, out var currentDescription) &&
            string.Equals(currentDescription?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
        {
            code = currentCode.Value;
            return true;
        }

        var canonicalMatches = mccCodes
            .Where(x => string.Equals(x.Value?.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Key)
            .ToList();
        if (canonicalMatches.Count > 0)
        {
            code = currentCode is > 0 && canonicalMatches.Contains(currentCode.Value)
                ? currentCode.Value
                : canonicalMatches[0];
            return code > 0;
        }

        var historical = allItems.FirstOrDefault(x =>
            !string.IsNullOrWhiteSpace(x.MccDescription) &&
            string.Equals(x.MccDescription.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
        if (historical != null && historical.MCC > 0)
        {
            code = historical.MCC;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Описание по коду без изменения входных данных при промахе: возвращает false
    /// для неположительных кодов и отсутствующих значений.
    /// </summary>
    public bool TryGetMccDescriptionByCode(
        int code,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes,
        out string? description)
    {
        description = null;
        if (code <= 0)
        {
            return false;
        }

        mccCodes ??= new Dictionary<int, string>();
        allItems ??= Enumerable.Empty<FinanceItem>();

        if (mccCodes.TryGetValue(code, out var canonical) && !string.IsNullOrWhiteSpace(canonical))
        {
            description = canonical;
            return true;
        }

        var historical = allItems.FirstOrDefault(x =>
            x.MCC == code && !string.IsNullOrWhiteSpace(x.MccDescription));
        if (historical != null)
        {
            description = historical.MccDescription;
            return true;
        }

        return false;
    }

    public IEnumerable<string?> GetDeskriptions(
        OperacionTyps type,
        Dictionary<OperacionTyps, List<FinanceItem>> filteredItems)
    {
        if (filteredItems.TryGetValue(type, out var deskrList))
        {
            var deskrps = deskrList.Select(x => x.Description).Distinct();
            if (deskrps != null)
                return deskrps;
        }
        return Enumerable.Empty<string?>();
    }
}
