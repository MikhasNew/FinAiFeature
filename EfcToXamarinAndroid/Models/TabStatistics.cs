using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EfcToXamarinAndroid.Core.Models
{
    public class TabStatistics
    {
        public int Count { get; set; }
        public decimal TotalSum { get; set; }
        public decimal AvgSum { get; set; }
        public decimal MaxSum { get; set; }
        public decimal MinSum { get; set; }

        public Dictionary<string, decimal> TopCategories { get; set; } = [];
        public Dictionary<int, int> MccStats { get; set; } = [];
    }

}
