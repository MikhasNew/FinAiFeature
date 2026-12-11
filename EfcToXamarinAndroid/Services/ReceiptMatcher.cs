using System;
using System.Collections.Generic;
using System.Linq;

namespace EfcToXamarinAndroid.Core.Services
{
    public enum MatchConfidence { None, Ambiguous, High }

    public sealed class ReceiptMatchResult
    {
        public DataItem? Match { get; }
        public MatchConfidence Confidence { get; }
        public ReceiptMatchResult(DataItem? match, MatchConfidence confidence)
        {
            Match = match;
            Confidence = confidence;
        }
    }

    /// <summary>
    /// Receipt → transaction matching (W2-11, decision §5.4): expense types only,
    /// same sum (±0.10), within 24h, closest-in-time wins. Auto-attach only on a
    /// single clear candidate; ambiguity is surfaced, never auto-attached.
    /// Note: DataItem has no currency field yet (deferred, §5.5), so a currency
    /// mismatch cannot be detected for typed items — receipt currency is kept
    /// on the Receipt itself for later processing.
    /// </summary>
    public static class ReceiptMatcher
    {
        public static ReceiptMatchResult SelectBestMatch(Receipt receipt, IReadOnlyList<DataItem> candidates)
        {
            var none = new ReceiptMatchResult(null, MatchConfidence.None);
            if (receipt == null || candidates == null) return none;
            if (receipt.ReceiptDate == default || receipt.TotalSum <= 0) return none;

            var eligible = candidates
                .Where(c => c.Receipt == null)
                .Where(c => c.OperacionTyp == OperacionTyps.OPLATA || c.OperacionTyp == OperacionTyps.NALICHNYE)
                .Where(c => Math.Abs(Math.Abs(c.Sum) - Math.Abs(receipt.TotalSum)) <= 0.10m)
                .Select(c => (Item: c, Diff: Math.Abs((c.Date - receipt.ReceiptDate).TotalMinutes)))
                .Where(x => x.Diff <= 24 * 60)
                .OrderBy(x => x.Diff)
                .ToList();

            if (eligible.Count == 0) return none;

            var best = eligible[0];
            if (eligible.Count == 1)
                return new ReceiptMatchResult(best.Item, MatchConfidence.High);

            var second = eligible[1];
            // Clear winner: nearest is at least 30 minutes closer than the runner-up.
            if (second.Diff - best.Diff > 30)
                return new ReceiptMatchResult(best.Item, MatchConfidence.High);

            return new ReceiptMatchResult(null, MatchConfidence.Ambiguous);
        }
    }
}
