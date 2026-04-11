using EfcToXamarinAndroid.Core.Configs.ManagerCore;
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

    public ItemOperationsService(IQrCodeService qrCodeService)
    {
        _qrCodeService = qrCodeService;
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
        Func<Task>? refreshDataCallback = null)
    {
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
            await DatesRepositorio.AddDatas(new List<DataItem> { dataItem });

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
    }

    public async Task<bool> RetryReceiptAsync(FinanceItem item, Func<Task> refreshDataCallback)
    {
        if (string.IsNullOrEmpty(item.PendingQrCode)) return false;

        try
        {
            var data = FnsQrParser.Parse(item.PendingQrCode);
            if (string.IsNullOrEmpty(data.TransactionCode)) return false;

            var dateToUse = data.Date ?? item.Date;
            var receipt = await _qrCodeService.GetReceiptByTransactionCodeAsync(dateToUse, data.TransactionCode);
            if (receipt != null)
            {
                item.Sum = receipt.TotalSum;
                item.Description = receipt.Subject;
                item.PendingQrCode = null;

                await UpdateItemValueAsync(item.Id, item, receipt, null, refreshDataCallback);
                return true;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"RetryReceiptAsync Error: {ex.Message}");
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
        Dictionary<int, string> mccCodes)
    {
        var deskr = allItems.FirstOrDefault(x => x.MccDescription == type);
        if (deskr != null)
            return deskr.MCC;
        else
            return mccCodes.FirstOrDefault(x => x.Value == type).Key;
    }

    public string GetMccDeskriptonsByCode(
        int type,
        IEnumerable<FinanceItem> allItems,
        Dictionary<int, string> mccCodes)
    {
        var deskr = allItems.FirstOrDefault(x => x.MCC == type);
        if (deskr != null)
            return deskr.MccDescription ?? string.Empty;
        else
            return mccCodes.FirstOrDefault(x => x.Key == type).Value;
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
