using EfcToXamarinAndroid.Core.Configs.ManagerCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Repository;
using EfcToXamarinAndroid.Core.Services;
using EfcToXamarinAndroid.Core.Services.Interfaces;
using PermissionStatus = EfcToXamarinAndroid.Core.Services.PermissionStatus;

namespace EfcToXamarinAndroid.Core.Services;

/// <summary>
/// Реализация сервиса обработки SMS: инициализация, прослушивание, проверка разрешений.
/// </summary>
public class SmsProcessingService : ISmsProcessingService
{
    private readonly ISmsReader _smsReader;
    private readonly IPermissionService _permissionService;
    private readonly IDataService _dataService;
    private readonly IUIService _uiService;
    private readonly AppConfiguration _appConfiguration;
    private readonly IAppLogger? _logger;
    private Func<Task>? _refreshDataCallback;

    public SmsProcessingService(
        ISmsReader smsReader,
        IPermissionService permissionService,
        IDataService dataService,
        IUIService uiService,
        AppConfiguration appConfiguration,
        IAppLogger? logger = null)
    {
        _smsReader = smsReader;
        _permissionService = permissionService;
        _dataService = dataService;
        _uiService = uiService;
        _appConfiguration = appConfiguration;
        _logger = logger;
    }

    public async Task InitializeAsync(
        Func<Task> loadFinanceItemsCallback,
        Func<Task> refreshDataCallback,
        Action<EventHandler> onDataChangedSubscriber,
        Action<EventHandler<Sms>> onSmsReceivedSubscriber)
    {
        _refreshDataCallback = refreshDataCallback;
        try
        {
            _logger?.Breadcrumb("sms.init");
            onSmsReceivedSubscriber(_smsReader_SmsReceived);

            // Запрашиваем разрешения уровня платформы
            var permissionsGranted = await CheckPermissionsAsync();

            // Инициализация БД и загрузка данных
            await DatesRepositorio.SetDatasFromDB();

            // Первичное сканирование SMS только после подтверждения разрешения
            if (permissionsGranted && _appConfiguration?.Banks != null)
            {
                await ProcessSmsDataAsync();
                // Запускаем прослушивание новых SMS
                _smsReader.StartListening(_appConfiguration.Banks);
            }

            await loadFinanceItemsCallback();

            // Подписываемся на статические события
            onDataChangedSubscriber(OnDataChanged);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"InitializeAsync Error: {ex}");
            await _uiService.ShowToastAsync($"Ошибка при запуске: {ex.Message}");
        }
    }

    private async void _smsReader_SmsReceived(object? sender, Sms sms)
    {
        try
        {
            var smsList = new List<Sms>() { sms };
            var dataItems = await _dataService.ParseSmsToDataItemsAsync(smsList, _appConfiguration.Banks);
            if (dataItems?.Any() == true)
            {
                await DatesRepositorio.AddDatas(dataItems);
                if (_refreshDataCallback != null)
                {
                    await _refreshDataCallback();
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Ошибка при обработке полученного SMS: {ex.Message}");
        }
    }

    private async void OnDataChanged(object? sender, EventArgs e)
    {
        // Placeholder - callback handled by ViewModel
    }

    public async Task ProcessSmsDataAsync()
    {
        if (!await CheckPermissionsAsync())
        {
            await _uiService.ShowToastAsync("Разрешение на чтение SMS не предоставлено");
            return;
        }

        if (_appConfiguration?.Banks == null)
        {
            await _uiService.ShowToastAsync("Не настроены источники SMS");
            return;
        }

        try
        {
            var smsList = await _smsReader.GetAllSmsAsync(_appConfiguration.Banks);
            var dataItems = await _dataService.ParseSmsToDataItemsAsync(smsList, _appConfiguration.Banks);

            if (dataItems?.Any() == true)
            {
                await DatesRepositorio.AddDatas(dataItems);
            }

            await DatesRepositorio.SetDatasFromDB();
            if (_refreshDataCallback != null)
            {
                await _refreshDataCallback();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"ProcessSmsDataAsync Error: {ex}");
            await _uiService.ShowToastAsync($"Не удалось прочитать SMS: {ex.Message}");
        }
    }

    public async Task<bool> CheckPermissionsAsync()
    {
        var smsPermission = await _permissionService.CheckSmsPermissionAsync();
        var storageReadPermission = await _permissionService.CheckStorageReadPermissionAsync();
        var storageWritePermission = await _permissionService.CheckStorageWritePermissionAsync();

        if (smsPermission != PermissionStatus.Granted)
        {
            smsPermission = await _permissionService.RequestSmsPermissionAsync();
        }

        if (storageReadPermission != PermissionStatus.Granted)
        {
            storageReadPermission = await _permissionService.RequestStorageReadPermissionAsync();
        }

        if (storageWritePermission != PermissionStatus.Granted)
        {
            storageWritePermission = await _permissionService.RequestStorageWritePermissionAsync();
        }

        return smsPermission == PermissionStatus.Granted;
    }

    public void Dispose()
    {
        _smsReader.SmsReceived -= _smsReader_SmsReceived;
        _smsReader.StopListening();
    }

    public void SubscribeToSmsReceived(EventHandler<Sms> handler)
    {
        _smsReader.SmsReceived += handler;
    }
}
