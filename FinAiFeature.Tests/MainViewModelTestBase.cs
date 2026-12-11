using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Models;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.ViewModels;
using EfcToXamarinAndroid.UI.Components.Models;
using Moq;
using MudBlazor;

namespace FinAiFeature.Tests;

/// <summary>
/// Базовый класс для тестирования MainViewModel с подготовленными моками зависимостей.
/// </summary>
public abstract class MainViewModelTestBase
{
    protected readonly Mock<ISmsReader> _smsReaderMock;
    protected readonly Mock<IFileService> _fileServiceMock;
    protected readonly Mock<IDataService> _dataServiceMock;
    protected readonly Mock<IUIService> _uiServiceMock;
    protected readonly Mock<IPermissionService> _permissionServiceMock;
    protected readonly Mock<IQrCodeService> _qrCodeServiceMock;
    
    protected readonly MainViewModel _viewModel;

    public MainViewModelTestBase()
    {
        // Инициализация моков
        _smsReaderMock = new Mock<ISmsReader>();
        _fileServiceMock = new Mock<IFileService>();
        _dataServiceMock = new Mock<IDataService>();
        _uiServiceMock = new Mock<IUIService>();
        _permissionServiceMock = new Mock<IPermissionService>();
        _qrCodeServiceMock = new Mock<IQrCodeService>();

        // Настройка разрешений по умолчанию
        _permissionServiceMock.Setup(x => x.CheckSmsPermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);
        _permissionServiceMock.Setup(x => x.CheckStorageReadPermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);
        _permissionServiceMock.Setup(x => x.CheckStorageWritePermissionAsync())
            .ReturnsAsync(PermissionStatus.Granted);

        // Создание ViewModel с моками
        _viewModel = new MainViewModel(
            _smsReaderMock.Object,
            _fileServiceMock.Object,
            _dataServiceMock.Object,
            _uiServiceMock.Object,
            _permissionServiceMock.Object,
            _qrCodeServiceMock.Object);
    }

    /// <summary>
    /// Создаёт тестовый DataItem с заданными параметрами.
    /// </summary>
    protected static DataItem CreateTestDataItem(
        int id,
        DateTime date,
        decimal sum,
        OperacionTyps operationType,
        string? description = null,
        string? mccDescription = null,
        int mcc = 0,
        string? title = null,
        bool isNewDataItem = false,
        bool isPotentialDuplicate = false,
        double duplicateScore = 0,
        string? pendingQrCode = null,
        decimal balance = 0)
    {
        return new DataItem
        {
            Id = id,
            Date = date,
            Sum = sum,
            OperacionTyp = operationType,
            Descripton = description,
            MccDeskription = mccDescription,
            MCC = mcc,
            Title = title,
            IsNewDataItem = isNewDataItem,
            IsPotentialDuplicate = isPotentialDuplicate,
            DuplicateScore = duplicateScore,
            PendingQrCode = pendingQrCode,
            Balance = balance
        };
    }

    /// <summary>
    /// Создаёт тестовый FinanceItem с заданными параметрами.
    /// </summary>
    protected static FinanceItem CreateTestFinanceItem(
        int id,
        DateTime date,
        decimal sum,
        OperacionTyps operationType,
        string? description = null,
        string? mccDescription = null,
        int mcc = 0,
        string? title = null,
        bool isNewDataItem = false,
        bool isPotentialDuplicate = false,
        double duplicateScore = 0,
        string? pendingQrCode = null,
        decimal balance = 0)
    {
        return new FinanceItem
        {
            Id = id,
            Date = date,
            Sum = sum,
            OperationType = operationType,
            Description = description,
            MccDescription = mccDescription,
            MCC = mcc,
            Title = title,
            IsNewDataItem = isNewDataItem,
            IsPotentialDuplicate = isPotentialDuplicate,
            DuplicateScore = duplicateScore,
            PendingQrCode = pendingQrCode,
            Balance = balance
        };
    }

    /// <summary>
    /// Инициализирует DatesRepositorio тестовыми данными.
    /// </summary>
    protected void InitializeRepositoryWithData(List<DataItem> dataItems)
    {
        // DatesRepositorio - статический класс, работаем напрямую
        DatesRepositorio.DataItems.Clear();
        DatesRepositorio.DataItems.AddRange(dataItems);
        
        // Обновляем внутренние списки через рефлексию
        var updateMethod = typeof(DatesRepositorio).GetMethod("UpdateAutLists", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        updateMethod?.Invoke(null, new object[] { dataItems });
    }

    /// <summary>
    /// Очищает DatesRepositorio после теста.
    /// </summary>
    protected void CleanupRepository()
    {
        DatesRepositorio.DataItems.Clear();
        DatesRepositorio.Payments.Clear();
        DatesRepositorio.Deposits.Clear();
        DatesRepositorio.Cashs.Clear();
        DatesRepositorio.Unreachable.Clear();
    }

    /// <summary>
    /// Устанавливает AllItems в ViewModel через рефлексию (т.к. private set).
    /// </summary>
    protected void SetViewModelAllItems(List<FinanceItem> items)
    {
        var property = typeof(MainViewModel).GetProperty("AllItems");
        property?.SetValue(_viewModel, items);
    }
}
