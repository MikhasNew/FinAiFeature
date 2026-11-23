using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.UI.Services;
using Microsoft.Maui.ApplicationModel;
using Microsoft.EntityFrameworkCore;

namespace MauiAppWithMudBlazor.Platforms.Android.Services;

public sealed class AndroidObligationReminderService : IObligationReminderService
{
    private const int PermissionRequestCode = 4512;
    private static bool _permissionRequestIssued;
    private readonly Context _context;

    public AndroidObligationReminderService(Context context)
    {
        _context = context.ApplicationContext ?? context;
    }

    public Task RescheduleAsync(IReadOnlyCollection<DebtObligation> obligations)
    {
        if (HasUpcomingPayment(obligations))
            RequestNotificationPermissionIfNeeded();
        Schedule(_context, obligations);
        return Task.CompletedTask;
    }

    private static bool HasUpcomingPayment(IEnumerable<DebtObligation> obligations) =>
        obligations.Any(obligation =>
        {
            if (obligation.IsArchived || obligation.OutstandingAmount <= 0)
                return false;

            var dueDate = obligation.RepaymentMethod == RepaymentMethod.Flexible
                ? obligation.FlexibleDueDate
                : obligation.Installments
                    .Where(x => !x.IsPaid && x.DueDate.Date.AddHours(9) > DateTime.Now)
                    .OrderBy(x => x.DueDate)
                    .Select(x => (DateTime?)x.DueDate)
                    .FirstOrDefault();
            return dueDate.HasValue && dueDate.Value.Date.AddHours(9) > DateTime.Now;
        });

    internal static void Schedule(Context context, IReadOnlyCollection<DebtObligation> obligations)
    {
        var applicationContext = context.ApplicationContext ?? context;
        var alarmManager = applicationContext.GetSystemService(Context.AlarmService) as AlarmManager
            ?? throw new InvalidOperationException("Android alarm service is unavailable.");
        var preferences = applicationContext.GetSharedPreferences("ObligationReminders", FileCreationMode.Private)
            ?? throw new InvalidOperationException("Reminder preferences are unavailable.");
        var scheduledIds = new List<int>();
        var previousIds = (preferences.GetString("AlarmIds", string.Empty) ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries);

        foreach (var value in previousIds)
        {
            if (!int.TryParse(value, out var previousId))
                continue;

            var oldIntent = PendingIntent.GetBroadcast(
                applicationContext,
                previousId,
                new Intent(applicationContext, typeof(ObligationAlarmReceiver)),
                PendingIntentFlags.NoCreate | PendingIntentFlags.Immutable);
            if (oldIntent == null)
                continue;

            alarmManager.Cancel(oldIntent);
            oldIntent.Cancel();
        }

        foreach (var obligation in obligations.Where(x => !x.IsArchived && x.OutstandingAmount > 0))
        {
            if (obligation.RepaymentMethod == RepaymentMethod.Flexible)
            {
                if (obligation.FlexibleDueDate.HasValue)
                    SchedulePair(applicationContext, alarmManager, obligation.FlexibleDueDate.Value,
                        FlexibleNotificationId(obligation.Id, true),
                        FlexibleNotificationId(obligation.Id, false), scheduledIds);
                continue;
            }

            var installment = obligation.Installments
                .Where(x => !x.IsPaid && x.DueDate.Date.AddHours(9) > DateTime.Now)
                .OrderBy(x => x.DueDate)
                .FirstOrDefault();
            if (installment != null)
            {
                SchedulePair(applicationContext, alarmManager, installment.DueDate,
                    InstallmentNotificationId(installment.Id, true),
                    InstallmentNotificationId(installment.Id, false), scheduledIds);
            }
        }

        var editor = preferences.Edit()
            ?? throw new InvalidOperationException("Unable to update reminder preferences.");
        editor.PutString("AlarmIds", string.Join(",", scheduledIds));
        editor.Apply();
    }

    private static void SchedulePair(
        Context context,
        AlarmManager alarmManager,
        DateTime dueDate,
        int advanceId,
        int dueId,
        ICollection<int> scheduledIds)
    {
        ScheduleOne(context, alarmManager, dueDate.Date.AddDays(-3).AddHours(9), advanceId, false, scheduledIds);
        ScheduleOne(context, alarmManager, dueDate.Date.AddHours(9), dueId, true, scheduledIds);
    }

    private static void ScheduleOne(
        Context context,
        AlarmManager alarmManager,
        DateTime triggerAt,
        int notificationId,
        bool dueToday,
        ICollection<int> scheduledIds)
    {
        var localTrigger = DateTime.SpecifyKind(triggerAt, DateTimeKind.Local);
        if (localTrigger <= DateTime.Now)
            return;

        var intent = new Intent(context, typeof(ObligationAlarmReceiver));
        intent.PutExtra("notificationId", notificationId);
        intent.PutExtra("dueToday", dueToday);
        var pendingIntent = PendingIntent.GetBroadcast(
            context,
            notificationId,
            intent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            ?? throw new InvalidOperationException("Unable to create the reminder alarm.");

        alarmManager.SetAndAllowWhileIdle(
            AlarmType.RtcWakeup,
            new DateTimeOffset(localTrigger).ToUnixTimeMilliseconds(),
            pendingIntent);
        scheduledIds.Add(notificationId);
    }

    private void RequestNotificationPermissionIfNeeded()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33) ||
            _context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) == Permission.Granted ||
            _permissionRequestIssued)
            return;

        var activity = Platform.CurrentActivity;
        if (activity == null)
            return;

        _permissionRequestIssued = true;
        activity.RequestPermissions(new[] { global::Android.Manifest.Permission.PostNotifications }, PermissionRequestCode);
    }

    private static int InstallmentNotificationId(int installmentId, bool advance) =>
        unchecked(installmentId * 2 + (advance ? 1 : 0));

    private static int FlexibleNotificationId(int obligationId, bool advance) =>
        unchecked(-(obligationId * 2 + (advance ? 1 : 0) + 1));
}

[BroadcastReceiver(Enabled = true, Exported = false)]
public sealed class ObligationAlarmReceiver : BroadcastReceiver
{
    private const string ChannelId = "obligation-reminders";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null || intent == null)
            return;

        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            context.CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RescheduleAfterReminder(context);
            return;
        }

        var manager = context.GetSystemService(Context.NotificationService) as NotificationManager;
        if (manager == null)
            return;

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            manager.CreateNotificationChannel(new NotificationChannel(
                ChannelId,
                "Напоминания об обязательствах",
                NotificationImportance.Default));
        }

        var notificationId = intent.GetIntExtra("notificationId", 0);
        var dueToday = intent.GetBooleanExtra("dueToday", false);
        var openAppIntent = new Intent(context, typeof(MainActivity));
        openAppIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var contentIntent = PendingIntent.GetActivity(
            context,
            notificationId,
            openAppIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        Notification.Builder builder;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            builder = new Notification.Builder(context, ChannelId);
        }
        else
        {
#pragma warning disable CA1416, CA1422
            builder = new Notification.Builder(context);
#pragma warning restore CA1416, CA1422
        }
        var notification = builder
            .SetSmallIcon(global::Android.Resource.Drawable.IcDialogInfo)
            .SetContentTitle("FinAi")
            .SetContentText(dueToday
                ? "Сегодня срок платежа по обязательству."
                : "Через 3 дня срок платежа по обязательству.")
            .SetContentIntent(contentIntent)
            .SetAutoCancel(true)
            .Build();

        manager.Notify(notificationId, notification);
        RescheduleAfterReminder(context);
    }

    private void RescheduleAfterReminder(Context context)
    {
        var applicationContext = context.ApplicationContext ?? context;
        var pendingResult = GoAsync()
            ?? throw new InvalidOperationException("Unable to continue reminder scheduling.");
        _ = Task.Run(async () =>
        {
            try
            {
                await using var db = new DataItemContext(EfcToXamarinAndroid.Core.Repository.DatesRepositorio.DbFullPath);
                var obligations = await db.DebtObligations
                    .AsNoTracking()
                    .Include(x => x.Installments)
                    .Include(x => x.Payments)
                    .Where(x => !x.IsArchived)
                    .ToListAsync();
                AndroidObligationReminderService.Schedule(applicationContext, obligations);
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("ObligationReminders", $"Reschedule failed ({ex.GetType().Name}).");
            }
            finally
            {
                pendingResult.Finish();
            }
        });
    }
}

[BroadcastReceiver(Enabled = true, Exported = true)]
[IntentFilter(new[] { "android.intent.action.BOOT_COMPLETED", "android.intent.action.MY_PACKAGE_REPLACED" })]
public sealed class ObligationReminderBootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null)
            return;

        var applicationContext = context.ApplicationContext ?? context;
        var pendingResult = GoAsync()
            ?? throw new InvalidOperationException("Unable to complete reminder restoration asynchronously.");
        _ = Task.Run(async () =>
        {
            try
            {
                await using var db = new DataItemContext(EfcToXamarinAndroid.Core.Repository.DatesRepositorio.DbFullPath);
                var obligations = await db.DebtObligations
                    .AsNoTracking()
                    .Include(x => x.Installments)
                    .Include(x => x.Payments)
                    .Where(x => !x.IsArchived)
                    .ToListAsync();
                AndroidObligationReminderService.Schedule(applicationContext, obligations);
            }
            catch (Exception ex)
            {
                global::Android.Util.Log.Error("ObligationReminders", $"Restore failed ({ex.GetType().Name}).");
            }
            finally
            {
                pendingResult.Finish();
            }
        });
    }
}
