
using EfcToXamarinAndroid.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public class DuplicatesSearcher
    {
        public List<DataItem> DataItems { get; private set; }
        public List<DataItem> DuplicateItems { get; private set; }
        //  public List<DataItem> DuplicatedItems { get; private set; }
        public int SearchAccuracyByMinutes { get; set; } = 5;
        public DuplicatesSearcher(List<DataItem> dataItems)
        {
            DataItems = dataItems;
        }
        public List<DataItem> SearcDuplicates()
        {
            if (DataItems == null || DataItems.Count == 0) 
            {
                DuplicateItems = new List<DataItem>();
                return DuplicateItems;
            }

            var resultSet = new HashSet<DataItem>();
            
            // 1. Сортируем по дате для возможности использования скользящего окна
            var sorted = DataItems.OrderBy(x => x.Date).ToList();
            
            // 2. Проход по списку с использованием окна
            for (int i = 0; i < sorted.Count; i++)
            {
                var current = sorted[i];
                
                // Ищем дубликаты ВПЕРЕД по списку в пределах временного окна
                for (int j = i + 1; j < sorted.Count; j++)
                {
                    var next = sorted[j];
                    
                    // Если разница во времени больше допустимой - выходим из внутреннего цикла (разрыв окна)
                    var diffMinutes = (next.Date - current.Date).TotalMinutes;
                    if (diffMinutes > SearchAccuracyByMinutes)
                        break;
                    
                    // Проверяем совпадение по суммам (согласно исходной логике сопоставления)
                    bool isSumMatch = (next.Sum == current.Sum || next.OldSum == current.Sum || next.Sum == current.OldSum);

                    if (isSumMatch)
                    {
                        current.IsPotentialDuplicate = true;
                        next.IsPotentialDuplicate = true;

                        // Рассчитываем "вес" дубликата (от 0 до 1)
                        // 1.0 = совпадение секунда в секунду, 0.0 = на границе окна
                        double score = 1.0 - (diffMinutes / SearchAccuracyByMinutes);
                        if (score < 0) score = 0;

                        current.DuplicateScore = Math.Max(current.DuplicateScore, score);
                        next.DuplicateScore = Math.Max(next.DuplicateScore, score);
                        
                        resultSet.Add(current);
                        resultSet.Add(next);
                    }
                }
            }

            DuplicateItems = resultSet.ToList();
            return DuplicateItems;
        }

        private void SelectDuplicate()
        {
            // Метод больше не нужен в таком виде, так как флаги ставятся в SearcDuplicates
        }
    }
}