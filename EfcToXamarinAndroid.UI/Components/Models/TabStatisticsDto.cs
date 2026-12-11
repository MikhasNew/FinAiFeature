using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Models;

namespace EfcToXamarinAndroid.UI.Components.Models
{
    public class TabStatisticsDto
    {
        // 1. Основные метрики
        public decimal AverageCheck { get; set; }
        public decimal MaxSum { get; set; }
        public decimal MinSum { get; set; }

        // 2. График по дням (последние 7-30 дней или весь период)
        public double[] DailyChartData { get; set; } = Array.Empty<double>();
        public string[] DailyChartLabels { get; set; } = Array.Empty<string>();

        // 3. Топ категорий и проценты
        public List<CategoryStat> TopCategories { get; set; } = new();

        // 4. Аномалии (Топ 3 самых крупных операции)
        public List<FinanceItem> Anomalies { get; set; } = new();

        // Новые ключевые метрики для Слайда 1
        /// <summary>Чистый баланс за период (Доход - Расход)</summary>
        public decimal NetFlow { get; set; }

        /// <summary>Средний расход в день за прошедшие дни месяца</summary>
        public decimal AverageDailyExpense { get; set; }

        /// <summary>Расчетный ежедневный лимит трат (для выхода в ноль или достижения цели)</summary>
        public decimal CalculatedDailyLimit { get; set; }


        // Метрики для Слайда 2: Сравнение с прошлым месяцем
        public decimal LastMonthTotalExpense { get; set; }
        public decimal LastMonthTotalIncome { get; set; }

        /// <summary>Процент изменения расходов (Тек. месяц vs Прошлый месяц)</summary>
        public decimal ExpenseChangePercent
        {
            get
            {
                if (LastMonthTotalExpense == 0) return 0; // Избегаем деления на ноль
                return (TotalExpense - LastMonthTotalExpense) / LastMonthTotalExpense;
            }
        }

        /// <summary>Процент изменения доходов (Тек. месяц vs Прошлый месяц)</summary>
        public decimal IncomeChangePercent
        {
            get
            {
                if (LastMonthTotalIncome == 0) return 0;
                return (TotalIncome - LastMonthTotalIncome) / LastMonthTotalIncome;
            }
        }

        public decimal TotalIncome { get; set; }
        public decimal TotalExpense { get; set; }
        public decimal AverageExpenseCheck { get; set; }
    }
}
