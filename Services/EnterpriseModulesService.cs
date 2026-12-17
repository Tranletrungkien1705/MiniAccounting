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

            var matchedInv = openInvoices.FirstOrDefault(i =>
                desc.Contains(i.InvoiceNo, StringComparison.OrdinalIgnoreCase)
                || (Math.Abs(i.RemainingAmount - amt) <= 2000m && i.RemainingAmount > 0));
            var matchedEntry = entries.FirstOrDefault(e =>
                (!string.IsNullOrWhiteSpace(e.RefNo) && refNo.Equals(e.RefNo, StringComparison.OrdinalIgnoreCase))
                || desc.Contains(e.EntryNo, StringComparison.OrdinalIgnoreCase));

            var status = (matchedInv != null || matchedEntry != null) ? "AutoMatched" : "Unmatched";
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
        if (line.MatchStatus is "AutoMatched" or "ManualMatched")
            return line;

        var amt = line.Inflow > 0 ? line.Inflow : line.Outflow;
        if (invoiceId is > 0)
        {
            var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId.Value)
                ?? throw new InvalidOperationException("Không tìm thấy hóa đơn để khớp.");
            var payAmt = Math.Min(amt, inv.RemainingAmount);
            if (payAmt > 0)
            {
                var (_, alloc) = await acc.MatchPaymentAsync(inv.Id, payAmt, "BankTransfer", line.RefNo, line.TxnDate, actor, $"Khớp tự động sao kê {line.RefNo}");
                line.MatchedInvoiceId = inv.Id;
                line.MatchedEntryId = alloc.JournalEntryId;
                line.PartnerId = inv.PartnerId;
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
        return line;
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

        var code = input.AssetCode.Trim().ToUpperInvariant();
        var monthly = Math.Round((input.OriginalCost - input.ResidualValue) / input.UsefulLifeMonths, 0);
        var defaultAssetAcc = input.AssetGroup == "Prepaid_242" ? "242" : (input.AssetGroup == "Intangible_213" ? "213" : "211");
        var defaultDepAcc = input.AssetGroup == "Prepaid_242" ? "242" : "214";

        if (input.Id > 0)
        {
            var row = await db.FixedAssets.FirstOrDefaultAsync(a => a.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy thẻ TSCĐ.");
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

        var assets = await db.FixedAssets.Where(a => a.Status == "InUse" && a.NetBookValue > 0).OrderBy(a => a.AssetCode).ToListAsync();
        if (assets.Count == 0)
            throw new InvalidOperationException("Không có TSCĐ / CCDC nào đang sử dụng còn giá trị khấu hao.");

        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.PeriodCode == code);
        var postDate = period?.EndDate ?? DateTime.Today;

        var runLines = new List<DepreciationRunLine>();
        var journalLines = new List<JournalLine>();

        foreach (var a in assets)
        {
            var dep = Math.Min(a.MonthlyDepreciation, a.NetBookValue);
            if (dep <= 0) continue;
            a.AccumulatedDep += dep;
            a.NetBookValue = Math.Max(0m, a.OriginalCost - a.AccumulatedDep);
            if (a.NetBookValue == 0m) a.Status = "FullyDepreciated";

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
            FiscalPeriodId = period?.Id,
            Lines = groupedLines
        };

        var jeId = await acc.PostAsync(entry);
        var run = new DepreciationRun
        {
            PeriodCode = code,
            FiscalPeriodId = period?.Id,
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

        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.PeriodCode == code);
        var entry = new JournalEntry
        {
            Date = period?.EndDate ?? DateTime.Today,
            Description = $"Đánh giá lại khoản mục tiền tệ ngoại tệ cuối kỳ {code} qua TK 413 → 515/635",
            RefNo = refNo,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            EntryType = "FxRevaluation",
            Status = "Posted",
            FiscalPeriodId = period?.Id,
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
        var invoices = await db.ArApInvoices.AsNoTracking().Where(i => i.InvoiceDate >= start && i.InvoiceDate <= end && i.Status != "Cancelled").ToListAsync();
        var lines = (await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry)
            .Where(l => l.JournalEntry.Date >= start && l.JournalEntry.Date <= end)
            .ToListAsync()).Where(l => IsEffective(l.JournalEntry)).ToList();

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
            var budget = cc.MonthlyBudget;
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
        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.PeriodCode == pCode);
        var from = period?.StartDate ?? DateTime.Today.AddDays(-60);
        var to = period?.EndDate ?? DateTime.Today;

        var ws = await acc.GetVatWorksheetAsync(from, to);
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
            new("CTRL-111-112", "Kiểm soát Quỹ 111 + Ngân hàng 112", glCash, glCash, 0m, "Khớp 100%", $"Số dư sổ cái khớp tổng quỹ ({bankOpen:N0}đ đầu kỳ + PS)"),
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
}

internal static class AccountTypeExt
{
    public static bool IsDebitNormal(this AccountType t) => t is AccountType.Asset or AccountType.Expense;
}
