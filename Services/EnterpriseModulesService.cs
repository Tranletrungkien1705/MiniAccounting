using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record CashBookLineDto(DateTime Date, string EntryNo, string RefNo, string Description, decimal Receipt, decimal Payment, decimal RunningBalance, string AccountCode);
public record CashBankBookResult(BankAccount Account, DateTime From, DateTime To, decimal OpeningBalance, decimal TotalReceipts, decimal TotalPayments, decimal ClosingBalance, List<CashBookLineDto> BookLines, List<BankStatementLine> BankFeedLines);
public record BankFeedRowInput(DateTime? TxnDate, string RefNo, string? CounterpartyName, string Description, decimal Inflow, decimal Outflow);
public record BankFeedImportResult(int Added, int SkippedDuplicates, int AutoMatched);

public record FxRevalPreviewRow(int BalanceId, string AccountCode, string AccountName, string PartnerCode, string PartnerName, string CurrencyCode, bool IsAssetSide, decimal ForeignAmount, decimal BookRate, decimal ClosingRate, decimal BookVnd, decimal RevaluedVnd, decimal DiffVnd, decimal GainOrLossVnd, string LastRevaluedPeriod);
public record FxRevalResult(string PeriodCode, decimal TotalGain, decimal TotalLoss, decimal NetGainOrLoss, List<FxRevalPreviewRow> Items);

public record CostCenterBudgetRow(int CostCenterId, string Code, string Name, string Category, string? ManagerName, decimal MonthlyBudget, decimal Revenue, decimal Cogs, decimal SellingExpense, decimal AdminExpense, decimal ActualSpend, decimal BudgetVariance, decimal BudgetUsedPct, decimal NetProfit, decimal NetMarginPct, bool OverBudget);
public record CostCenterBudgetReport(DateTime From, DateTime To, decimal TotalBudget, decimal TotalActualSpend, decimal TotalRevenue, decimal TotalNetProfit, List<CostCenterBudgetRow> Channels);

public record CashFlowLineDto(string Code, string Label, string Section, string ContraAccounts, decimal Amount, bool IsSubtotal = false);
public record CashForecastWeekDto(int WeekNo, string WeekLabel, DateTime StartDate, DateTime EndDate, decimal OpeningCash, decimal ExpectedInflow, decimal ExpectedOutflow, decimal ClosingCash);
public record CashFlowStatementResult(DateTime From, DateTime To, decimal OpeningCash, decimal Cfo, decimal Cfi, decimal Cff, decimal NetCashFlow, decimal ClosingCash, decimal BalanceSheetCash, bool IsReconciled, List<CashFlowLineDto> Lines, decimal CurrentRatio, decimal QuickRatio, decimal Dso, decimal Dpo, decimal Dio, decimal CashConversionCycle, List<CashForecastWeekDto> Forecast13Weeks);

public record ControlTowerCheckRow(string Code, string Title, decimal GlBalance, decimal SubLedgerBalance, decimal Variance, string Status, string Detail);
public record ControlTowerResult(decimal GlAr131, decimal SubAr, decimal GlAp331, decimal SubAp, decimal GlCash111112, decimal SubCash, decimal Tt78Revenue, decimal GlSales5113331, int PendingDraftEntries, int FailedInboxCount, List<ControlTowerCheckRow> Checks, List<IntegrationInboxEvent> RecentEvents);

public record BankCreditWebhookReq(
    string? EventId = null,
    int? BankAccountId = null,
    string? BankCode = null,
    string? AccountNumber = null,
    string? RefNo = null,
    DateTime? TxnDate = null,
    decimal Amount = 0m,
    string? Description = null,
    string? CounterpartyName = null,
    string? SourceApp = null,
    string? Actor = null);

public record BankAutoClearResult(
    bool Matched,
    bool IdempotentHit,
    string EventId,
    string RefNo,
    decimal WebhookAmount,
    decimal ClearedAmount,
    string? ExtractedInvoiceCode,
    string? MatchedRuleCode,
    string? MatchedRuleName,
    int? InvoiceId,
    string? InvoiceNo,
    string? PartnerName,
    int? JournalEntryId,
    string? EntryNo,
    string? AllocationNo,
    int? BankStatementLineId,
    string Status,
    string Message);

public record ArDunningBatchReq(
    List<int>? ScheduleIds = null,
    List<int>? InvoiceIds = null,
    string? AgingBucket = null,
    int? MinDaysOverdue = null,
    string? Channel = null,
    int? BankAccountId = null,
    string? Note = null,
    string? Actor = null);

public record ArDunningScheduleOverview(
    List<ArDunningSchedule> Items,
    int TotalCount,
    decimal TotalRemaining,
    decimal OverdueRemaining,
    int Over30Count,
    int SentSchedulesCount);

public record ArDunningBatchItemResult(
    int ScheduleId,
    string ScheduleCode,
    int? InvoiceId,
    string InvoiceNo,
    string PartnerName,
    string AgingBucket,
    int DaysOverdue,
    decimal RemainingAmount,
    int StageLevel,
    string EscalationStage,
    string Channel,
    string VietQrUrl,
    string VietQrPayload,
    string Status);

public record ArDunningBatchResult(
    string BatchRef,
    int SentCount,
    decimal TotalAmount,
    string Channel,
    DateTime SentAt,
    List<ArDunningBatchItemResult> Items,
    string Message);

public interface IEnterpriseModulesService
{
    // Bank Accounts, Cash Book S07/S08 & Bank Feed
    Task<PagedResult<BankAccount>> QueryBankAccountsAsync(string? kind, string? search, int page, int pageSize);
    Task<BankAccount> SaveBankAccountAsync(BankAccount input);
    Task DeleteBankAccountAsync(int id);
    Task<CashBankBookResult> GetCashBankBookAsync(int? bankAccountId, DateTime? from, DateTime? to);
    Task<BankFeedImportResult> ImportBankFeedAsync(int bankAccountId, List<BankFeedRowInput> rows, string actor);
    Task<BankStatementLine> MatchBankFeedLineAsync(int lineId, int? invoiceId, string actor);

    // Fixed Assets TSCĐ & Depreciation TT45
    Task<PagedResult<FixedAsset>> QueryFixedAssetsAsync(string? group, string? status, string? search, int page, int pageSize);
    Task<FixedAsset> SaveFixedAssetAsync(FixedAsset input);
    Task DeleteFixedAssetAsync(int id);
    Task<FixedAsset> DisposeFixedAssetAsync(int id, decimal proceeds, DateTime? disposeDate, string actor);
    Task<List<DepreciationRun>> GetDepreciationRunsAsync();
    Task<DepreciationRun> ExecuteMonthlyDepreciationAsync(string periodCode, string actor);

    // Multi-Currency & FX Revaluation TK 413
    Task<PagedResult<CurrencyRate>> QueryCurrencyRatesAsync(string? search, int page, int pageSize);
    Task<CurrencyRate> SaveCurrencyRateAsync(CurrencyRate input);
    Task DeleteCurrencyRateAsync(int id);
    Task<FxRevalResult> GetFxRevaluationPreviewAsync(string? periodCode);
    Task<JournalEntry> ExecuteFxRevaluationAsync(string periodCode, string actor);

    // Cost Center Budget vs Actuals & Multi-Channel P&L
    Task<CostCenterBudgetReport> GetCostCenterBudgetBiAsync(DateTime? from, DateTime? to);

    // Cash Flow Statement B03-DN & 13-Week Forecast
    Task<CashFlowStatementResult> GetCashFlowStatementAsync(DateTime? from, DateTime? to);

    // Tax Codes, Declarations 01/GTGT, Opening Balances, Items, Templates & Control Tower
    Task<PagedResult<TaxCodeConfig>> QueryTaxCodesAsync(string? search, int page, int pageSize);
    Task<TaxCodeConfig> SaveTaxCodeAsync(TaxCodeConfig input);
    Task DeleteTaxCodeAsync(int id);

    Task<List<TaxDeclaration>> GetTaxDeclarationsAsync();
    Task<TaxDeclaration> GenerateTaxDeclarationAsync(string formCode, string periodCode, decimal carryPrev22, string actor);
    Task<TaxDeclaration> SubmitTaxDeclarationAsync(int id, string actor);

    Task<PagedResult<OpeningBalance>> QueryOpeningBalancesAsync(int? year, string? search, int page, int pageSize);
    Task<OpeningBalance> SaveOpeningBalanceAsync(OpeningBalance input);
    Task DeleteOpeningBalanceAsync(int id);

    Task<PagedResult<AccountingItem>> QueryItemsAsync(string? search, int page, int pageSize);
    Task<AccountingItem> SaveItemAsync(AccountingItem input);
    Task DeleteItemAsync(int id);

    Task<PagedResult<PostingTemplate>> QueryPostingTemplatesAsync(string? search, int page, int pageSize);
    Task<PostingTemplate> SavePostingTemplateAsync(PostingTemplate input);
    Task DeletePostingTemplateAsync(int id);

    Task<ControlTowerResult> GetControlTowerAsync();
    Task<IntegrationInboxEvent> IngestIntegrationEventAsync(IntegrationInboxEvent input);

    // Bank Auto-Clearing Rules & VietQR Webhook Gạch nợ 112/131
    Task<PagedResult<BankAutoClearingRule>> QueryBankAutoClearingRulesAsync(string? search, int page, int pageSize);
    Task<BankAutoClearingRule> SaveBankAutoClearingRuleAsync(BankAutoClearingRule input);
    Task DeleteBankAutoClearingRuleAsync(int id);
    Task<BankAutoClearResult> ProcessBankCreditAutoClearAsync(BankCreditWebhookReq req, string actor);

    // AR Aging Dunning Schedules & Batch VietQR Dispatch
    Task<ArDunningScheduleOverview> GetArDunningSchedulesAsync(string? bucket, string? status, string? search);
    Task<ArDunningBatchResult> SendArDunningBatchAsync(ArDunningBatchReq req, string actor);
}

public class EnterpriseModulesService(AppDbContext db, IAccountingService acc) : IEnterpriseModulesService
{
    private static bool IsEffective(JournalEntry e)
        => string.IsNullOrEmpty(e.Status) || e.Status is "Posted" or "Reversed";

    private async Task AddAuditAsync(string action, string entityType, string entityId, string actor, string details)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Actor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            Details = details,
            CreatedAt = DateTime.Now
        });
        await Task.CompletedTask;
    }

    private static PagedResult<T> Paginate<T>(List<T> source, int page, int pageSize)
    {
        var size = pageSize is 15 or 25 or 50 ? pageSize : 15;
        var total = source.Count;
        var maxPage = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        var safePage = Math.Clamp(page, 1, maxPage);
        return new PagedResult<T>(source.Skip((safePage - 1) * size).Take(size).ToList(), total, safePage, size);
    }

    // ==================== 1. Bank Accounts, S07/S08 & Bank Feed ====================

    public async Task<PagedResult<BankAccount>> QueryBankAccountsAsync(string? kind, string? search, int page, int pageSize)
    {
        var list = await db.BankAccounts.AsNoTracking().OrderBy(b => b.AccountKind).ThenBy(b => b.Code).ToListAsync();
        if (!string.IsNullOrWhiteSpace(kind))
            list = list.Where(b => string.Equals(b.AccountKind, kind.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(b => b.Code.Contains(s, StringComparison.OrdinalIgnoreCase)
                || b.BankName.Contains(s, StringComparison.OrdinalIgnoreCase)
                || b.AccountNumber.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<BankAccount> SaveBankAccountAsync(BankAccount input)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.BankName))
            throw new InvalidOperationException("Mã quỹ/NH và Tên ngân hàng là bắt buộc.");
        var code = input.Code.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy tài khoản ngân hàng / quỹ.");
            row.Code = code;
            row.AccountKind = string.IsNullOrWhiteSpace(input.AccountKind) ? row.AccountKind : input.AccountKind.Trim();
            row.BankCode = string.IsNullOrWhiteSpace(input.BankCode) ? row.BankCode : input.BankCode.Trim().ToUpperInvariant();
            row.BankName = input.BankName.Trim();
            row.BranchName = input.BranchName?.Trim();
            row.AccountNumber = input.AccountNumber?.Trim() ?? "";
            row.AccountHolder = input.AccountHolder?.Trim() ?? "";
            row.CurrencyCode = string.IsNullOrWhiteSpace(input.CurrencyCode) ? "VND" : input.CurrencyCode.Trim().ToUpperInvariant();
            row.GlAccountCode = string.IsNullOrWhiteSpace(input.GlAccountCode) ? (row.AccountKind == "Cash" ? "111" : "112") : input.GlAccountCode.Trim();
            row.OpeningBalance = input.OpeningBalance;
            row.VietQrBin = input.VietQrBin?.Trim();
            row.IsDefault = input.IsDefault;
            row.IsActive = input.IsActive;
            await db.SaveChangesAsync();
            return row;
        }
        if (await db.BankAccounts.AnyAsync(b => b.Code == code))
            throw new InvalidOperationException($"Mã quỹ/tài khoản '{code}' đã tồn tại.");
        input.Code = code;
        input.BankName = input.BankName.Trim();
        input.GlAccountCode = string.IsNullOrWhiteSpace(input.GlAccountCode) ? (input.AccountKind == "Cash" ? "111" : "112") : input.GlAccountCode.Trim();
        db.BankAccounts.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteBankAccountAsync(int id)
    {
        var row = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy tài khoản ngân hàng.");
        if (await db.BankStatementLines.AnyAsync(l => l.BankAccountId == id))
            throw new InvalidOperationException("Tài khoản đã có phát sinh sao kê, không thể xóa.");
        db.BankAccounts.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<CashBankBookResult> GetCashBankBookAsync(int? bankAccountId, DateTime? from, DateTime? to)
    {
        var banks = await db.BankAccounts.AsNoTracking().OrderBy(b => b.Id).ToListAsync();
        var target = bankAccountId.HasValue
            ? banks.FirstOrDefault(b => b.Id == bankAccountId.Value)
            : banks.FirstOrDefault(b => b.AccountKind == "Bank") ?? banks.FirstOrDefault();

        target ??= new BankAccount { Id = 0, Code = "111-112", AccountKind = "Bank", BankCode = "ALL", BankName = "Tổng hợp Quỹ & Ngân hàng", GlAccountCode = "112", OpeningBalance = 0m };

        var start = (from ?? DateTime.Today.AddDays(-60)).Date;
        var end = (to ?? DateTime.Today).Date;
        var glPrefix = target.GlAccountCode.StartsWith("111") ? "111" : "112";

        var glLines = (await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry)
            .Where(l => l.AccountCode.StartsWith(glPrefix))
            .ToListAsync())
            .Where(l => IsEffective(l.JournalEntry))
            .OrderBy(l => l.JournalEntry.Date)
            .ThenBy(l => l.JournalEntryId)
            .ToList();

        decimal opening = target.OpeningBalance;
        var bookRows = new List<CashBookLineDto>();
        decimal running = opening;
        decimal sumRcpt = 0m, sumPay = 0m;

        // Dòng tiền ghi rõ ngân hàng nào thì chỉ vào sổ ngân hàng đó; dòng không ghi thì thuộc tài khoản mặc định.
        var fallbackId = (banks.FirstOrDefault(b => b.IsDefault && b.GlAccountCode.StartsWith(glPrefix)) ?? banks.FirstOrDefault(b => b.GlAccountCode.StartsWith(glPrefix)))?.Id ?? target.Id;
        if (target.Id > 0) glLines.RemoveAll(l => (l.BankAccountId ?? fallbackId) != target.Id);

        foreach (var l in glLines)
        {
            if (l.JournalEntry.Date.Date < start)
            {
                opening += l.Debit - l.Credit;
                running = opening;
                continue;
            }
            if (l.JournalEntry.Date.Date > end) continue;
            running += l.Debit - l.Credit;
            sumRcpt += l.Debit;
            sumPay += l.Credit;
            bookRows.Add(new CashBookLineDto(
                l.JournalEntry.Date,
                l.JournalEntry.EntryNo,
                l.JournalEntry.RefNo ?? "",
                string.IsNullOrWhiteSpace(l.Note) ? l.JournalEntry.Description : $"{l.JournalEntry.Description} ({l.Note})",
                l.Debit,
                l.Credit,
                running,
                l.AccountCode));
        }

        var feedQuery = db.BankStatementLines.AsNoTracking().AsQueryable();
        if (bankAccountId.HasValue && bankAccountId.Value > 0)
            feedQuery = feedQuery.Where(f => f.BankAccountId == bankAccountId.Value);
        var feedLines = await feedQuery.OrderByDescending(f => f.TxnDate).ThenByDescending(f => f.Id).ToListAsync();

        return new CashBankBookResult(target, start, end, opening, sumRcpt, sumPay, opening + sumRcpt - sumPay, bookRows, feedLines);
    }

    public async Task<BankFeedImportResult> ImportBankFeedAsync(int bankAccountId, List<BankFeedRowInput> rows, string actor)
    {
        var bank = await db.BankAccounts.FirstOrDefaultAsync(b => b.Id == bankAccountId)
            ?? throw new InvalidOperationException("Không tìm thấy tài khoản ngân hàng để nạp sao kê.");
        if (rows == null || rows.Count == 0)
            throw new InvalidOperationException("Danh sách dòng sao kê trống.");

        var existRefs = (await db.BankStatementLines.Where(x => x.BankAccountId == bankAccountId).Select(x => x.RefNo).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var openInvoices = await db.ArApInvoices.AsNoTracking().Where(i => i.Status != "Draft" && i.Status != "Cancelled").ToListAsync();
        var entries = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).Where(e => e.Status == "Posted").ToListAsync();

        int added = 0, skipped = 0, matched = 0;
        foreach (var r in rows)
        {
            var refNo = string.IsNullOrWhiteSpace(r.RefNo) ? $"BK-{DateTime.UtcNow:yyMMddHHmmss}-{added + 1}" : r.RefNo.Trim();
            if (existRefs.Contains(refNo)) { skipped++; continue; }
            if (r.Inflow <= 0 && r.Outflow <= 0) { skipped++; continue; }

            var txnDate = r.TxnDate?.Date ?? DateTime.Today;
            var desc = r.Description?.Trim() ?? "";
            var amt = r.Inflow > 0 ? r.Inflow : r.Outflow;

            // Chỉ "đã khớp" khi sổ cái đã có đúng số tiền này trên TK 112. Trùng hóa đơn mới là gợi ý, tiền chưa được ghi sổ.
            var matchedEntry = entries.FirstOrDefault(e =>
                ((!string.IsNullOrWhiteSpace(e.RefNo) && refNo.Equals(e.RefNo, StringComparison.OrdinalIgnoreCase))
                    || desc.Contains(e.EntryNo, StringComparison.OrdinalIgnoreCase))
                && e.Lines.Any(l => l.AccountCode.StartsWith("112") && (r.Inflow > 0 ? l.Debit : l.Credit) == amt));
            var kind = r.Inflow > 0 ? "AR" : "AP";
            var candidates = matchedEntry != null ? [] : openInvoices.Where(i => i.InvoiceKind == kind && i.RemainingAmount > 0).ToList();
            var byAmount = candidates.Where(i => Math.Abs(i.RemainingAmount - amt) <= 2000m).ToList();
            var matchedInv = candidates.OrderByDescending(i => i.InvoiceNo.Length).FirstOrDefault(i => desc.Contains(i.InvoiceNo, StringComparison.OrdinalIgnoreCase))
                ?? (byAmount.Count == 1 ? byAmount[0] : null);

            var status = matchedEntry != null ? "AutoMatched" : "Unmatched";
            if (status == "AutoMatched") matched++;

            db.BankStatementLines.Add(new BankStatementLine
            {
                BankAccountId = bank.Id,
                BankAccountCode = bank.Code,
                TxnDate = txnDate,
                RefNo = refNo,
                CounterpartyName = r.CounterpartyName?.Trim(),
                Description = desc,
                Inflow = r.Inflow,
                Outflow = r.Outflow,
                MatchStatus = status,
                MatchedEntryId = matchedEntry?.Id,
                MatchedInvoiceId = matchedInv?.Id,
                PartnerId = matchedInv?.PartnerId
            });
            existRefs.Add(refNo);
            added++;
        }

        await AddAuditAsync("IMPORT_BANK_FEED", "BankAccount", bank.Code, actor, $"Import {added} dòng sao kê {bank.Code} (Khớp tự động: {matched}, Trùng bỏ qua: {skipped})");
        await db.SaveChangesAsync();
        return new BankFeedImportResult(added, skipped, matched);
    }

    public async Task<BankStatementLine> MatchBankFeedLineAsync(int lineId, int? invoiceId, string actor)
    {
        var line = await db.BankStatementLines.FirstOrDefaultAsync(l => l.Id == lineId)
            ?? throw new InvalidOperationException("Không tìm thấy dòng sao kê.");
        if (line.MatchStatus == "ManualMatched" || (line.MatchStatus == "AutoMatched" && line.MatchedEntryId.HasValue))
            return line;

        var amt = line.Inflow > 0 ? line.Inflow : line.Outflow;
        invoiceId ??= line.MatchedInvoiceId;
        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        if (invoiceId is > 0)
        {
            var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId.Value)
                ?? throw new InvalidOperationException("Không tìm thấy hóa đơn để khớp.");
            if (inv.InvoiceKind != (line.Inflow > 0 ? "AR" : "AP"))
                throw new InvalidOperationException("Tiền vào chỉ khớp hóa đơn bán ra, tiền ra chỉ khớp hóa đơn mua vào.");
            var payAmt = Math.Min(amt, inv.RemainingAmount);
            if (payAmt <= 0)
                throw new InvalidOperationException($"Hóa đơn {inv.InvoiceNo} đã thanh toán đủ. Hãy chọn hóa đơn khác.");
            {
                var (_, alloc) = await acc.MatchPaymentAsync(inv.Id, payAmt, "BankTransfer", line.RefNo, line.TxnDate, actor, $"Khớp tự động sao kê {line.RefNo}");
                line.MatchedInvoiceId = inv.Id;
                line.MatchedEntryId = alloc.JournalEntryId;
                line.PartnerId = inv.PartnerId;
                if (amt > payAmt)
                    await acc.PostAsync(AdvanceEntry(line.TxnDate, line.RefNo, inv, amt - payAmt, line.BankAccountId, actor));
            }
        }
        else
        {
            var isReceipt = line.Inflow > 0;
            var contraAcc = isReceipt ? "515" : "642";
            var entry = new JournalEntry
            {
                Date = line.TxnDate,
                Description = $"Đối chiếu sao kê {line.BankAccountCode}: {line.Description}",
                RefNo = line.RefNo,
                CreatedBy = actor,
                EntryType = "Payment",
                Status = "Posted",
                Lines =
                [
                    new JournalLine { AccountCode = "112", Debit = isReceipt ? amt : 0m, Credit = isReceipt ? 0m : amt, BankAccountId = line.BankAccountId, Note = line.RefNo },
                    new JournalLine { AccountCode = contraAcc, Debit = isReceipt ? 0m : amt, Credit = isReceipt ? amt : 0m, Note = line.Description }
                ]
            };
            var jeId = await acc.PostAsync(entry);
            line.MatchedEntryId = jeId;
        }

        line.MatchStatus = "ManualMatched";
        await AddAuditAsync("MATCH_BANK_LINE", "BankStatementLine", line.RefNo, actor, $"Khớp dòng sao kê {line.RefNo} ({amt:N0}đ)");
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return line;
    }

    /// <summary>Phần tiền vượt công nợ: vẫn phải vào sổ (khách ứng trước 131 / trả trước NCC 331), nếu không TK 112 lệch ngân hàng.</summary>
    private static JournalEntry AdvanceEntry(DateTime date, string refNo, ArApInvoice inv, decimal extra, int? bankId, string actor)
    {
        var receipt = inv.InvoiceKind == "AR";
        var cash = new JournalLine { AccountCode = "112", BankAccountId = bankId > 0 ? bankId : null, Note = refNo };
        var partner = new JournalLine { AccountCode = receipt ? "131" : "331", PartnerId = inv.PartnerId, Note = $"{(receipt ? "Khách ứng trước" : "Trả trước NCC")}, chuyển thừa so với {inv.InvoiceNo}" };
        if (receipt) { cash.Debit = extra; partner.Credit = extra; } else { cash.Credit = extra; partner.Debit = extra; }
        return new JournalEntry
        {
            Date = date, Description = $"Tiền chuyển thừa {inv.InvoiceNo} — {inv.PartnerName}", RefNo = refNo,
            CreatedBy = actor, EntryType = "Payment", Status = "Posted", Lines = [cash, partner]
        };
    }

    /// <summary>Khoảng ngày của kỳ yyyy-MM; mã kỳ lạ thì báo lỗi thay vì âm thầm dùng ngày hôm nay.</summary>
    private async Task<(DateTime From, DateTime To, int? PeriodId)> PeriodRangeAsync(string code)
    {
        var p = await db.FiscalPeriods.AsNoTracking().FirstOrDefaultAsync(x => x.PeriodCode == code);
        if (p != null) return (p.StartDate.Date, p.EndDate.Date, p.Id);
        if (!DateTime.TryParseExact(code, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var m))
            throw new InvalidOperationException($"Mã kỳ '{code}' không hợp lệ (dạng yyyy-MM).");
        return (m, m.AddMonths(1).AddDays(-1), null);
    }

    // ==================== 2. Fixed Assets TSCĐ & Depreciation TT45 ====================

    public async Task<PagedResult<FixedAsset>> QueryFixedAssetsAsync(string? group, string? status, string? search, int page, int pageSize)
    {
        var list = await db.FixedAssets.AsNoTracking().OrderBy(a => a.AssetCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(group))
            list = list.Where(a => string.Equals(a.AssetGroup, group.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(status))
            list = list.Where(a => string.Equals(a.Status, status.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(a => a.AssetCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                || a.AssetName.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (a.CostCenterCode?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<FixedAsset> SaveFixedAssetAsync(FixedAsset input)
    {
        if (string.IsNullOrWhiteSpace(input.AssetCode) || string.IsNullOrWhiteSpace(input.AssetName))
            throw new InvalidOperationException("Mã tài sản và Tên tài sản là bắt buộc.");
        if (input.OriginalCost <= 0 || input.UsefulLifeMonths <= 0)
            throw new InvalidOperationException("Nguyên giá và Số tháng khấu hao phải lớn hơn 0.");
        if (input.ResidualValue < 0 || input.ResidualValue >= input.OriginalCost)
            throw new InvalidOperationException("Giá trị thu hồi phải từ 0 và nhỏ hơn nguyên giá.");

        var code = input.AssetCode.Trim().ToUpperInvariant();
        var monthly = Math.Round((input.OriginalCost - input.ResidualValue) / input.UsefulLifeMonths, 0);
        var defaultAssetAcc = input.AssetGroup == "Prepaid_242" ? "242" : (input.AssetGroup == "Intangible_213" ? "213" : "211");
        var defaultDepAcc = input.AssetGroup == "Prepaid_242" ? "242" : "214";

        if (input.Id > 0)
        {
            var row = await db.FixedAssets.FirstOrDefaultAsync(a => a.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy thẻ TSCĐ.");
            if (row.Status == "Disposed")
                throw new InvalidOperationException($"Tài sản {row.AssetCode} đã thanh lý, không sửa được.");
            if (input.Status == "Disposed")
                throw new InvalidOperationException("Hãy dùng nút Thanh lý để có bút toán ghi giảm tài sản.");
            row.AssetCode = code;
            row.AssetName = input.AssetName.Trim();
            row.AssetGroup = string.IsNullOrWhiteSpace(input.AssetGroup) ? row.AssetGroup : input.AssetGroup;
            row.AcquireDate = input.AcquireDate == default ? row.AcquireDate : input.AcquireDate.Date;
            row.StartDepDate = input.StartDepDate == default ? row.AcquireDate : input.StartDepDate.Date;
            if (row.AccumulatedDep == 0)
            {
                row.OriginalCost = input.OriginalCost;
                row.ResidualValue = input.ResidualValue;
            }
            row.UsefulLifeMonths = input.UsefulLifeMonths;
            row.MonthlyDepreciation = Math.Round((row.OriginalCost - row.ResidualValue) / row.UsefulLifeMonths, 0);
            row.NetBookValue = Math.Max(0m, row.OriginalCost - row.AccumulatedDep);
            row.AssetAccount = string.IsNullOrWhiteSpace(input.AssetAccount) ? defaultAssetAcc : input.AssetAccount;
            row.DepAccount = string.IsNullOrWhiteSpace(input.DepAccount) ? defaultDepAcc : input.DepAccount;
            row.ExpenseAccount = string.IsNullOrWhiteSpace(input.ExpenseAccount) ? row.ExpenseAccount : input.ExpenseAccount;
            row.CostCenterId = input.CostCenterId;
            row.CostCenterCode = input.CostCenterCode;
            row.Status = string.IsNullOrWhiteSpace(input.Status) ? row.Status : input.Status;
            await db.SaveChangesAsync();
            return row;
        }

        if (await db.FixedAssets.AnyAsync(a => a.AssetCode == code))
            throw new InvalidOperationException($"Mã tài sản '{code}' đã tồn tại.");

        input.AssetCode = code;
        input.AssetName = input.AssetName.Trim();
        input.AcquireDate = input.AcquireDate == default ? DateTime.Today : input.AcquireDate.Date;
        input.StartDepDate = input.StartDepDate == default ? input.AcquireDate : input.StartDepDate.Date;
        input.MonthlyDepreciation = monthly;
        input.NetBookValue = Math.Max(0m, input.OriginalCost - input.AccumulatedDep);
        input.AssetAccount = string.IsNullOrWhiteSpace(input.AssetAccount) ? defaultAssetAcc : input.AssetAccount;
        input.DepAccount = string.IsNullOrWhiteSpace(input.DepAccount) ? defaultDepAcc : input.DepAccount;
        input.ExpenseAccount = string.IsNullOrWhiteSpace(input.ExpenseAccount) ? "642" : input.ExpenseAccount;
        input.Status = string.IsNullOrWhiteSpace(input.Status) ? "InUse" : input.Status;
        db.FixedAssets.Add(input);
        await AddAuditAsync("CREATE_ASSET", "FixedAsset", code, "chief_acc", $"Ghi tăng tài sản {code} — {input.AssetName} ({input.OriginalCost:N0}đ)");
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteFixedAssetAsync(int id)
    {
        var row = await db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy TSCĐ.");
        if (await db.DepreciationRunLines.AnyAsync(l => l.FixedAssetId == id))
            throw new InvalidOperationException("Tài sản đã phát sinh kỳ khấu hao, hãy chuyển sang Thanh lý hoặc Tạm ngừng.");
        db.FixedAssets.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<FixedAsset> DisposeFixedAssetAsync(int id, decimal proceeds, DateTime? disposeDate, string actor)
    {
        var asset = await db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy TSCĐ.");
        if (asset.Status == "Disposed")
            throw new InvalidOperationException($"Tài sản {asset.AssetCode} đã được thanh lý trước đó.");

        if (proceeds < 0) throw new InvalidOperationException("Tiền thu thanh lý không được âm.");
        var dt = disposeDate?.Date ?? DateTime.Today;
        var nbv = Math.Max(0m, asset.OriginalCost - asset.AccumulatedDep);
        var entry = new JournalEntry
        {
            Date = dt,
            Description = $"Thanh lý TSCĐ {asset.AssetCode} — {asset.AssetName}",
            RefNo = $"TL-{asset.AssetCode}",
            CreatedBy = actor,
            EntryType = "Disposal",
            Status = "Posted"
        };

        // Ghi giảm nguyên giá 211/213 & xóa hao mòn lũy kế 214
        if (asset.AccumulatedDep > 0)
            entry.Lines.Add(new JournalLine { AccountCode = asset.DepAccount, Debit = asset.AccumulatedDep, CostCenterId = asset.CostCenterId, Note = "Xóa hao mòn lũy kế" });
        if (nbv > 0)
            entry.Lines.Add(new JournalLine { AccountCode = "811", Debit = nbv, CostCenterId = asset.CostCenterId, Note = "Giá trị còn lại thanh lý vào CP khác" });
        entry.Lines.Add(new JournalLine { AccountCode = asset.AssetAccount, Credit = asset.OriginalCost, CostCenterId = asset.CostCenterId, Note = $"Ghi giảm nguyên giá {asset.AssetCode}" });

        if (proceeds > 0)
        {
            entry.Lines.Add(new JournalLine { AccountCode = "112", Debit = proceeds, Note = $"Thu tiền thanh lý {asset.AssetCode}" });
            entry.Lines.Add(new JournalLine { AccountCode = "711", Credit = proceeds, CostCenterId = asset.CostCenterId, Note = "Thu nhập khác từ thanh lý TSCĐ" });
        }

        await acc.PostAsync(entry);
        asset.Status = "Disposed";
        asset.DisposedAt = dt;
        asset.DisposalProceeds = proceeds;
        asset.NetBookValue = 0m;
        await AddAuditAsync("DISPOSE_ASSET", "FixedAsset", asset.AssetCode, actor, $"Thanh lý {asset.AssetCode}: Thu {proceeds:N0}đ, NBV {nbv:N0}đ");
        await db.SaveChangesAsync();
        return asset;
    }

    public Task<List<DepreciationRun>> GetDepreciationRunsAsync() =>
        db.DepreciationRuns.AsNoTracking().Include(r => r.Lines).OrderByDescending(r => r.PeriodCode).ToListAsync();

    public async Task<DepreciationRun> ExecuteMonthlyDepreciationAsync(string periodCode, string actor)
    {
        var code = string.IsNullOrWhiteSpace(periodCode) ? DateTime.Today.ToString("yyyy-MM") : periodCode.Trim();
        if (await db.DepreciationRuns.AnyAsync(r => r.PeriodCode == code))
            throw new InvalidOperationException($"Kỳ {code} đã chạy khấu hao TSCĐ & phân bổ 242 trước đó (Idempotent).");

        var (_, postDate, periodId) = await PeriodRangeAsync(code);
        var assets = await db.FixedAssets.Where(a => a.Status == "InUse" && a.NetBookValue > a.ResidualValue && a.StartDepDate <= postDate).OrderBy(a => a.AssetCode).ToListAsync();
        if (assets.Count == 0)
            throw new InvalidOperationException("Không có TSCĐ / CCDC nào đang sử dụng còn giá trị khấu hao.");

        var runLines = new List<DepreciationRunLine>();
        var journalLines = new List<JournalLine>();

        foreach (var a in assets)
        {
            var dep = Math.Min(a.MonthlyDepreciation, a.NetBookValue - a.ResidualValue);
            if (dep <= 0) continue;
            a.AccumulatedDep += dep;
            a.NetBookValue = Math.Max(0m, a.OriginalCost - a.AccumulatedDep);
            if (a.NetBookValue <= a.ResidualValue) a.Status = "FullyDepreciated";

            runLines.Add(new DepreciationRunLine
            {
                FixedAssetId = a.Id,
                AssetCode = a.AssetCode,
                AssetName = a.AssetName,
                CostCenterCode = a.CostCenterCode ?? "HQ",
                ExpenseAccount = a.ExpenseAccount,
                DepAccount = a.DepAccount,
                DepAmount = dep,
                ClosingNbv = a.NetBookValue
            });

            journalLines.Add(new JournalLine { AccountCode = a.ExpenseAccount, Debit = dep, CostCenterId = a.CostCenterId, Note = $"KH/PB {a.AssetCode} ({code})" });
            journalLines.Add(new JournalLine { AccountCode = a.DepAccount, Credit = dep, CostCenterId = a.CostCenterId, Note = $"Hao mòn {a.AssetCode}" });
        }

        // Gộp dòng cùng cặp tài khoản để bút toán sạch gọn
        var groupedLines = journalLines
            .GroupBy(l => new { l.AccountCode, IsDebit = l.Debit > 0, l.CostCenterId })
            .Select(g => new JournalLine
            {
                AccountCode = g.Key.AccountCode,
                Debit = g.Key.IsDebit ? g.Sum(x => x.Debit) : 0m,
                Credit = g.Key.IsDebit ? 0m : g.Sum(x => x.Credit),
                CostCenterId = g.Key.CostCenterId,
                Note = $"Khấu hao TSCĐ & phân bổ 242 kỳ {code}"
            })
            .ToList();

        var entry = new JournalEntry
        {
            Date = postDate,
            Description = $"Trích khấu hao TSCĐ (214) & phân bổ CCDC (242) TT45 kỳ {code}",
            RefNo = $"KH-{code}",
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            EntryType = "Depreciation",
            Status = "Posted",
            FiscalPeriodId = periodId,
            Lines = groupedLines
        };

        var jeId = await acc.PostAsync(entry);
        var run = new DepreciationRun
        {
            PeriodCode = code,
            FiscalPeriodId = periodId,
            RunDate = DateTime.Today,
            AssetCount = runLines.Count,
            TotalDepreciation = runLines.Sum(l => l.DepAmount),
            JournalEntryId = jeId,
            EntryNo = entry.EntryNo,
            RunBy = entry.CreatedBy,
            Status = "Posted",
            Notes = $"Sinh bút toán {entry.EntryNo} cho {runLines.Count} tài sản",
            Lines = runLines
        };
        db.DepreciationRuns.Add(run);
        await AddAuditAsync("RUN_DEPRECIATION", "DepreciationRun", code, entry.CreatedBy, $"Khấu hao TT45 kỳ {code}: {run.TotalDepreciation:N0}đ -> {entry.EntryNo}");
        await db.SaveChangesAsync();
        return run;
    }

    // ==================== 3. Multi-Currency & FX Revaluation TK 413 ====================

    public async Task<PagedResult<CurrencyRate>> QueryCurrencyRatesAsync(string? search, int page, int pageSize)
    {
        var list = await db.CurrencyRates.AsNoTracking().OrderByDescending(c => c.IsBaseCurrency).ThenBy(c => c.CurrencyCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(c => c.CurrencyCode.Contains(s, StringComparison.OrdinalIgnoreCase) || c.CurrencyName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<CurrencyRate> SaveCurrencyRateAsync(CurrencyRate input)
    {
        if (string.IsNullOrWhiteSpace(input.CurrencyCode))
            throw new InvalidOperationException("Mã tiền tệ là bắt buộc.");
        var code = input.CurrencyCode.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.CurrencyRates.FirstOrDefaultAsync(c => c.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy tiền tệ.");
            row.CurrencyCode = code;
            row.CurrencyName = string.IsNullOrWhiteSpace(input.CurrencyName) ? row.CurrencyName : input.CurrencyName.Trim();
            row.BuyRate = input.BuyRate;
            row.SellRate = input.SellRate;
            row.BookRate = input.BookRate > 0 ? input.BookRate : input.BuyRate;
            row.ClosingRate = input.ClosingRate > 0 ? input.ClosingRate : input.SellRate;
            row.EffectiveDate = input.EffectiveDate == default ? DateTime.Today : input.EffectiveDate.Date;
            row.Source = string.IsNullOrWhiteSpace(input.Source) ? "VCB" : input.Source.Trim();
            await db.SaveChangesAsync();
            return row;
        }
        if (await db.CurrencyRates.AnyAsync(c => c.CurrencyCode == code))
            throw new InvalidOperationException($"Tiền tệ '{code}' đã tồn tại.");
        input.CurrencyCode = code;
        db.CurrencyRates.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteCurrencyRateAsync(int id)
    {
        var row = await db.CurrencyRates.FirstOrDefaultAsync(c => c.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy tiền tệ.");
        if (row.IsBaseCurrency)
            throw new InvalidOperationException("Không thể xóa đồng tiền hạch toán cơ sở (VND).");
        db.CurrencyRates.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<FxRevalResult> GetFxRevaluationPreviewAsync(string? periodCode)
    {
        var code = string.IsNullOrWhiteSpace(periodCode) ? DateTime.Today.ToString("yyyy-MM") : periodCode.Trim();
        var rates = await db.CurrencyRates.AsNoTracking().ToDictionaryAsync(c => c.CurrencyCode, StringComparer.OrdinalIgnoreCase);
        var balances = await db.FxMonetaryBalances.AsNoTracking().OrderBy(b => b.AccountCode).ThenBy(b => b.Id).ToListAsync();

        var rows = new List<FxRevalPreviewRow>();
        decimal totalGain = 0m, totalLoss = 0m;

        foreach (var b in balances)
        {
            var r = rates.GetValueOrDefault(b.CurrencyCode);
            var closeRate = r != null ? (b.IsAssetSide ? r.BuyRate : r.SellRate) : b.BookRate;
            if (r != null && r.ClosingRate > 0) closeRate = r.ClosingRate;

            var bookVnd = Math.Round(b.ForeignAmount * b.BookRate, 0);
            var revalVnd = Math.Round(b.ForeignAmount * closeRate, 0);
            var diffVnd = revalVnd - bookVnd;
            var gainOrLoss = b.IsAssetSide ? diffVnd : -diffVnd;
            if (gainOrLoss > 0) totalGain += gainOrLoss;
            else if (gainOrLoss < 0) totalLoss += Math.Abs(gainOrLoss);

            rows.Add(new FxRevalPreviewRow(
                b.Id, b.AccountCode, b.AccountName, b.PartnerCode ?? "", b.PartnerName ?? "",
                b.CurrencyCode, b.IsAssetSide, b.ForeignAmount, b.BookRate, closeRate,
                bookVnd, revalVnd, diffVnd, gainOrLoss, b.LastRevaluedPeriod));
        }

        return new FxRevalResult(code, totalGain, totalLoss, totalGain - totalLoss, rows);
    }

    public async Task<JournalEntry> ExecuteFxRevaluationAsync(string periodCode, string actor)
    {
        var code = string.IsNullOrWhiteSpace(periodCode) ? DateTime.Today.ToString("yyyy-MM") : periodCode.Trim();
        var refNo = $"FX413-{code}";
        if (await db.JournalEntries.AnyAsync(e => e.EntryType == "FxRevaluation" && e.RefNo == refNo && e.Status == "Posted"))
            throw new InvalidOperationException($"Kỳ {code} đã đánh giá lại tỷ giá TK 413 ({refNo}).");

        var preview = await GetFxRevaluationPreviewAsync(code);
        var lines = new List<JournalLine>();
        decimal net413Credit = 0m;

        foreach (var item in preview.Items)
        {
            if (item.GainOrLossVnd == 0) continue;
            var abs = Math.Abs(item.GainOrLossVnd);
            var accCode = await db.Accounts.AnyAsync(a => a.Code == item.AccountCode) ? item.AccountCode : (item.IsAssetSide ? "112" : "331");

            if (item.GainOrLossVnd > 0)
            {
                // Lãi chênh lệch tỷ giá: Nợ 1122/331 | Có 413
                lines.Add(new JournalLine { AccountCode = accCode, Debit = abs, CurrencyCode = item.CurrencyCode, ExchangeRate = item.ClosingRate, Note = $"Đánh giá tăng/giảm tỷ giá {item.PartnerName}" });
                lines.Add(new JournalLine { AccountCode = "413", Credit = abs, Note = $"Lãi tỷ giá cuối kỳ {item.CurrencyCode} ({item.AccountCode})" });
                net413Credit += abs;
            }
            else
            {
                // Lỗ chênh lệch tỷ giá: Nợ 413 | Có 1122/331
                lines.Add(new JournalLine { AccountCode = "413", Debit = abs, Note = $"Lỗ tỷ giá cuối kỳ {item.CurrencyCode} ({item.AccountCode})" });
                lines.Add(new JournalLine { AccountCode = accCode, Credit = abs, CurrencyCode = item.CurrencyCode, ExchangeRate = item.ClosingRate, Note = $"Đánh giá lại tỷ giá {item.PartnerName}" });
                net413Credit -= abs;
            }
        }

        if (lines.Count == 0)
            throw new InvalidOperationException("Không có chênh lệch tỷ giá phát sinh để hạch toán TK 413.");

        // Kết chuyển số dư ròng TK 413 -> 515 (lãi thuần) hoặc 635 (lỗ thuần) theo TT200
        if (net413Credit > 0)
        {
            lines.Add(new JournalLine { AccountCode = "413", Debit = net413Credit, Note = $"Kết chuyển lãi chênh lệch tỷ giá {code}" });
            lines.Add(new JournalLine { AccountCode = "515", Credit = net413Credit, Note = "Doanh thu hoạt động tài chính (FX)" });
        }
        else if (net413Credit < 0)
        {
            var netLoss = Math.Abs(net413Credit);
            lines.Add(new JournalLine { AccountCode = "635", Debit = netLoss, Note = "Chi phí tài chính (Lỗ tỷ giá)" });
            lines.Add(new JournalLine { AccountCode = "413", Credit = netLoss, Note = $"Kết chuyển lỗ chênh lệch tỷ giá {code}" });
        }

        var (_, postDate, periodId) = await PeriodRangeAsync(code);
        var entry = new JournalEntry
        {
            Date = postDate,
            Description = $"Đánh giá lại khoản mục tiền tệ ngoại tệ cuối kỳ {code} qua TK 413 → 515/635",
            RefNo = refNo,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            EntryType = "FxRevaluation",
            Status = "Posted",
            FiscalPeriodId = periodId,
            Lines = lines
        };
        await acc.PostAsync(entry);

        var balances = await db.FxMonetaryBalances.ToListAsync();
        foreach (var b in balances)
        {
            var match = preview.Items.FirstOrDefault(x => x.BalanceId == b.Id);
            if (match != null) b.BookRate = match.ClosingRate;
            b.LastRevaluedPeriod = code;
            b.LastRevalEntryId = entry.Id;
            b.UpdatedAt = DateTime.Now;
        }
        await AddAuditAsync("FX_REVALUATION_413", "JournalEntry", entry.EntryNo, entry.CreatedBy, $"Đánh giá tỷ giá TK 413 kỳ {code}: Ròng {preview.NetGainOrLoss:N0}đ");
        await db.SaveChangesAsync();
        return entry;
    }

    // ==================== 4. Cost Center & Budget vs Actuals ====================

    public async Task<CostCenterBudgetReport> GetCostCenterBudgetBiAsync(DateTime? from, DateTime? to)
    {
        var start = (from ?? DateTime.Today.AddDays(-60)).Date;
        var end = (to ?? DateTime.Today).Date;
        var centers = await db.CostCenters.AsNoTracking().OrderBy(c => c.Code).ToListAsync();
        var invoices = await db.ArApInvoices.AsNoTracking().Where(i => i.InvoiceDate >= start && i.InvoiceDate <= end && i.Status != "Cancelled" && i.Status != "Draft").ToListAsync();
        var lines = (await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry)
            .Where(l => l.JournalEntry.Date >= start && l.JournalEntry.Date <= end)
            .ToListAsync()).Where(l => IsEffective(l.JournalEntry)).ToList();
        var closing = lines.Where(l => l.AccountCode.StartsWith("911")).Select(l => l.JournalEntryId).ToHashSet();
        lines.RemoveAll(l => closing.Contains(l.JournalEntryId));
        // Ngân sách lưu theo tháng: xem 60 ngày thì hạn mức phải là 2 tháng, nếu không báo vượt sai.
        var months = Math.Max(1m, Math.Round(((end - start).Days + 1) / 30m, 1));

        // Map unlinked journal lines intelligently by keyword/account when CostCenterId is null so rich enterprise data displays accurately
        string InferCenterCode(JournalLine l)
        {
            if (l.CostCenterId.HasValue)
            {
                var found = centers.FirstOrDefault(c => c.Id == l.CostCenterId.Value);
                if (found != null) return found.Code;
            }
            var text = $"{l.Note} {l.JournalEntry.Description} {l.JournalEntry.RefNo}".ToUpperInvariant();
            if (text.Contains("TIKTOK") || text.Contains("TT-2026") || text.Contains("KOC") || text.Contains("ADS")) return "TTS";
            if (text.Contains("SHOPEE") || text.Contains("SP-2026")) return "SHOPEE";
            if (text.Contains("CRETA") || text.Contains("SHOWROOM") || text.Contains("SR-2026")) return "SHOWROOM";
            if (text.Contains("RO-") || text.Contains("BẢO HÀNH") || text.Contains("KTV")) return "RO";
            return "HQ";
        }

        var rows = new List<CostCenterBudgetRow>();
        foreach (var cc in centers)
        {
            var ccLines = lines.Where(l => InferCenterCode(l) == cc.Code).ToList();
            var glRev = ccLines.Where(l => l.AccountCode.StartsWith("511")).Sum(l => l.Credit - l.Debit);
            var invRev = invoices.Where(i => i.InvoiceKind == "AR" && i.CostCenterCode == cc.Code).Sum(i => i.Subtotal);
            var rev = Math.Max(glRev, invRev);

            var cogs = ccLines.Where(l => l.AccountCode.StartsWith("632")).Sum(l => l.Debit - l.Credit);
            var sell = ccLines.Where(l => l.AccountCode.StartsWith("641")).Sum(l => l.Debit - l.Credit);
            var admin = ccLines.Where(l => l.AccountCode.StartsWith("642")).Sum(l => l.Debit - l.Credit);
            var actualSpend = sell + admin;
            var budget = Math.Round(cc.MonthlyBudget * months, 0);
            var usedPct = budget > 0 ? Math.Round(actualSpend * 100m / budget, 1) : 0m;
            var net = rev - cogs - actualSpend;
            var marginPct = rev > 0 ? Math.Round(net * 100m / rev, 1) : 0m;

            rows.Add(new CostCenterBudgetRow(
                cc.Id, cc.Code, cc.Name, cc.Category, cc.ManagerName, budget,
                rev, cogs, sell, admin, actualSpend, budget - actualSpend, usedPct, net, marginPct,
                budget > 0 && actualSpend > budget));
        }

        return new CostCenterBudgetReport(
            start, end,
            rows.Sum(r => r.MonthlyBudget),
            rows.Sum(r => r.ActualSpend),
            rows.Sum(r => r.Revenue),
            rows.Sum(r => r.NetProfit),
            rows.OrderByDescending(r => r.Revenue).ToList());
    }

    // ==================== 5. Cash Flow Statement B03-DN & 13-Week Forecast ====================

    public async Task<CashFlowStatementResult> GetCashFlowStatementAsync(DateTime? from, DateTime? to)
    {
        var start = (from ?? DateTime.Today.AddDays(-60)).Date;
        var end = (to ?? DateTime.Today).Date;

        var entries = (await db.JournalEntries.AsNoTracking().Include(e => e.Lines).ToListAsync())
            .Where(IsEffective)
            .OrderBy(e => e.Date).ThenBy(e => e.Id)
            .ToList();

        bool IsCash(string code) => code.StartsWith("111") || code.StartsWith("112");

        decimal openCash = 0m, closeCash = 0m;
        decimal cashSales = 0m, cashSuppliers = 0m, cashEmployees = 0m, cashTaxes = 0m, cashOtherOp = 0m;
        decimal cashCfi = 0m, cashCff = 0m;

        foreach (var e in entries)
        {
            var cashDelta = e.Lines.Where(l => IsCash(l.AccountCode)).Sum(l => l.Debit - l.Credit);
            if (e.Date.Date <= end) closeCash += cashDelta;
            if (e.Date.Date < start) { openCash += cashDelta; continue; }
            if (e.Date.Date > end || cashDelta == 0m) continue;

            var contra = e.Lines.Where(l => !IsCash(l.AccountCode)).Select(l => l.AccountCode).ToList();
            if (contra.Any(c => c.StartsWith("211") || c.StartsWith("213") || c.StartsWith("711")))
                cashCfi += cashDelta;
            else if (contra.Any(c => c.StartsWith("411") || c.StartsWith("341")))
                cashCff += cashDelta;
            else if (contra.Any(c => c.StartsWith("334")))
                cashEmployees += cashDelta;
            else if (contra.Any(c => c.StartsWith("333")))
                cashTaxes += cashDelta;
            else if (contra.Any(c => c.StartsWith("131") || c.StartsWith("511") || c.StartsWith("515")) && cashDelta > 0)
                cashSales += cashDelta;
            else if (contra.Any(c => c.StartsWith("331") || c.StartsWith("156") || c.StartsWith("152") || c.StartsWith("641") || c.StartsWith("642")) && cashDelta < 0)
                cashSuppliers += cashDelta;
            else
                cashOtherOp += cashDelta;
        }

        var cfo = cashSales + cashSuppliers + cashEmployees + cashTaxes + cashOtherOp;
        var netCf = cfo + cashCfi + cashCff;
        var bs = await acc.BalanceSheetAsync(end);
        var bsCash = bs.Assets.Where(a => IsCash(a.Code)).Sum(a => a.Amount);

        var lines = new List<CashFlowLineDto>
        {
            new("01", "1. Tiền thu từ bán hàng, cung cấp dịch vụ và DT khác", "CFO", "131 / 511 / 515", cashSales),
            new("02", "2. Tiền chi trả cho người cung cấp hàng hóa, dịch vụ", "CFO", "331 / 156 / 641 / 642", cashSuppliers),
            new("03", "3. Tiền chi trả cho người lao động", "CFO", "334", cashEmployees),
            new("05", "4. Tiền chi nộp thuế GTGT, TNDN, TNCN, FCT vào NSNN", "CFO", "3331 / 3334 / 3335 / 3338", cashTaxes),
            new("07", "5. Tiền thu/chi khác từ hoạt động kinh doanh", "CFO", "Khác", cashOtherOp),
            new("20", "LƯU CHUYỂN TIỀN THUẦN TỪ HOẠT ĐỘNG KINH DOANH (CFO)", "CFO", "Tổng [01..07]", cfo, true),
            new("21", "1. Tiền chi mua sắm, xây dựng TSCĐ / thu thanh lý", "CFI", "211 / 213 / 711", cashCfi),
            new("30", "LƯU CHUYỂN TIỀN THUẦN TỪ HOẠT ĐỘNG ĐẦU TƯ (CFI)", "CFI", "Tổng [21..27]", cashCfi, true),
            new("31", "1. Tiền thu từ góp vốn CSH & đi vay tài chính", "CFF", "411 / 341", cashCff),
            new("40", "LƯU CHUYỂN TIỀN THUẦN TỪ HOẠT ĐỘNG TÀI CHÍNH (CFF)", "CFF", "Tổng [31..36]", cashCff, true),
            new("50", "LƯU CHUYỂN TIỀN THUẦN TRONG KỲ (20 + 30 + 40)", "SUM", "CFO+CFI+CFF", netCf, true),
            new("60", "Tiền và tương đương tiền đầu kỳ", "SUM", "111 + 112", openCash),
            new("70", "Tiền và tương đương tiền cuối kỳ (50 + 60)", "SUM", "Khớp B01", openCash + netCf, true)
        };

        // Working capital & 13-week Cash Forecast
        var curAssets = bs.Assets.Where(a => a.Code.StartsWith("1")).Sum(a => a.Amount);
        var curLiab = Math.Max(1m, bs.Liabilities.Sum(l => l.Amount));
        var quickAssets = bs.Assets.Where(a => a.Code.StartsWith("11") || a.Code.StartsWith("131")).Sum(a => a.Amount);
        var inv = bs.Assets.Where(a => a.Code.StartsWith("15")).Sum(a => a.Amount);
        var inc = await acc.IncomeStatementAsync(start, end);
        var arAging = await acc.GetAgingReportAsync("AR", end);
        var apAging = await acc.GetAgingReportAsync("AP", end);
        var dso = arAging.DaysMetric;
        var dpo = apAging.DaysMetric;
        var dio = inc.Cogs > 0 ? Math.Round(inv / inc.Cogs * 30m, 1) : 0m;

        var openInvoices = await db.ArApInvoices.AsNoTracking().Where(i => i.Status != "Draft" && i.Status != "Cancelled").ToListAsync();
        var forecasts = new List<CashForecastWeekDto>();
        decimal runCash = closeCash;
        var w0 = DateTime.Today;
        for (int w = 1; w <= 13; w++)
        {
            var ws = w0.AddDays((w - 1) * 7);
            var we = ws.AddDays(6);
            var arIn = openInvoices.Where(i => i.InvoiceKind == "AR" && i.RemainingAmount > 0 && i.DueDate >= ws && i.DueDate <= we).Sum(i => i.RemainingAmount);
            if (w == 1)
                arIn += openInvoices.Where(i => i.InvoiceKind == "AR" && i.RemainingAmount > 0 && i.DueDate < ws).Sum(i => i.RemainingAmount * 0.35m);
            var apOut = openInvoices.Where(i => i.InvoiceKind == "AP" && i.RemainingAmount > 0 && i.DueDate >= ws && i.DueDate <= we).Sum(i => i.RemainingAmount);
            if (w % 4 == 0) apOut += 80_000_000m; // Chu kỳ trả lương tháng
            var endCash = runCash + Math.Round(arIn, 0) - Math.Round(apOut, 0);
            forecasts.Add(new CashForecastWeekDto(w, $"Tuần {w} ({ws:dd/MM})", ws, we, runCash, Math.Round(arIn, 0), Math.Round(apOut, 0), endCash));
            runCash = endCash;
        }

        return new CashFlowStatementResult(
            start, end, openCash, cfo, cashCfi, cashCff, netCf, openCash + netCf, bsCash,
            Math.Abs((openCash + netCf) - bsCash) < 1m, lines,
            Math.Round(curAssets / curLiab, 2), Math.Round(quickAssets / curLiab, 2),
            dso, dpo, dio, Math.Round(dio + dso - dpo, 1), forecasts);
    }

    // ==================== 6. Tax Codes, Declarations 01/GTGT, Masters & Control Tower ====================

    public async Task<PagedResult<TaxCodeConfig>> QueryTaxCodesAsync(string? search, int page, int pageSize)
    {
        var list = await db.TaxCodeConfigs.AsNoTracking().OrderBy(t => t.TaxCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(t => t.TaxCode.Contains(s, StringComparison.OrdinalIgnoreCase) || t.TaxName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<TaxCodeConfig> SaveTaxCodeAsync(TaxCodeConfig input)
    {
        if (string.IsNullOrWhiteSpace(input.TaxCode) || string.IsNullOrWhiteSpace(input.TaxName))
            throw new InvalidOperationException("Mã thuế và Tên thuế suất là bắt buộc.");
        var code = input.TaxCode.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.TaxCodeConfigs.FirstOrDefaultAsync(x => x.Id == input.Id) ?? throw new InvalidOperationException("Không tìm thấy mã thuế.");
            row.TaxCode = code; row.TaxName = input.TaxName.Trim(); row.TaxType = input.TaxType;
            row.RatePercent = input.RatePercent; row.FctCitPercent = input.FctCitPercent;
            row.InputAccountCode = input.InputAccountCode; row.OutputAccountCode = input.OutputAccountCode;
            row.RequireNonCashOverAmount = input.RequireNonCashOverAmount; row.IsActive = input.IsActive;
            await db.SaveChangesAsync(); return row;
        }
        if (await db.TaxCodeConfigs.AnyAsync(x => x.TaxCode == code)) throw new InvalidOperationException($"Mã thuế '{code}' đã tồn tại.");
        input.TaxCode = code; db.TaxCodeConfigs.Add(input); await db.SaveChangesAsync(); return input;
    }

    public async Task DeleteTaxCodeAsync(int id)
    {
        var row = await db.TaxCodeConfigs.FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Không tìm thấy mã thuế.");
        db.TaxCodeConfigs.Remove(row); await db.SaveChangesAsync();
    }

    public Task<List<TaxDeclaration>> GetTaxDeclarationsAsync() =>
        db.TaxDeclarations.AsNoTracking().OrderByDescending(d => d.PeriodCode).ThenByDescending(d => d.Id).ToListAsync();

    public async Task<TaxDeclaration> GenerateTaxDeclarationAsync(string formCode, string periodCode, decimal carryPrev22, string actor)
    {
        var form = string.IsNullOrWhiteSpace(formCode) ? "01/GTGT" : formCode.Trim();
        var pCode = string.IsNullOrWhiteSpace(periodCode) ? DateTime.Today.ToString("yyyy-MM") : periodCode.Trim();
        var (from, to, _) = await PeriodRangeAsync(pCode);
        if (carryPrev22 < 0) throw new InvalidOperationException("Thuế kỳ trước chuyển sang [22] không được âm.");

        var ws = await acc.GetVatWorksheetAsync(from, to);
        ws.OutputLines.RemoveAll(x => x.Status == "Draft");
        ws.InputLines.RemoveAll(x => x.Status == "Draft");
        var outTaxable = ws.OutputLines.Sum(x => x.Subtotal);
        var outVat = ws.OutputVatGl > 0 ? ws.OutputVatGl : ws.OutputVatInvoices;
        var inTaxable = ws.InputLines.Sum(x => x.Subtotal);
        var inVat = ws.InputLines.Sum(x => x.VatAmount);
        var eligVat = ws.InputVatGl > 0 ? ws.InputVatGl : ws.EligibleInputVatInvoices;

        var payable40 = Math.Max(0m, outVat - eligVat - carryPrev22);
        var carry43 = Math.Max(0m, eligVat + carryPrev22 - outVat);
        var tt78Accepted = ws.OutputLines.Count(x => x.HiloSyncStatus == "CQT_ACCEPTED");
        var declNo = $"TK-{form.Replace("/", "")}-{pCode.Replace("-", "")}";

        var existing = await db.TaxDeclarations.FirstOrDefaultAsync(d => d.DeclarationNo == declNo);
        if (existing != null)
        {
            if (existing.Status == "Submitted")
                throw new InvalidOperationException($"Tờ khai {declNo} đã nộp chính thức.");
            existing.CarryForwardPrev22 = carryPrev22;
            existing.InputTaxable23 = inTaxable; existing.InputVat24 = inVat; existing.EligibleInputVat25 = eligVat;
            existing.OutputTaxable34 = outTaxable; existing.OutputVat35 = outVat;
            existing.TaxPayable40 = payable40; existing.CarryForwardNext43 = carry43;
            existing.Tt78AcceptedCount = tt78Accepted;
            await db.SaveChangesAsync();
            return existing;
        }

        var decl = new TaxDeclaration
        {
            DeclarationNo = declNo, FormCode = form, PeriodCode = pCode, FromDate = from, ToDate = to,
            CarryForwardPrev22 = carryPrev22, InputTaxable23 = inTaxable, InputVat24 = inVat, EligibleInputVat25 = eligVat,
            OutputTaxable34 = outTaxable, OutputVat35 = outVat, TaxPayable40 = payable40, CarryForwardNext43 = carry43,
            Tt78AcceptedCount = tt78Accepted, Status = "Draft",
            Notes = $"Tổng hợp từ {ws.OutputLines.Count} HĐ đầu ra (TT78 CQT: {tt78Accepted}) & {ws.InputLines.Count} HĐ đầu vào"
        };
        db.TaxDeclarations.Add(decl);
        await AddAuditAsync("GENERATE_TAX_DECL", "TaxDeclaration", declNo, actor, $"Lập tờ khai {form} kỳ {pCode}: Phải nộp [40]={payable40:N0}đ");
        await db.SaveChangesAsync();
        return decl;
    }

    public async Task<TaxDeclaration> SubmitTaxDeclarationAsync(int id, string actor)
    {
        var decl = await db.TaxDeclarations.FirstOrDefaultAsync(d => d.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy tờ khai thuế.");
        if (decl.Status == "Submitted")
            throw new InvalidOperationException($"Tờ khai {decl.DeclarationNo} đã nộp lúc {decl.SubmittedAt:dd/MM/yyyy HH:mm}.");
        decl.Status = "Submitted";
        decl.SubmittedAt = DateTime.Now;
        await AddAuditAsync("SUBMIT_TAX_DECL", "TaxDeclaration", decl.DeclarationNo, actor, $"Nộp tờ khai {decl.FormCode} kỳ {decl.PeriodCode}");
        await db.SaveChangesAsync();
        return decl;
    }

    public async Task<PagedResult<OpeningBalance>> QueryOpeningBalancesAsync(int? year, string? search, int page, int pageSize)
    {
        var list = await db.OpeningBalances.AsNoTracking().OrderBy(o => o.AccountCode).ToListAsync();
        if (year.HasValue) list = list.Where(o => o.FiscalYear == year.Value).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(o => o.AccountCode.Contains(s, StringComparison.OrdinalIgnoreCase) || o.AccountName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<OpeningBalance> SaveOpeningBalanceAsync(OpeningBalance input)
    {
        if (string.IsNullOrWhiteSpace(input.AccountCode)) throw new InvalidOperationException("Cần chọn mã tài khoản.");
        if (input.Id > 0)
        {
            var row = await db.OpeningBalances.FirstOrDefaultAsync(x => x.Id == input.Id) ?? throw new InvalidOperationException("Không tìm thấy số dư đầu kỳ.");
            row.AccountCode = input.AccountCode.Trim(); row.AccountName = input.AccountName?.Trim() ?? row.AccountCode;
            row.FiscalYear = input.FiscalYear > 2000 ? input.FiscalYear : DateTime.Today.Year;
            row.DebitVnd = input.DebitVnd; row.CreditVnd = input.CreditVnd; row.IsLocked = input.IsLocked;
            await db.SaveChangesAsync(); return row;
        }
        db.OpeningBalances.Add(input); await db.SaveChangesAsync(); return input;
    }

    public async Task DeleteOpeningBalanceAsync(int id)
    {
        var row = await db.OpeningBalances.FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Không tìm thấy số dư.");
        db.OpeningBalances.Remove(row); await db.SaveChangesAsync();
    }

    public async Task<PagedResult<AccountingItem>> QueryItemsAsync(string? search, int page, int pageSize)
    {
        var list = await db.AccountingItems.AsNoTracking().OrderBy(i => i.Sku).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(i => i.Sku.Contains(s, StringComparison.OrdinalIgnoreCase) || i.ItemName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<AccountingItem> SaveItemAsync(AccountingItem input)
    {
        if (string.IsNullOrWhiteSpace(input.Sku) || string.IsNullOrWhiteSpace(input.ItemName))
            throw new InvalidOperationException("Mã SKU và Tên hàng hóa là bắt buộc.");
        var sku = input.Sku.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.AccountingItems.FirstOrDefaultAsync(x => x.Id == input.Id) ?? throw new InvalidOperationException("Không tìm thấy vật tư/hàng hóa.");
            row.Sku = sku; row.ItemName = input.ItemName.Trim(); row.ItemType = input.ItemType; row.Unit = input.Unit;
            row.CostingMethod = input.CostingMethod; row.InventoryAccount = input.InventoryAccount;
            row.RevenueAccount = input.RevenueAccount; row.CogsAccount = input.CogsAccount;
            row.StandardCost = input.StandardCost; row.StockQty = input.StockQty; row.IsActive = input.IsActive;
            await db.SaveChangesAsync(); return row;
        }
        if (await db.AccountingItems.AnyAsync(x => x.Sku == sku)) throw new InvalidOperationException($"SKU '{sku}' đã tồn tại.");
        input.Sku = sku; db.AccountingItems.Add(input); await db.SaveChangesAsync(); return input;
    }

    public async Task DeleteItemAsync(int id)
    {
        var row = await db.AccountingItems.FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Không tìm thấy SKU.");
        db.AccountingItems.Remove(row); await db.SaveChangesAsync();
    }

    public async Task<PagedResult<PostingTemplate>> QueryPostingTemplatesAsync(string? search, int page, int pageSize)
    {
        var list = await db.PostingTemplates.AsNoTracking().OrderBy(p => p.TemplateCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(p => p.TemplateCode.Contains(s, StringComparison.OrdinalIgnoreCase) || p.TemplateName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<PostingTemplate> SavePostingTemplateAsync(PostingTemplate input)
    {
        if (string.IsNullOrWhiteSpace(input.TemplateCode) || string.IsNullOrWhiteSpace(input.TemplateName))
            throw new InvalidOperationException("Mã mẫu và Tên mẫu định khoản là bắt buộc.");
        var code = input.TemplateCode.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.PostingTemplates.FirstOrDefaultAsync(x => x.Id == input.Id) ?? throw new InvalidOperationException("Không tìm thấy mẫu định khoản.");
            row.TemplateCode = code; row.TemplateName = input.TemplateName.Trim(); row.SourceApp = input.SourceApp;
            row.DebitAccount = input.DebitAccount; row.CreditAccount = input.CreditAccount; row.TaxAccount = input.TaxAccount;
            row.AutoPostMode = input.AutoPostMode; row.IsActive = input.IsActive;
            await db.SaveChangesAsync(); return row;
        }
        if (await db.PostingTemplates.AnyAsync(x => x.TemplateCode == code)) throw new InvalidOperationException($"Mã mẫu '{code}' đã tồn tại.");
        input.TemplateCode = code; db.PostingTemplates.Add(input); await db.SaveChangesAsync(); return input;
    }

    public async Task DeletePostingTemplateAsync(int id)
    {
        var row = await db.PostingTemplates.FirstOrDefaultAsync(x => x.Id == id) ?? throw new InvalidOperationException("Không tìm thấy mẫu.");
        db.PostingTemplates.Remove(row); await db.SaveChangesAsync();
    }

    public async Task<ControlTowerResult> GetControlTowerAsync()
    {
        var tb = await acc.TrialBalanceAsync();
        decimal Bal(string code) => tb.Where(r => r.Code.StartsWith(code)).Sum(r => r.Type.IsDebitNormal() ? r.ClosingDebit - r.ClosingCredit : r.ClosingCredit - r.ClosingDebit);

        var glAr = Bal("131");
        var glAp = Bal("331");
        var glCash = tb.Where(r => r.Code.StartsWith("111") || r.Code.StartsWith("112")).Sum(r => r.ClosingDebit - r.ClosingCredit);
        var glSales = tb.Where(r => r.Code == "511" || r.Code.StartsWith("3331")).Sum(r => r.ClosingCredit - r.ClosingDebit);

        var arAging = await acc.GetAgingReportAsync("AR");
        var apAging = await acc.GetAgingReportAsync("AP");
        var bankOpen = (await db.BankAccounts.Select(b => b.OpeningBalance).ToListAsync()).Sum();
        var invs = await db.ArApInvoices.AsNoTracking().Where(i => i.InvoiceKind == "AR" && i.HiloSyncStatus == "CQT_ACCEPTED").ToListAsync();
        var tt78Total = invs.Sum(i => i.TotalAmount);
        var pendingDraft = await db.JournalEntries.CountAsync(e => e.Status == "Draft" || e.Status == "PendingApproval");
        var failedInbox = await db.IntegrationInboxEvents.CountAsync(e => e.Status == "Failed");
        var events = await db.IntegrationInboxEvents.AsNoTracking().OrderByDescending(e => e.ReceivedAt).Take(20).ToListAsync();

        var checks = new List<ControlTowerCheckRow>
        {
            new("CTRL-131", "Đối soát Sổ cái TK 131 ↔ Công nợ Phải thu AR", glAr, arAging.TotalRemaining, glAr - arAging.TotalRemaining, glAr == arAging.TotalRemaining ? "Khớp" : "Cần rà soát chênh lịch sử", "Bao gồm các bút toán bán lẻ trực tiếp chưa tách hóa đơn"),
            new("CTRL-331", "Đối soát Sổ cái TK 331 ↔ Công nợ Phải trả AP", glAp, apAging.TotalRemaining, glAp - apAging.TotalRemaining, glAp == apAging.TotalRemaining ? "Khớp" : "Cần rà soát", "Đối chiếu tờ khai NK & HĐ đầu vào"),
            new("CTRL-111-112", "Kiểm soát Quỹ 111 + Ngân hàng 112", glCash, glCash, 0m, "Chưa có số kiểm kê", $"Chỉ là số dư sổ cái. Số đầu kỳ khai trên tài khoản ngân hàng: {bankOpen:N0}đ"),
            new("CTRL-TT78", "Đối soát HĐĐT TT78 Đã cấp mã CQT ↔ TK 511 + 3331", glSales, tt78Total, glSales - tt78Total, tt78Total > 0 ? "Đang đồng bộ" : "Chờ phát hành", $"{invs.Count} hóa đơn đã có mã CQT Hilo")
        };

        return new ControlTowerResult(glAr, arAging.TotalRemaining, glAp, apAging.TotalRemaining, glCash, glCash, tt78Total, glSales, pendingDraft, failedInbox, checks, events);
    }

    public async Task<IntegrationInboxEvent> IngestIntegrationEventAsync(IntegrationInboxEvent input)
    {
        if (string.IsNullOrWhiteSpace(input.EventId))
            input.EventId = $"EVT-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var existing = await db.IntegrationInboxEvents.FirstOrDefaultAsync(e => e.EventId == input.EventId);
        if (existing != null) return existing; // Idempotent

        if (input.Amount > 0 && input.EventType == "ORDER_DELIVERED")
        {
            var net = Math.Round(input.Amount / 1.1m, 0);
            var vat = input.Amount - net;
            var jeId = await acc.PostSaleAsync(string.IsNullOrWhiteSpace(input.SourceApp) ? "Khách TMĐT" : input.SourceApp, net, vat, input.RefNo, "webhook");
            input.JournalEntryId = jeId;
        }
        input.Status = "Processed";
        input.ReceivedAt = DateTime.Now;
        input.ProcessedAt = DateTime.Now;
        db.IntegrationInboxEvents.Add(input);
        await AddAuditAsync("INGEST_WEBHOOK", "IntegrationInboxEvent", input.EventId, input.SourceApp, $"{input.EventType} · {input.RefNo} ({input.Amount:N0}đ)");
        await db.SaveChangesAsync();
        return input;
    }

    // ==================== 7. Bank Auto-Clearing Rules & VietQR Credit Webhook ====================

    public async Task<PagedResult<BankAutoClearingRule>> QueryBankAutoClearingRulesAsync(string? search, int page, int pageSize)
    {
        var list = await db.BankAutoClearingRules.AsNoTracking()
            .OrderBy(r => r.Priority).ThenBy(r => r.RuleCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(r =>
                r.RuleCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                || r.RuleName.Contains(s, StringComparison.OrdinalIgnoreCase)
                || r.BankCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                || r.RegexPattern.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<BankAutoClearingRule> SaveBankAutoClearingRuleAsync(BankAutoClearingRule input)
    {
        if (string.IsNullOrWhiteSpace(input.RuleCode) || string.IsNullOrWhiteSpace(input.RuleName))
            throw new InvalidOperationException("Mã quy tắc và Tên quy tắc gạch nợ là bắt buộc.");
        if (string.IsNullOrWhiteSpace(input.RegexPattern))
            throw new InvalidOperationException("Biểu thức Regex trích mã hóa đơn không được trống.");
        try
        {
            _ = new Regex(input.RegexPattern.Trim(), RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException($"Biểu thức Regex không hợp lệ: {ex.Message}");
        }

        var code = input.RuleCode.Trim().ToUpperInvariant();
        var debitAcc = string.IsNullOrWhiteSpace(input.DebitAccountCode) ? "112" : input.DebitAccountCode.Trim();
        var creditAcc = string.IsNullOrWhiteSpace(input.CreditAccountCode) ? "131" : input.CreditAccountCode.Trim();
        var matchField = input.MatchField is "Description" or "RefNo" or "Both" ? input.MatchField : "Description";

        if (input.Id > 0)
        {
            var row = await db.BankAutoClearingRules.FirstOrDefaultAsync(r => r.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy quy tắc gạch nợ tự động.");
            row.RuleCode = code;
            row.RuleName = input.RuleName.Trim();
            row.BankAccountId = input.BankAccountId;
            row.BankCode = string.IsNullOrWhiteSpace(input.BankCode) ? "ALL" : input.BankCode.Trim().ToUpperInvariant();
            row.RegexPattern = input.RegexPattern.Trim();
            row.MatchField = matchField;
            row.DebitAccountCode = debitAcc;
            row.CreditAccountCode = creditAcc;
            row.AmountToleranceVnd = Math.Max(0m, input.AmountToleranceVnd);
            row.Priority = Math.Max(1, input.Priority);
            row.AutoPost = input.AutoPost;
            row.IsActive = input.IsActive;
            row.Notes = input.Notes?.Trim();
            await db.SaveChangesAsync();
            return row;
        }

        if (await db.BankAutoClearingRules.AnyAsync(r => r.RuleCode == code))
            throw new InvalidOperationException($"Mã quy tắc '{code}' đã tồn tại.");

        input.RuleCode = code;
        input.RuleName = input.RuleName.Trim();
        input.BankCode = string.IsNullOrWhiteSpace(input.BankCode) ? "ALL" : input.BankCode.Trim().ToUpperInvariant();
        input.RegexPattern = input.RegexPattern.Trim();
        input.MatchField = matchField;
        input.DebitAccountCode = debitAcc;
        input.CreditAccountCode = creditAcc;
        input.AmountToleranceVnd = Math.Max(0m, input.AmountToleranceVnd);
        input.Priority = Math.Max(1, input.Priority);
        input.CreatedAt = DateTime.Now;
        db.BankAutoClearingRules.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteBankAutoClearingRuleAsync(int id)
    {
        var row = await db.BankAutoClearingRules.FirstOrDefaultAsync(r => r.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy quy tắc gạch nợ tự động.");
        db.BankAutoClearingRules.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<BankAutoClearResult> ProcessBankCreditAutoClearAsync(BankCreditWebhookReq req, string actor)
    {
        if (req.Amount <= 0)
            throw new InvalidOperationException("Số tiền báo Có ngân hàng (Amount) phải lớn hơn 0.");

        var refNo = string.IsNullOrWhiteSpace(req.RefNo)
            ? $"VQR-{DateTime.UtcNow:yyMMddHHmmss}-{Random.Shared.Next(100, 999)}"
            : req.RefNo.Trim();
        var eventId = string.IsNullOrWhiteSpace(req.EventId) ? $"WH-ACR-{refNo}" : req.EventId.Trim();
        var desc = req.Description?.Trim() ?? "";
        var txnDate = req.TxnDate?.Date ?? DateTime.Today;
        var sourceApp = string.IsNullOrWhiteSpace(req.SourceApp) ? "VietQR-Webhook" : req.SourceApp.Trim();
        var effectiveActor = string.IsNullOrWhiteSpace(req.Actor) ? actor : req.Actor.Trim();

        // Idempotent guard against duplicate webhook deliveries
        var existingInbox = await db.IntegrationInboxEvents.FirstOrDefaultAsync(e => e.EventId == eventId);
        if (existingInbox != null)
        {
            var prevJe = existingInbox.JournalEntryId.HasValue
                ? await db.JournalEntries.AsNoTracking().FirstOrDefaultAsync(j => j.Id == existingInbox.JournalEntryId.Value)
                : null;
            var prevLine = await db.BankStatementLines.AsNoTracking().FirstOrDefaultAsync(b => b.RefNo == refNo);
            return new BankAutoClearResult(
                Matched: existingInbox.Status == "Processed" && existingInbox.JournalEntryId.HasValue,
                IdempotentHit: true,
                EventId: existingInbox.EventId,
                RefNo: existingInbox.RefNo,
                WebhookAmount: existingInbox.Amount,
                ClearedAmount: existingInbox.JournalEntryId.HasValue ? existingInbox.Amount : 0m,
                ExtractedInvoiceCode: null,
                MatchedRuleCode: null,
                MatchedRuleName: null,
                InvoiceId: prevLine?.MatchedInvoiceId,
                InvoiceNo: null,
                PartnerName: prevLine?.CounterpartyName,
                JournalEntryId: existingInbox.JournalEntryId,
                EntryNo: prevJe?.EntryNo,
                AllocationNo: null,
                BankStatementLineId: prevLine?.Id,
                Status: existingInbox.Status,
                Message: $"Sự kiện webhook '{eventId}' đã được xử lý trước đó (Idempotent).");
        }

        var bank = await ResolveBankAccountAsync(req.BankAccountId, req.BankCode, req.AccountNumber);
        var rules = await db.BankAutoClearingRules
            .Where(r => r.IsActive)
            .OrderBy(r => r.Priority).ThenBy(r => r.Id)
            .ToListAsync();

        var openArInvoices = (await db.ArApInvoices
            .Where(i => i.InvoiceKind == "AR" && i.Status != "Draft" && i.Status != "Cancelled")
            .ToListAsync())
            .Where(i => i.RemainingAmount > 0)
            .ToList();

        BankAutoClearingRule? matchedRule = null;
        string? extractedCode = null;
        ArApInvoice? matchedInvoice = null;

        foreach (var rule in rules)
        {
            if (rule.BankAccountId.HasValue && bank != null && rule.BankAccountId.Value != bank.Id)
                continue;
            if (!string.Equals(rule.BankCode, "ALL", StringComparison.OrdinalIgnoreCase) && bank != null &&
                !string.Equals(rule.BankCode, bank.BankCode, StringComparison.OrdinalIgnoreCase))
                continue;

            var code = TryExtractInvoiceCode(rule.RegexPattern, rule.MatchField, desc, refNo);
            if (string.IsNullOrWhiteSpace(code)) continue;

            extractedCode ??= code;
            var inv = openArInvoices.FirstOrDefault(i => i.InvoiceNo.Equals(code, StringComparison.OrdinalIgnoreCase))
                ?? OnlyOne(openArInvoices.Where(i => code.Contains(i.InvoiceNo, StringComparison.OrdinalIgnoreCase) || i.InvoiceNo.Contains(code, StringComparison.OrdinalIgnoreCase)));

            if (inv != null)
            {
                matchedRule = rule;
                extractedCode = inv.InvoiceNo;
                matchedInvoice = inv;
                break;
            }
        }

        if (matchedInvoice == null || matchedRule == null)
        {
            var unmatchedLine = new BankStatementLine
            {
                BankAccountId = bank?.Id ?? 0,
                BankAccountCode = bank?.Code ?? (req.BankCode ?? "VCB-VND"),
                TxnDate = txnDate,
                RefNo = refNo,
                CounterpartyName = req.CounterpartyName?.Trim(),
                Description = desc,
                Inflow = req.Amount,
                Outflow = 0m,
                MatchStatus = "Unmatched"
            };
            db.BankStatementLines.Add(unmatchedLine);
            db.IntegrationInboxEvents.Add(new IntegrationInboxEvent
            {
                EventId = eventId,
                SourceApp = sourceApp,
                EventType = "BANK_CREDIT_UNMATCHED",
                RefNo = refNo,
                Description = desc,
                Amount = req.Amount,
                Status = "Pending",
                ReceivedAt = DateTime.Now
            });
            await AddAuditAsync("WEBHOOK_AUTO_CLEAR_UNMATCHED", "BankStatementLine", refNo, effectiveActor,
                $"Chưa khớp được HĐ từ webhook {refNo} ({req.Amount:N0}đ). Mã trích xuất: {extractedCode ?? "không có"}");
            await db.SaveChangesAsync();

            return new BankAutoClearResult(
                Matched: false,
                IdempotentHit: false,
                EventId: eventId,
                RefNo: refNo,
                WebhookAmount: req.Amount,
                ClearedAmount: 0m,
                ExtractedInvoiceCode: extractedCode,
                MatchedRuleCode: null,
                MatchedRuleName: null,
                InvoiceId: null,
                InvoiceNo: null,
                PartnerName: req.CounterpartyName,
                JournalEntryId: null,
                EntryNo: null,
                AllocationNo: null,
                BankStatementLineId: unmatchedLine.Id,
                Status: "Unmatched",
                Message: extractedCode == null
                    ? $"Không trích xuất được mã hóa đơn từ nội dung '{desc}'. Đã lưu sao kê Unmatched."
                    : $"Đã trích xuất mã '{extractedCode}' nhưng không tìm thấy hóa đơn AR 131 còn dư nợ khớp.");
        }

        // Reconcile AR 131 & generate Phiếu thu (112 / 131)
        var remain = matchedInvoice.RemainingAmount;
        var clearAmount = Math.Min(req.Amount, remain);
        var debitAcc = string.IsNullOrWhiteSpace(matchedRule.DebitAccountCode)
            ? (bank?.GlAccountCode.StartsWith("11") == true ? bank.GlAccountCode : "112")
            : matchedRule.DebitAccountCode.Trim();
        var creditAcc = string.IsNullOrWhiteSpace(matchedRule.CreditAccountCode) ? "131" : matchedRule.CreditAccountCode.Trim();

        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        var allocSeq = await db.PaymentAllocations.CountAsync() + 1;
        var allocNo = $"PT-{txnDate:yyMM}-{allocSeq:D4}";
        var noteText = $"Gạch nợ tự động VietQR [{matchedRule.RuleCode}] — {matchedInvoice.InvoiceNo} ({refNo})";

        var je = new JournalEntry
        {
            Date = txnDate,
            Description = $"Phiếu thu tự động {matchedInvoice.InvoiceNo} — {matchedInvoice.PartnerName}",
            RefNo = refNo,
            CreatedBy = effectiveActor,
            EntryType = "Payment",
            Status = matchedRule.AutoPost ? "Posted" : "Draft",
            Lines =
            [
                new JournalLine
                {
                    AccountCode = debitAcc,
                    Debit = clearAmount,
                    BankAccountId = bank?.Id,
                    Note = $"Thu tiền báo Có NH ({bank?.Code ?? matchedRule.BankCode}) — {refNo}"
                },
                new JournalLine
                {
                    AccountCode = creditAcc,
                    Credit = clearAmount,
                    PartnerId = matchedInvoice.PartnerId,
                    Note = noteText
                }
            ]
        };

        int jeId;
        if (matchedRule.AutoPost)
        {
            jeId = await acc.PostAsync(je);
        }
        else
        {
            var draft = await acc.CreateDraftAsync(je, submitForApproval: true);
            jeId = draft.Id;
        }

        if (req.Amount > clearAmount)
            await acc.PostAsync(AdvanceEntry(txnDate, refNo, matchedInvoice, req.Amount - clearAmount, bank?.Id, effectiveActor));

        matchedInvoice.PaidAmount += clearAmount;
        matchedInvoice.Status = matchedInvoice.PaidAmount >= matchedInvoice.TotalAmount ? "Paid" : "PartiallyPaid";

        var allocation = new PaymentAllocation
        {
            AllocationNo = allocNo,
            PaymentDate = txnDate,
            InvoiceId = matchedInvoice.Id,
            InvoiceNo = matchedInvoice.InvoiceNo,
            PartnerId = matchedInvoice.PartnerId,
            PaymentKind = "Receipt",
            Amount = clearAmount,
            PaymentMethod = "BankTransfer",
            BankRef = refNo,
            JournalEntryId = jeId,
            Notes = noteText
        };
        db.PaymentAllocations.Add(allocation);

        var bankLine = new BankStatementLine
        {
            BankAccountId = bank?.Id ?? 0,
            BankAccountCode = bank?.Code ?? (req.BankCode ?? "VCB-VND"),
            TxnDate = txnDate,
            RefNo = refNo,
            PartnerId = matchedInvoice.PartnerId,
            CounterpartyName = string.IsNullOrWhiteSpace(req.CounterpartyName) ? matchedInvoice.PartnerName : req.CounterpartyName.Trim(),
            Description = desc,
            Inflow = req.Amount,
            Outflow = 0m,
            MatchStatus = "AutoMatched",
            MatchedEntryId = jeId,
            MatchedInvoiceId = matchedInvoice.Id
        };
        db.BankStatementLines.Add(bankLine);

        matchedRule.MatchCount += 1;
        matchedRule.LastMatchedAt = DateTime.Now;

        // Sync ArDunningSchedule if one exists for this invoice
        var linkedSchedules = await db.ArDunningSchedules
            .Where(s => s.InvoiceId == matchedInvoice.Id || s.InvoiceNo == matchedInvoice.InvoiceNo)
            .ToListAsync();
        foreach (var sch in linkedSchedules)
        {
            sch.RemainingAmount = matchedInvoice.RemainingAmount;
            if (matchedInvoice.RemainingAmount <= 0) sch.Status = "Paid";
            sch.UpdatedAt = DateTime.Now;
        }

        db.IntegrationInboxEvents.Add(new IntegrationInboxEvent
        {
            EventId = eventId,
            SourceApp = sourceApp,
            EventType = "BANK_CREDIT_AUTO_CLEAR",
            RefNo = refNo,
            Description = noteText,
            Amount = clearAmount,
            Status = "Processed",
            JournalEntryId = jeId,
            ReceivedAt = DateTime.Now,
            ProcessedAt = DateTime.Now
        });

        await AddAuditAsync("WEBHOOK_AUTO_CLEAR", "ArApInvoice", matchedInvoice.InvoiceNo, effectiveActor,
            $"Khớp tự động {refNo} ({clearAmount:N0}đ) theo rule {matchedRule.RuleCode} -> {allocNo} / {je.EntryNo}");
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();

        return new BankAutoClearResult(
            Matched: true,
            IdempotentHit: false,
            EventId: eventId,
            RefNo: refNo,
            WebhookAmount: req.Amount,
            ClearedAmount: clearAmount,
            ExtractedInvoiceCode: extractedCode,
            MatchedRuleCode: matchedRule.RuleCode,
            MatchedRuleName: matchedRule.RuleName,
            InvoiceId: matchedInvoice.Id,
            InvoiceNo: matchedInvoice.InvoiceNo,
            PartnerName: matchedInvoice.PartnerName,
            JournalEntryId: jeId,
            EntryNo: je.EntryNo,
            AllocationNo: allocNo,
            BankStatementLineId: bankLine.Id,
            Status: matchedInvoice.Status,
            Message: $"Đã tự động gạch nợ {matchedInvoice.InvoiceNo} ({clearAmount:N0}đ) và sinh Phiếu thu {je.EntryNo} ({debitAcc}/{creditAcc}).");
    }

    /// <summary>Mã gần giống chỉ được dùng khi trỏ về đúng một hóa đơn; hai ứng viên trở lên thì để người xử lý.</summary>
    private static ArApInvoice? OnlyOne(IEnumerable<ArApInvoice> found)
    {
        var two = found.Take(2).ToList();
        return two.Count == 1 ? two[0] : null;
    }

    private async Task<BankAccount?> ResolveBankAccountAsync(int? bankAccountId, string? bankCode, string? accountNumber)
    {
        var banks = await db.BankAccounts.AsNoTracking()
            .Where(b => b.IsActive)
            .OrderByDescending(b => b.IsDefault).ThenBy(b => b.Id)
            .ToListAsync();
        if (bankAccountId is > 0)
            return banks.FirstOrDefault(b => b.Id == bankAccountId.Value);
        if (!string.IsNullOrWhiteSpace(accountNumber))
        {
            var byAcc = banks.FirstOrDefault(b => b.AccountNumber.Equals(accountNumber.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byAcc != null) return byAcc;
        }
        if (!string.IsNullOrWhiteSpace(bankCode))
        {
            var byCode = banks.FirstOrDefault(b =>
                b.BankCode.Equals(bankCode.Trim(), StringComparison.OrdinalIgnoreCase)
                || b.Code.Equals(bankCode.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byCode != null) return byCode;
        }
        return banks.FirstOrDefault(b => b.AccountKind == "Bank" && b.IsDefault) ?? banks.FirstOrDefault(b => b.AccountKind == "Bank");
    }

    private static string? TryExtractInvoiceCode(string pattern, string matchField, string description, string refNo)
    {
        string? RunOn(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            var m = Regex.Match(input, pattern, RegexOptions.IgnoreCase, TimeSpan.FromMilliseconds(200));
            if (!m.Success) return null;
            var val = m.Groups.Count > 1 && m.Groups[1].Success ? m.Groups[1].Value : m.Value;
            return val.Trim().ToUpperInvariant();
        }

        if (matchField == "RefNo") return RunOn(refNo);
        if (matchField == "Both") return RunOn(description) ?? RunOn(refNo);
        return RunOn(description);
    }

    // ==================== 8. AR Aging Dunning Schedules & Dynamic VietQR Batch ====================

    public async Task<ArDunningScheduleOverview> GetArDunningSchedulesAsync(string? bucket, string? status, string? search)
    {
        await SyncOpenArInvoicesToDunningSchedulesAsync();

        var all = (await db.ArDunningSchedules.AsNoTracking().ToListAsync())
            .OrderByDescending(s => s.DaysOverdue).ThenByDescending(s => s.RemainingAmount)
            .ToList();

        IEnumerable<ArDunningSchedule> q = all;
        if (!string.IsNullOrWhiteSpace(bucket) && !bucket.Equals("all", StringComparison.OrdinalIgnoreCase))
            q = q.Where(s => s.AgingBucket.Equals(bucket.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            q = q.Where(s => s.Status.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(s =>
                s.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.PartnerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.PartnerCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.ScheduleCode.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = q.ToList();
        var active = all.Where(s => s.Status != "Paid" && s.RemainingAmount > 0).ToList();
        return new ArDunningScheduleOverview(
            Items: filtered,
            TotalCount: filtered.Count,
            TotalRemaining: active.Sum(s => s.RemainingAmount),
            OverdueRemaining: active.Where(s => s.DaysOverdue > 0).Sum(s => s.RemainingAmount),
            Over30Count: active.Count(s => s.DaysOverdue > 30),
            SentSchedulesCount: all.Count(s => s.SentCount > 0));
    }

    public async Task<ArDunningBatchResult> SendArDunningBatchAsync(ArDunningBatchReq req, string actor)
    {
        await SyncOpenArInvoicesToDunningSchedulesAsync(req.BankAccountId);

        var bank = await ResolveBankAccountAsync(req.BankAccountId, null, null);
        if (string.IsNullOrWhiteSpace(bank?.AccountNumber) || string.IsNullOrWhiteSpace(bank.VietQrBin))
            throw new InvalidOperationException("Chưa khai tài khoản ngân hàng nhận tiền (kèm mã BIN VietQR), không thể gửi mã VietQR cho khách.");
        var bin = bank?.VietQrBin ?? "";
        var accNo = bank?.AccountNumber ?? "";
        var accName = bank?.AccountHolder ?? "";
        var channel = string.IsNullOrWhiteSpace(req.Channel) ? "Email Brevo + Zalo ZNS" : req.Channel.Trim();
        var effectiveActor = string.IsNullOrWhiteSpace(req.Actor) ? actor : req.Actor.Trim();

        var allOpen = (await db.ArDunningSchedules
            .Where(s => s.Status != "Paid")
            .ToListAsync())
            .Where(s => s.RemainingAmount > 0)
            .OrderByDescending(s => s.DaysOverdue).ThenByDescending(s => s.RemainingAmount)
            .ToList();

        IEnumerable<ArDunningSchedule> targets = allOpen;
        if (req.ScheduleIds is { Count: > 0 })
        {
            var idSet = req.ScheduleIds.ToHashSet();
            targets = targets.Where(s => idSet.Contains(s.Id));
        }
        else if (req.InvoiceIds is { Count: > 0 })
        {
            var invSet = req.InvoiceIds.ToHashSet();
            targets = targets.Where(s => s.InvoiceId.HasValue && invSet.Contains(s.InvoiceId.Value));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(req.AgingBucket) && !req.AgingBucket.Equals("all", StringComparison.OrdinalIgnoreCase))
                targets = targets.Where(s => s.AgingBucket.Equals(req.AgingBucket.Trim(), StringComparison.OrdinalIgnoreCase));
            if (req.MinDaysOverdue is > 0)
                targets = targets.Where(s => s.DaysOverdue >= req.MinDaysOverdue.Value);
        }

        var selected = targets.ToList();
        if (selected.Count == 0)
            throw new InvalidOperationException("Không có hóa đơn công nợ AR 131 quá hạn/chưa tất toán phù hợp để gửi nhắc nợ.");

        var now = DateTime.Now;
        var batchRef = $"DUNB-{now:yyMMddHHmmss}";
        var resultItems = new List<ArDunningBatchItemResult>(selected.Count);

        foreach (var sch in selected)
        {
            var nextLevel = sch.SentCount == 0 ? sch.StageLevel : Math.Min(4, sch.StageLevel + 1);
            var stageLabel = StageLabelForLevel(nextLevel);
            var addInfo = $"TT {sch.InvoiceNo} {sch.PartnerCode}".Trim();
            var qrUrl = VietQrPayloadHelper.BuildVietQrImageUrl(bin, accNo, sch.RemainingAmount, addInfo, accName);
            var qrPayload = VietQrPayloadHelper.BuildEmvCoPayload(bin, accNo, (long)Math.Round(sch.RemainingAmount, 0, MidpointRounding.AwayFromZero), sch.InvoiceNo, accName);

            sch.StageLevel = nextLevel;
            sch.EscalationStage = stageLabel;
            sch.Channel = channel;
            sch.BankBin = bin;
            sch.BankAccountNo = accNo;
            sch.BankAccountName = accName;
            sch.VietQrUrl = qrUrl;
            sch.VietQrPayload = qrPayload;
            sch.Status = nextLevel >= 4 ? "Escalated" : "Sent";
            sch.SentCount += 1;
            sch.LastSentAt = now;
            sch.NextRunDate = DateTime.Today.AddDays(nextLevel >= 4 ? 1 : 3);
            sch.LastBatchRef = batchRef;
            if (!string.IsNullOrWhiteSpace(req.Note)) sch.Notes = req.Note.Trim();
            sch.UpdatedAt = now;

            resultItems.Add(new ArDunningBatchItemResult(
                sch.Id, sch.ScheduleCode, sch.InvoiceId, sch.InvoiceNo, sch.PartnerName,
                sch.AgingBucket, sch.DaysOverdue, sch.RemainingAmount,
                sch.StageLevel, sch.EscalationStage, sch.Channel,
                sch.VietQrUrl, sch.VietQrPayload, sch.Status));
        }

        var totalAmt = selected.Sum(s => s.RemainingAmount);
        await AddAuditAsync("SEND_AR_DUNNING_BATCH", "ArDunningSchedule", batchRef, effectiveActor,
            $"Gửi lô nhắc nợ AR {batchRef}: {selected.Count} hóa đơn ({totalAmt:N0}đ) kèm VietQR qua {channel}");
        await db.SaveChangesAsync();

        return new ArDunningBatchResult(
            BatchRef: batchRef,
            SentCount: resultItems.Count,
            TotalAmount: totalAmt,
            Channel: channel,
            SentAt: now,
            Items: resultItems,
            Message: $"Đã phát hành lô nhắc nợ {batchRef} cho {resultItems.Count} hóa đơn AR 131 ({totalAmt:N0}đ) kèm mã VietQR động qua {channel}.");
    }

    private async Task SyncOpenArInvoicesToDunningSchedulesAsync(int? bankAccountId = null)
    {
        var bank = await ResolveBankAccountAsync(bankAccountId, null, null);
        var bin = bank?.VietQrBin ?? "";
        var accNo = bank?.AccountNumber ?? "";
        var accName = bank?.AccountHolder ?? "";

        var invoices = await db.ArApInvoices.AsNoTracking()
            .Where(i => i.InvoiceKind == "AR" && i.Status != "Draft" && i.Status != "Cancelled")
            .ToListAsync();
        var partners = await db.Partners.AsNoTracking().ToDictionaryAsync(p => p.Id);
        var existing = await db.ArDunningSchedules.ToListAsync();
        var byInvoiceId = existing.Where(s => s.InvoiceId.HasValue).ToDictionary(s => s.InvoiceId!.Value);
        var byInvoiceNo = existing.ToDictionary(s => s.InvoiceNo, StringComparer.OrdinalIgnoreCase);

        var today = DateTime.Today;
        var changed = false;
        var seq = existing.Count + 1;

        foreach (var inv in invoices)
        {
            var remain = inv.RemainingAmount;
            var days = Math.Max(0, (today - inv.DueDate.Date).Days);
            var bucket = ComputeAgingBucketVi(days);
            partners.TryGetValue(inv.PartnerId, out var partner);

            if (!byInvoiceId.TryGetValue(inv.Id, out var sch))
                byInvoiceNo.TryGetValue(inv.InvoiceNo, out sch);

            if (sch == null)
            {
                if (remain <= 0) continue;
                var level = days > 60 ? 4 : days > 30 ? 3 : days > 0 ? 2 : 1;
                var addInfo = $"TT {inv.InvoiceNo} {inv.PartnerCode}".Trim();
                sch = new ArDunningSchedule
                {
                    ScheduleCode = $"DUN-{today:yyMM}-{seq:D4}",
                    InvoiceId = inv.Id,
                    InvoiceNo = inv.InvoiceNo,
                    PartnerId = inv.PartnerId,
                    PartnerCode = inv.PartnerCode,
                    PartnerName = inv.PartnerName,
                    ContactEmail = partner?.Email ?? "",
                    ContactPhone = partner?.Phone ?? "",
                    DueDate = inv.DueDate,
                    DaysOverdue = days,
                    AgingBucket = bucket,
                    StageLevel = level,
                    EscalationStage = StageLabelForLevel(level),
                    Channel = "Email Brevo + Zalo ZNS",
                    RemainingAmount = remain,
                    BankBin = bin,
                    BankAccountNo = accNo,
                    BankAccountName = accName,
                    VietQrUrl = VietQrPayloadHelper.BuildVietQrImageUrl(bin, accNo, remain, addInfo, accName),
                    VietQrPayload = VietQrPayloadHelper.BuildEmvCoPayload(bin, accNo, (long)Math.Round(remain, 0, MidpointRounding.AwayFromZero), inv.InvoiceNo, accName),
                    Status = "Pending",
                    NextRunDate = today.AddDays(days > 30 ? 1 : 3),
                    Notes = inv.Notes
                };
                db.ArDunningSchedules.Add(sch);
                byInvoiceNo[inv.InvoiceNo] = sch;
                seq++;
                changed = true;
            }
            else
            {
                if (sch.RemainingAmount != remain || sch.DaysOverdue != days || sch.AgingBucket != bucket || (remain <= 0 && sch.Status != "Paid"))
                {
                    sch.InvoiceId ??= inv.Id;
                    sch.RemainingAmount = remain;
                    sch.DaysOverdue = days;
                    sch.AgingBucket = bucket;
                    if (remain <= 0)
                    {
                        sch.Status = "Paid";
                    }
                    else
                    {
                        var addInfo = $"TT {inv.InvoiceNo} {inv.PartnerCode}".Trim();
                        sch.VietQrUrl = VietQrPayloadHelper.BuildVietQrImageUrl(sch.BankBin, sch.BankAccountNo, remain, addInfo, sch.BankAccountName);
                        sch.VietQrPayload = VietQrPayloadHelper.BuildEmvCoPayload(sch.BankBin, sch.BankAccountNo, (long)Math.Round(remain, 0, MidpointRounding.AwayFromZero), inv.InvoiceNo, sch.BankAccountName);
                    }
                    sch.UpdatedAt = DateTime.Now;
                    changed = true;
                }
            }
        }

        if (changed) await db.SaveChangesAsync();
    }

    private static string ComputeAgingBucketVi(int days) => days <= 0 ? "Trong hạn"
        : days <= 30 ? "1-30 ngày"
        : days <= 60 ? "31-60 ngày"
        : days <= 90 ? "61-90 ngày"
        : ">90 ngày";

    private static string StageLabelForLevel(int level) => level switch
    {
        <= 1 => "Nhắc nhẹ trước hạn",
        2 => "Nhắc lần 1 + VietQR",
        3 => "Cảnh báo quá hạn lần 2",
        _ => "Chuyển thu hồi công nợ"
    };
}

public static class VietQrPayloadHelper
{
    public static string BuildVietQrImageUrl(string bankBin, string accountNo, decimal amount, string addInfo, string accountName)
    {
        if (string.IsNullOrWhiteSpace(bankBin) || string.IsNullOrWhiteSpace(accountNo)) return "";
        var bin = bankBin.Trim();
        var acc = accountNo.Trim();
        var amt = Math.Max(0, (long)Math.Round(amount, 0, MidpointRounding.AwayFromZero));
        var infoEsc = Uri.EscapeDataString(addInfo.Trim());
        var nameEsc = Uri.EscapeDataString((accountName ?? "").Trim());
        return $"https://img.vietqr.io/image/{bin}-{acc}-compact2.png?amount={amt}&addInfo={infoEsc}&accountName={nameEsc}";
    }

    public static string BuildEmvCoPayload(string bankBin, string accountNumber, long amountVnd, string txnRef, string? merchantName = null)
    {
        if (string.IsNullOrWhiteSpace(bankBin) || string.IsNullOrWhiteSpace(accountNumber)) return "";
        var bin = bankBin.Trim();
        var acct = accountNumber.Trim();
        var bankInfo = Tlv("00", bin) + Tlv("01", acct);
        var tag38 = Tlv("00", "A000000727") + Tlv("01", bankInfo) + Tlv("02", "QRIBFTTA");
        var cleanRef = new string((txnRef ?? "").Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_').ToArray());
        if (cleanRef.Length > 25) cleanRef = cleanRef[..25];
        var tag62 = Tlv("08", cleanRef);

        var sb = new StringBuilder();
        sb.Append(Tlv("00", "01"));
        sb.Append(Tlv("01", "12"));
        sb.Append(Tlv("38", tag38));
        sb.Append(Tlv("53", "704"));
        if (amountVnd > 0) sb.Append(Tlv("54", amountVnd.ToString()));
        sb.Append(Tlv("58", "VN"));
        if (!string.IsNullOrWhiteSpace(merchantName))
        {
            var mName = merchantName.Trim();
            if (mName.Length > 25) mName = mName[..25];
            sb.Append(Tlv("59", mName));
        }
        sb.Append(Tlv("62", tag62));
        sb.Append("6304");
        sb.Append(ComputeCrc16Ccitt(sb.ToString()));
        return sb.ToString();
    }

    private static string Tlv(string tag, string value) => $"{tag}{value.Length:D2}{value}";

    public static string ComputeCrc16Ccitt(string input)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(input))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc.ToString("X4");
    }
}

internal static class AccountTypeExt
{
    public static bool IsDebitNormal(this AccountType t) => t is AccountType.Asset or AccountType.Expense;
}
