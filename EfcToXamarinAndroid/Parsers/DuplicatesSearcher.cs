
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
            DuplicateItems = new List<DataItem>();
            foreach (var item in DataItems)
            {
                if (DuplicateItems.Contains(item))
                    continue;

                var duplicates = DataItems
                    .Where(x => x.Id != item.Id)
                    .Where(x => x.Sum == item.Sum || x.OldSum == item.Sum)
                    .Where(x => Math.Abs((item.Date - x.Date).TotalMinutes) <= SearchAccuracyByMinutes)
                    .ToList();

                if (duplicates.Count > 0)
                {
                    // Помечаем всю группу как потенциальные дубликаты
                    duplicates.ForEach(d => d.IsPotentialDuplicate = true);
                    item.IsPotentialDuplicate = true;

                    DuplicateItems.AddRange(duplicates);
                    DuplicateItems.Add(item);
                }
            }

            return DuplicateItems;
        }

        private void SelectDuplicate()
        {
            // Метод больше не нужен в таком виде, так как флаги ставятся в SearcDuplicates
        }
    }
}