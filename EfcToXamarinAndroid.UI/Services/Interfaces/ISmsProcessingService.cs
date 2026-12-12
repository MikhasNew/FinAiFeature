using PermissionStatus = EfcToXamarinAndroid.Core.Services.PermissionStatus;

namespace EfcToXamarinAndroid.Core.Services.Interfaces;

/// <summary>
/// Сервис обработки SMS: инициализация, прослушивание, проверка разрешений.
/// </summary>
public interface ISmsProcessingService
{
    /// <summary>
    /// Инициализирует сервис: запрашивает разрешения, загружает данные из БД,
    /// запускает прослушивание SMS.
    /// </summary>
    Task InitializeAsync(
        Func<Task> loadFinanceItemsCallback,
        Func<Task> refreshDataCallback,
        Action<EventHandler> onDataChangedSubscriber,
        Action<EventHandler<Sms>> onSmsReceivedSubscriber);

    /// <summary>Обрабатывает все существующие SMS из хранилища.</summary>
    Task ProcessSmsDataAsync();

    /// <summary>False on hosts without SMS access (Web server-local debug).</summary>
    bool SmsAvailable { get; }

    /// <summary>Items added by the last ProcessSmsDataAsync run.</summary>
    int LastProcessedCount { get; }

    /// <summary>Result of the most recent permission check.</summary>
    bool LastPermissionsGranted { get; }

    /// <summary>Проверяет и запрашивает необходимые разрешения платформы.</summary>
    Task<bool> CheckPermissionsAsync();

    /// <summary>Освобождает ресурсы и отписывается от событий.</summary>
    void Dispose();

    /// <summary>Подписывается на событие получения SMS.</summary>
    void SubscribeToSmsReceived(EventHandler<Sms> handler);
}
