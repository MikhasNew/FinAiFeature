using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using EfcToXamarinAndroid.Core.Diagnostics;
using EfcToXamarinAndroid.Core.Repository;

namespace EfcToXamarinAndroid.Core.Services
{
    public sealed class ReceiptProcessingResult
    {
        public int Total { get; set; }
        public int Matched { get; set; }
        public int Created { get; set; }
        public int Skipped { get; set; }
        public int NeedsReview { get; set; }
    }

    public class ReceiptProcessor
    {
        private readonly IAppLogger? _logger;

        public ReceiptProcessor(IAppLogger? logger = null)
        {
            _logger = logger;
        }

        public async Task<ReceiptProcessingResult> ProcessReceiptsAsync(List<Receipt> receipts)
        {
            var result = new ReceiptProcessingResult { Total = receipts?.Count ?? 0 };
            Console.WriteLine($"[ReceiptProcessor] Starting processing {result.Total} receipts...");
            if (receipts == null || !receipts.Any()) return result;

            using var scope = _logger?.BeginCorrelation("receipts");
            var newItemsToAdd = new List<DataItem>();

            _logger?.Breadcrumb("receipts.process", new Dictionary<string, object?>
            {
                ["count"] = receipts.Count
            });

            try
            {
                using (var context = new DataItemContext(DatesRepositorio.DbFullPath))
                {
                    // Candidates without a receipt, tracked so links persist (W2-11).
                    var candidates = await context.Cats
                        .Where(x => x.Receipt == null)
                        .ToListAsync();

                    foreach (var receipt in receipts)
                    {
                        Console.WriteLine($"[ReceiptProcessor] Processing receipt: {receipt.ShopName}, Sum: {receipt.TotalSum}, Date: {receipt.ReceiptDate}");

                        var receiptSum = receipt.TotalSum;
                        if (receiptSum == 0 && receipt.Items != null && receipt.Items.Any())
                        {
                            receiptSum = receipt.Items.Sum(x => x.Sum);
                            receipt.TotalSum = receiptSum;
                        }

                        if (receiptSum == 0 || receipt.ReceiptDate == default)
                        {
                            // Dateless/empty receipts are quarantined, never year-0001 items (W2-11).
                            Console.WriteLine($"[ReceiptProcessor] Skipping empty/dateless receipt.");
                            result.Skipped++;
                            continue;
                        }

                        var match = ReceiptMatcher.SelectBestMatch(receipt, candidates);

                        if (match.Confidence == MatchConfidence.High && match.Match != null)
                        {
                            Console.WriteLine($"[ReceiptProcessor] MATCH FOUND! ID: {match.Match.Id}");
                            result.Matched++;
                            match.Match.Receipt = receipt;
                            candidates.Remove(match.Match); // one transaction, one receipt
                        }
                        else if (match.Confidence == MatchConfidence.Ambiguous)
                        {
                            // Low-confidence: do NOT auto-attach; needs user review (§5.4).
                            Console.WriteLine($"[ReceiptProcessor] AMBIGUOUS match for receipt sum {receiptSum}; needs review.");
                            result.NeedsReview++;
                            _logger?.LogWarning("Receipts.AmbiguousMatch", "Receipt match ambiguous; not auto-attached", null,
                                new Dictionary<string, object?> { ["sum"] = receiptSum, ["date"] = receipt.ReceiptDate });
                        }
                        else
                        {
                            Console.WriteLine($"[ReceiptProcessor] NO MATCH. Preparing new DataItem for AddDatas.");

                            DataItem newItem = new DataItem(OperacionTyps.OPLATA, receipt.ReceiptDate);
                            newItem.Sum = receiptSum;
                            newItem.OperacionTyp = OperacionTyps.OPLATA;
                            newItem.Descripton = receipt.ShopName ?? "Receipt";
                            newItem.Receipt = receipt;
                            newItem.IsNewDataItem = true;

                            newItemsToAdd.Add(newItem);
                            candidates.Add(newItem);
                            result.Created++;
                        }
                    }

                    if (context.ChangeTracker.HasChanges())
                    {
                        Console.WriteLine($"[ReceiptProcessor] Saving updates to existing transactions...");
                        await context.SaveChangesAsync();
                        Console.WriteLine($"[ReceiptProcessor] Updates saved.");
                    }
                }

                if (newItemsToAdd.Count > 0)
                {
                    Console.WriteLine($"[ReceiptProcessor] Sending {newItemsToAdd.Count} new items to DatesRepositorio.AddDatas...");
                    var added = await DatesRepositorio.AddDatas(newItemsToAdd);
                    if (!added)
                    {
                        _logger?.LogError("Receipts.AddFailed", "AddDatas failed for receipt items", null,
                            new Dictionary<string, object?> { ["count"] = newItemsToAdd.Count });
                    }
                    Console.WriteLine($"[ReceiptProcessor] New items processed.");
                }

                await DatesRepositorio.SetDatasFromDB();

                _logger?.LogInfo("Receipts.Processed", "Receipts processed", new Dictionary<string, object?>
                {
                    ["total"] = result.Total,
                    ["matched"] = result.Matched,
                    ["created"] = result.Created,
                    ["skipped"] = result.Skipped,
                    ["needsReview"] = result.NeedsReview
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[ReceiptProcessor] CRITICAL ERROR: {ex}");
                _logger?.LogError("Receipts.ProcessFailed", ex, "Receipt processing failed",
                    new Dictionary<string, object?> { ["total"] = receipts.Count });
                throw;
            }

            return result;
        }
    }
}
