using System;
using System.Collections.Generic;
using System.Linq;

namespace EfcToXamarinAndroid.Core.Services
{
    public enum ObligationReminderKind { Advance, Due, CatchUp }

    public sealed record ObligationReminderPlan(
        DateTime TriggerAt,
        bool IsOverdueCatchUp,
        int? InstallmentId,
        bool IsFlexible,
        ObligationReminderKind Kind = ObligationReminderKind.Due);

    /// <summary>
    /// Pure reminder planning (W2-21): advance (due−3d 09:00) + due (09:00)
    /// alarms, and an immediate catch-up when the due moment has already
    /// passed unpaid (overdue, or created due-today after 09:00).
    /// Android alarm scheduling consumes these plans.
    /// </summary>
    public static class ObligationReminderCalculator
    {
        public static IReadOnlyList<ObligationReminderPlan> PlanFor(DebtObligation obligation, DateTime now)
        {
            var plans = new List<ObligationReminderPlan>();
            if (obligation == null || obligation.IsArchived || obligation.OutstandingAmount <= 0)
                return plans;

            DateTime? due;
            int? installmentId = null;
            var flexible = obligation.RepaymentMethod == RepaymentMethod.Flexible;
            if (flexible)
            {
                due = obligation.FlexibleDueDate;
            }
            else
            {
                var next = obligation.Installments
                    .Where(x => !x.IsPaid)
                    .OrderBy(x => x.DueDate)
                    .FirstOrDefault();
                due = next?.DueDate;
                installmentId = next?.Id;
            }

            if (!due.HasValue) return plans;

            var dueTrigger = due.Value.Date.AddHours(9);
            var advanceTrigger = due.Value.Date.AddDays(-3).AddHours(9);

            if (dueTrigger <= now)
            {
                // Overdue (incl. due-today past 09:00): catch up immediately.
                plans.Add(new ObligationReminderPlan(now, IsOverdueCatchUp: true, installmentId, flexible, ObligationReminderKind.CatchUp));
                return plans;
            }

            if (advanceTrigger > now)
                plans.Add(new ObligationReminderPlan(advanceTrigger, IsOverdueCatchUp: false, installmentId, flexible, ObligationReminderKind.Advance));
            plans.Add(new ObligationReminderPlan(dueTrigger, IsOverdueCatchUp: false, installmentId, flexible, ObligationReminderKind.Due));
            return plans;
        }
    }
}
