using EfcToXamarinAndroid.Core.Configs.ManagerCore;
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

    public SmsProcessingService(
        ISmsReader smsReader,
        IPermissionService permissionService,
        IDataService dataService,
        IUIService uiService,
        AppConfiguration appConfiguration)
    {
        _smsReader = smsReader;
        _permissionService = permissionService;
        _dataService = dataService;
        _uiService = uiService;
        _appConfiguration = appConfiguration;
    }

    public async Task InitializeAsync(
        Func<Task> loadFinanceItemsCallback,
        Func<Task> refreshDataCallback,
        Action<EventHandler> onDataChangedSubscriber,
        Action<EventHandler<Sms>> onSmsReceivedSubscriber)
    {
        try
        {
            onSmsReceivedSubscriber(_smsReader_SmsReceived);

            // Запрашиваем разрешения уровня платформы
            await CheckPermissionsAsync();

            // Инициализация БД и загрузка данных
            await DatesRepositorio.SetDatasFromDB();

            // Первичное сканирование SMS (если есть конфигурация)
            if (_appConfiguration?.Banks != null)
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
        var smsList = await _smsReader.GetAllSmsAsync(_appConfiguration.Banks);
        var dataItems = await _dataService.ParseSmsToDataItemsAsync(smsList, _appConfiguration.Banks);

        if (dataItems?.Any() == true)
        {
            await DatesRepositorio.AddDatas(dataItems);
        }
    }

    public async Task<bool> CheckPermissionsAsync()
    {
        var smsPermission = await _permissionService.CheckSmsPermissionAsync();
        var storageReadPermission = await _permissionService.CheckStorageReadPermissionAsync();
        var storageWritePermission = await _permissionService.CheckStorageWritePermissionAsync();

        if (smsPermission != PermissionStatus.Granted)
        {
            await _permissionService.RequestSmsPermissionAsync();
        }

        if (storageReadPermission != PermissionStatus.Granted)
        {
            await _permissionService.RequestStorageReadPermissionAsync();
        }

        if (storageWritePermission != PermissionStatus.Granted)
        {
            await _permissionService.RequestStorageWritePermissionAsync();
        }

        return smsPermission == PermissionStatus.Granted &&
               storageReadPermission == PermissionStatus.Granted &&
               storageWritePermission == PermissionStatus.Granted;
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
