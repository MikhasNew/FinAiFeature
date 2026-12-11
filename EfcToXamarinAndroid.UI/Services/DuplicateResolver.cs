using System;
using System.Collections.Generic;
using System.Linq;
using EfcToXamarinAndroid.Core;
using EfcToXamarinAndroid.Core.ViewModels;

namespace EfcToXamarinAndroid.Core.Services
{
    /// <summary>One previewable duplicate group (W2-20): keeper + candidates for deletion.</summary>
    public sealed class DuplicateGroup
    {
        public required List<DataItem> Items { get; init; }
        public required int KeeperId { get; init; }
        public required IReadOnlyList<int> DeleteIds { get; init; }
    }

    /// <summary>
    /// Strict duplicate grouping (W2-20, decision §5.7): same operation type,
    /// normalized merchant (description), same card, same sum (incl. OldSum),
    /// within a 5-minute window. Severity gates pairs by stored DuplicateScore.
    /// Keeper prefers user-edited items, then receipt-bearing, then QR-pending.
    /// </summary>
    public static class DuplicateResolver
    {
        public static List<DuplicateGroup> FindGroups(IReadOnlyList<DataItem> items, DuplicateSeverity severity)
        {
            var candidates = items
                .Where(x => x.IsPotentialDuplicate)
                .OrderBy(x => x.Date)
                .ToList();

            // Union-find over eligible pairs.
            var parent = candidates.ToDictionary(x => x.Id, x => x.Id);
            int Find(int id) => parent[id] == id ? id : parent[id] = Find(parent[id]);
            void Union(int a, int b)
            {
                var ra = Find(a); var rb = Find(b);
                if (ra != rb) parent[rb] = ra;
            }

            double Threshold(DuplicateSeverity s) => s switch
            {
                DuplicateSeverity.RedOnly => 0.8,
                DuplicateSeverity.RedAndOrange => 0.4,
                _ => 0.0
            };
            var threshold = Threshold(severity);

            for (var i = 0; i < candidates.Count; i++)
            {
                for (var j = i + 1; j < candidates.Count; j++)
                {
                    var a = candidates[i];
                    var b = candidates[j];
                    var diffMin = Math.Abs((b.Date - a.Date).TotalMinutes);
                    if (diffMin > 5) break;
                    if (!IsPair(a, b)) continue;
                    if (a.DuplicateScore < threshold || b.DuplicateScore < threshold) continue;
                    Union(a.Id, b.Id);
                }
            }

            return candidates
                .GroupBy(x => Find(x.Id))
                .Where(g => g.Count() > 1)
                .Select(g =>
                {
                    var groupItems = g.ToList();
                    var keeper = groupItems
                        .OrderByDescending(x => x.IsParent)                    // user-edited preferred
                        .ThenByDescending(x => x.Receipt != null)
                        .ThenByDescending(x => !string.IsNullOrEmpty(x.PendingQrCode))
                        .ThenByDescending(x => !string.IsNullOrEmpty(x.MccDeskription))
                        .ThenBy(x => x.Date)
                        .First();
                    return new DuplicateGroup
                    {
                        Items = groupItems,
                        KeeperId = keeper.Id,
                        DeleteIds = groupItems.Where(x => x.Id != keeper.Id).Select(x => x.Id).ToList()
                    };
                })
                .ToList();
        }

        private static bool IsPair(DataItem a, DataItem b)
        {
            if (a.OperacionTyp != b.OperacionTyp) return false;
            if (a.Karta != b.Karta) return false;
            if (!SameSum(a, b)) return false;
            return string.Equals(NormalizeMerchant(a.Descripton), NormalizeMerchant(b.Descripton), StringComparison.OrdinalIgnoreCase);
        }

        private static bool SameSum(DataItem a, DataItem b)
            => a.Sum == b.Sum || a.OldSum == b.Sum || b.OldSum == a.Sum || a.OldSum == b.OldSum && a.OldSum != 0;

        public static string NormalizeMerchant(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var parts = value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts);
        }
    }
}
