using EfcToXamarinAndroid.Core;

namespace EfcToXamarinAndroid.UI.Services;

public interface IObligationReminderService
{
    Task RescheduleAsync(IReadOnlyCollection<DebtObligation> obligations);
}

public sealed class NoOpObligationReminderService : IObligationReminderService
{
    public Task RescheduleAsync(IReadOnlyCollection<DebtObligation> obligations) => Task.CompletedTask;
}
