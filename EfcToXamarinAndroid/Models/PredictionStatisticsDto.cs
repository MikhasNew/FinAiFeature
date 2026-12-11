using System;

namespace EfcToXamarinAndroid.Core.Models
{
    public class PredictionStatisticsDto
    {
        public decimal CurrentBalance { get; set; }
        /// <summary>Date of the balance-bearing item when balance came from an item (W2-18).</summary>
        public DateTime? BalanceAsOf { get; set; }
        public DateTime? PredictedIncomeDate { get; set; }
        public int DaysUntilIncome { get; set; }
        public decimal RecommendedDailyBudget { get; set; }
        public decimal ReservedAmount { get; set; } // Optional: user could define fixed costs
    }
}
