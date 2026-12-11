using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Serialization;
using Microsoft.EntityFrameworkCore;

namespace EfcToXamarinAndroid.Core.Services
{
    // ---------- DTO graph (no back-references, W2-13) ----------

    public class BackupItemDto
    {
        public int Id { get; set; }
        public long HashId { get; set; }
        public string? OperacionTyp { get; set; }
        public decimal Balance { get; set; }
        public decimal Sum { get; set; }
        public decimal OldSum { get; set; }
        public int Karta { get; set; }
        public string? Title { get; set; }
        public string? Descripton { get; set; }
        public int MCC { get; set; }
        public string? MccDeskription { get; set; }
        public DateTime Date { get; set; }
        public bool IsParent { get; set; }
        public int ParentId { get; set; }
        public string? UnreachableText { get; set; }
        public string? UnreachableOperacionTyp { get; set; }
        public string? SmsAdress { get; set; }
        public string? PendingQrCode { get; set; }
    }

    public class BackupReceiptItemDto
    {
        public string? Name { get; set; }
        public double Quantity { get; set; }
        public decimal Price { get; set; }
        public decimal Sum { get; set; }
        public string? Code { get; set; }
    }

    public class BackupReceiptDto
    {
        public int Id { get; set; }
        public int DataItemId { get; set; }
        public string? ShopName { get; set; }
        public string? ShopInn { get; set; }
        public string? Address { get; set; }
        public DateTime ReceiptDate { get; set; }
        public string? ReceiptDateString { get; set; }
        public decimal TotalSum { get; set; }
        public string? Currency { get; set; }
        public string? RegNumber { get; set; }
        public string? CardNumber { get; set; }
        public string? EripPayerNumber { get; set; }
        public string? OrderNumber { get; set; }
        public string? Subject { get; set; }
        public string? RawData { get; set; }
        public List<BackupReceiptItemDto> Items { get; set; } = new List<BackupReceiptItemDto>();
    }

    public class BackupInstallmentDto
    {
        public int Number { get; set; }
        public DateTime DueDate { get; set; }
        public decimal PrincipalAmount { get; set; }
        public decimal InterestAmount { get; set; }
        public decimal PaidPrincipal { get; set; }
        public decimal PaidInterest { get; set; }
    }

    public class BackupPaymentDto
    {
        public DateTime PaidAt { get; set; }
        public decimal Amount { get; set; }
        public decimal PrincipalAmount { get; set; }
        public decimal InterestAmount { get; set; }
        public string? Note { get; set; }
        public int? InstallmentNumber { get; set; }
        public decimal ExtraPrincipal { get; set; }
        public int? TransactionId { get; set; }
    }

    public class BackupObligationDto
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Type { get; set; }
        public string? Direction { get; set; }
        public string? Currency { get; set; }
        public decimal PrincipalAmount { get; set; }
        public decimal AnnualInterestRate { get; set; }
        public string? RepaymentMethod { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime? FirstPaymentDate { get; set; }
        public int? TermMonths { get; set; }
        public DateTime? FlexibleDueDate { get; set; }
        public string? Notes { get; set; }
        public bool IsArchived { get; set; }
        public List<BackupInstallmentDto> Installments { get; set; } = new List<BackupInstallmentDto>();
        public List<BackupPaymentDto> Payments { get; set; } = new List<BackupPaymentDto>();
    }

    public class BackupExport
    {
        public List<BackupItemDto> Items { get; set; } = new List<BackupItemDto>();
        public List<BackupReceiptDto> Receipts { get; set; } = new List<BackupReceiptDto>();
        public List<BackupObligationDto> Obligations { get; set; } = new List<BackupObligationDto>();
    }

    public sealed class BackupExportResult
    {
        public int Items { get; set; }
        public int Receipts { get; set; }
        public int Obligations { get; set; }
    }

    public sealed class BackupImportResult
    {
        public int ItemsTotal { get; set; }
        public int ItemsImported { get; set; }
        public int ReceiptsImported { get; set; }
        public int ObligationsImported { get; set; }
        public List<string> Errors { get; } = new List<string>();
    }

    /// <summary>
    /// Full-backup export/import (W2-13, decision §5.5): transactions,
    /// receipts (+items) and debt obligations via a flat DTO graph.
    /// Import zeroes all Ids and remaps references, inserts in chunks and
    /// reports honest imported/total counts. Legacy DataItem[] XML files
    /// are also accepted (Ids zeroed).
    /// </summary>
    public static class BackupService
    {
        public static async Task<BackupExportResult> ExportAsync(string dbPath, string xmlPath)
        {
            await Infrastructure.DatabaseMigrator.MigrateAsync(dbPath);
            var export = new BackupExport();

            await using (var ctx = new DataItemContext(dbPath))
            {
                var items = await ctx.Cats.AsNoTracking().ToListAsync();
                export.Items = items.Select(ToDto).ToList();

                var receipts = await ctx.Receipts.AsNoTracking().Include(r => r.Items).ToListAsync();
                export.Receipts = receipts.Select(ToDto).ToList();

                var obligations = await ctx.DebtObligations.AsNoTracking()
                    .Include(x => x.Installments).Include(x => x.Payments).ToListAsync();
                export.Obligations = obligations.Select(ToDto).ToList();
            }

            var serializer = new XmlSerializer(typeof(BackupExport));
            // FileMode.Create truncates: overwriting a longer file must not leave a tail (W2-13).
            using (var fs = new FileStream(xmlPath, FileMode.Create, FileAccess.Write))
            {
                serializer.Serialize(fs, export);
            }

            return new BackupExportResult
            {
                Items = export.Items.Count,
                Receipts = export.Receipts.Count,
                Obligations = export.Obligations.Count
            };
        }

        public static async Task<BackupImportResult> ImportAsync(string dbPath, string xmlPath)
        {
            var result = new BackupImportResult();
            var export = TryReadBackup(xmlPath);
            if (export == null)
            {
                var legacy = TryReadLegacy(xmlPath, result);
                if (legacy == null) return result;
                export = legacy;
            }

            result.ItemsTotal = export.Items.Count;
            await Infrastructure.DatabaseMigrator.MigrateAsync(dbPath);

            var idMap = new Dictionary<int, int>();
            await using (var ctx = new DataItemContext(dbPath))
            {
                foreach (var chunk in Chunk(export.Items, 500))
                {
                    try
                    {
                        var entities = chunk.Select(dto =>
                        {
                            var e = FromDto(dto, zeroParent: true);
                            return e;
                        }).ToList();
                        ctx.Cats.AddRange(entities);
                        await ctx.SaveChangesAsync();
                        for (var i = 0; i < chunk.Count; i++)
                            idMap[chunk[i].Id] = entities[i].Id;
                        result.ItemsImported += chunk.Count;
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"items chunk: {ex.Message}");
                        ctx.ChangeTracker.Clear();
                    }
                }

                // Second pass: restore split-child ParentId links.
                try
                {
                    var remapped = 0;
                    foreach (var dto in export.Items.Where(i => i.ParentId != 0))
                    {
                        if (!idMap.TryGetValue(dto.ParentId, out var newParent)) continue;
                        if (!idMap.TryGetValue(dto.Id, out var newId)) continue;
                        var entity = await ctx.Cats.SingleOrDefaultAsync(x => x.Id == newId);
                        if (entity != null) { entity.ParentId = newParent; remapped++; }
                    }
                    if (remapped > 0) await ctx.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"parent remap: {ex.Message}");
                    ctx.ChangeTracker.Clear();
                }

                // Receipts linked to remapped item Ids.
                foreach (var chunk in Chunk(export.Receipts, 500))
                {
                    try
                    {
                        var entities = new List<Receipt>();
                        foreach (var dto in chunk)
                        {
                            if (!idMap.TryGetValue(dto.DataItemId, out var newItemId)) continue;
                            entities.Add(FromDto(dto, newItemId));
                        }
                        if (entities.Count == 0) continue;
                        ctx.Receipts.AddRange(entities);
                        await ctx.SaveChangesAsync();
                        result.ReceiptsImported += entities.Count;
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"receipts chunk: {ex.Message}");
                        ctx.ChangeTracker.Clear();
                    }
                }

                // Obligations with installments, then payments remapped by Number.
                foreach (var dto in export.Obligations)
                {
                    try
                    {
                        var obligation = FromDto(dto);
                        ctx.DebtObligations.Add(obligation);
                        await ctx.SaveChangesAsync();

                        var byNumber = obligation.Installments.ToDictionary(i => i.Number);
                        foreach (var pdto in dto.Payments)
                        {
                            var payment = new DebtPayment
                            {
                                DebtObligationId = obligation.Id,
                                PaidAt = pdto.PaidAt,
                                Amount = pdto.Amount,
                                PrincipalAmount = pdto.PrincipalAmount,
                                InterestAmount = pdto.InterestAmount,
                                ExtraPrincipal = pdto.ExtraPrincipal,
                                TransactionId = pdto.TransactionId.HasValue && idMap.TryGetValue(pdto.TransactionId.Value, out var newTx) ? newTx : null,
                                Note = pdto.Note,
                                DebtInstallmentId = pdto.InstallmentNumber.HasValue && byNumber.TryGetValue(pdto.InstallmentNumber.Value, out var inst)
                                    ? inst.Id : null
                            };
                            ctx.DebtPayments.Add(payment);
                        }
                        if (dto.Payments.Count > 0) await ctx.SaveChangesAsync();
                        result.ObligationsImported++;
                    }
                    catch (Exception ex)
                    {
                        result.Errors.Add($"obligation '{dto.Name}': {ex.Message}");
                        ctx.ChangeTracker.Clear();
                    }
                }
            }

            return result;
        }

        private static IEnumerable<List<T>> Chunk<T>(List<T> source, int size)
        {
            for (var i = 0; i < source.Count; i += size)
                yield return source.Skip(i).Take(size).ToList();
        }

        private static BackupExport? TryReadBackup(string xmlPath)
        {
            try
            {
                var serializer = new XmlSerializer(typeof(BackupExport));
                using var fs = new FileStream(xmlPath, FileMode.Open, FileAccess.Read);
                return serializer.Deserialize(fs) as BackupExport;
            }
            catch { return null; }
        }

        private static BackupExport? TryReadLegacy(string xmlPath, BackupImportResult result)
        {
            try
            {
                var serializer = new XmlSerializer(typeof(DataItem[]));
                using var fs = new FileStream(xmlPath, FileMode.Open, FileAccess.Read);
                if (serializer.Deserialize(fs) is not DataItem[] items) return null;

                var export = new BackupExport();
                foreach (var item in items)
                {
                    export.Items.Add(ToDto(item));
                    if (item.Receipt != null)
                    {
                        var rdto = ToDto(item.Receipt);
                        rdto.DataItemId = item.Id;
                        export.Receipts.Add(rdto);
                    }
                }
                return export;
            }
            catch (Exception ex)
            {
                result.Errors.Add($"parse: {ex.Message}");
                return null;
            }
        }

        // ----- mapping -----

        private static BackupItemDto ToDto(DataItem item) => new()
        {
            Id = item.Id,
            HashId = item.HashId,
            OperacionTyp = item.OperacionTyp.ToString(),
            Balance = item.Balance,
            Sum = item.Sum,
            OldSum = item.OldSum,
            Karta = item.Karta,
            Title = item.Title,
            Descripton = item.Descripton,
            MCC = item.MCC,
            MccDeskription = item.MccDeskription,
            Date = item.Date,
            IsParent = item.IsParent,
            ParentId = item.ParentId,
            UnreachableText = item.UnreachableText,
            UnreachableOperacionTyp = item.UnreachableOperacionTyp,
            SmsAdress = item.SmsAdress,
            PendingQrCode = item.PendingQrCode
        };

        private static DataItem FromDto(BackupItemDto dto, bool zeroParent)
        {
            var type = Enum.TryParse<OperacionTyps>(dto.OperacionTyp, true, out var parsed)
                ? parsed : OperacionTyps.UNREACHABLE;
            return new DataItem
            {
                Id = 0, // zeroed on import (W2-13)
                HashId = dto.HashId,
                OperacionTyp = type,
                Balance = dto.Balance,
                Sum = dto.Sum,
                OldSum = dto.OldSum,
                Karta = dto.Karta,
                Title = dto.Title,
                Descripton = dto.Descripton,
                MCC = dto.MCC,
                MccDeskription = dto.MccDeskription,
                Date = dto.Date,
                IsParent = dto.IsParent,
                ParentId = zeroParent ? 0 : dto.ParentId,
                UnreachableText = dto.UnreachableText,
                UnreachableOperacionTyp = dto.UnreachableOperacionTyp,
                SmsAdress = dto.SmsAdress,
                PendingQrCode = dto.PendingQrCode
            };
        }

        private static BackupReceiptDto ToDto(Receipt receipt) => new()
        {
            Id = receipt.Id,
            DataItemId = receipt.DataItemId,
            ShopName = receipt.ShopName,
            ShopInn = receipt.ShopInn,
            Address = receipt.Address,
            ReceiptDate = receipt.ReceiptDate,
            ReceiptDateString = receipt.ReceiptDateString,
            TotalSum = receipt.TotalSum,
            Currency = receipt.Currency,
            RegNumber = receipt.RegNumber,
            CardNumber = receipt.CardNumber,
            EripPayerNumber = receipt.EripPayerNumber,
            OrderNumber = receipt.OrderNumber,
            Subject = receipt.Subject,
            RawData = receipt.RawData,
            Items = (receipt.Items ?? new List<ReceiptItem>()).Select(i => new BackupReceiptItemDto
            {
                Name = i.Name, Quantity = i.Quantity, Price = i.Price, Sum = i.Sum, Code = i.Code
            }).ToList()
        };

        private static Receipt FromDto(BackupReceiptDto dto, int newDataItemId) => new()
        {
            Id = 0,
            DataItemId = newDataItemId,
            ShopName = dto.ShopName,
            ShopInn = dto.ShopInn,
            Address = dto.Address,
            ReceiptDate = dto.ReceiptDate,
            ReceiptDateString = dto.ReceiptDateString,
            TotalSum = dto.TotalSum,
            Currency = dto.Currency,
            RegNumber = dto.RegNumber,
            CardNumber = dto.CardNumber,
            EripPayerNumber = dto.EripPayerNumber,
            OrderNumber = dto.OrderNumber,
            Subject = dto.Subject,
            RawData = dto.RawData,
            Items = dto.Items.Select(i => new ReceiptItem
            {
                Id = 0, Name = i.Name, Quantity = i.Quantity, Price = i.Price, Sum = i.Sum, Code = i.Code
            }).ToList()
        };

        private static BackupObligationDto ToDto(DebtObligation o) => new()
        {
            Id = o.Id,
            Name = o.Name,
            Type = o.Type.ToString(),
            Direction = o.Direction.ToString(),
            Currency = o.Currency,
            PrincipalAmount = o.PrincipalAmount,
            AnnualInterestRate = o.AnnualInterestRate,
            RepaymentMethod = o.RepaymentMethod.ToString(),
            StartDate = o.StartDate,
            FirstPaymentDate = o.FirstPaymentDate,
            TermMonths = o.TermMonths,
            FlexibleDueDate = o.FlexibleDueDate,
            Notes = o.Notes,
            IsArchived = o.IsArchived,
            Installments = o.Installments.Select(i => new BackupInstallmentDto
            {
                Number = i.Number, DueDate = i.DueDate, PrincipalAmount = i.PrincipalAmount,
                InterestAmount = i.InterestAmount, PaidPrincipal = i.PaidPrincipal, PaidInterest = i.PaidInterest
            }).ToList(),
            Payments = o.Payments.Select(p => new BackupPaymentDto
            {
                PaidAt = p.PaidAt, Amount = p.Amount, PrincipalAmount = p.PrincipalAmount,
                InterestAmount = p.InterestAmount, Note = p.Note,
                ExtraPrincipal = p.ExtraPrincipal, TransactionId = p.TransactionId,
                InstallmentNumber = p.DebtInstallmentId.HasValue
                    ? o.Installments.FirstOrDefault(i => i.Id == p.DebtInstallmentId.Value)?.Number : null
            }).ToList()
        };

        private static DebtObligation FromDto(BackupObligationDto dto) => new()
        {
            Id = 0,
            Name = dto.Name ?? "Obligation",
            Type = Enum.TryParse<ObligationType>(dto.Type, true, out var t) ? t : ObligationType.Credit,
            Direction = Enum.TryParse<ObligationDirection>(dto.Direction, true, out var d) ? d : ObligationDirection.IRepay,
            Currency = dto.Currency,
            PrincipalAmount = dto.PrincipalAmount,
            AnnualInterestRate = dto.AnnualInterestRate,
            RepaymentMethod = Enum.TryParse<RepaymentMethod>(dto.RepaymentMethod, true, out var r) ? r : RepaymentMethod.Flexible,
            StartDate = dto.StartDate,
            FirstPaymentDate = dto.FirstPaymentDate,
            TermMonths = dto.TermMonths,
            FlexibleDueDate = dto.FlexibleDueDate,
            Notes = dto.Notes,
            IsArchived = dto.IsArchived,
            Installments = dto.Installments.Select(i => new DebtInstallment
            {
                Id = 0, Number = i.Number, DueDate = i.DueDate, PrincipalAmount = i.PrincipalAmount,
                InterestAmount = i.InterestAmount, PaidPrincipal = i.PaidPrincipal, PaidInterest = i.PaidInterest
            }).ToList(),
            Payments = new List<DebtPayment>()
        };
    }
}
