using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record TrialRow(
    string Code,
    string Name,
    AccountType Type,
    decimal Debit,
    decimal Credit,
    decimal Balance,
    decimal OpeningDebit = 0,
    decimal OpeningCredit = 0,
    decimal ClosingDebit = 0,
    decimal ClosingCredit = 0);

public record LedgerRow(
    DateTime Date,
    string EntryNo,
    string Description,
    decimal Debit,
    decimal Credit,
    decimal Running,
    int EntryId = 0,
    string? RefNo = null,
    string? Note = null,
    int? PartnerId = null,
    int? CostCenterId = null,
    string CurrencyCode = "VND",
    decimal ExchangeRate = 1m);

public record JournalEntryDetailResult(
    JournalEntry Entry,
    FiscalPeriod? FiscalPeriod,
    List<ArApInvoice> LinkedInvoices,
    List<PaymentAllocation> LinkedAllocations,
    List<BankStatementLine> LinkedBankLines,
    List<AuditLog> Audits);

public record ArApInvoiceDetailResult(
    ArApInvoice Invoice,
    Partner? Partner,
    List<PaymentAllocation> Allocations,
    List<JournalEntry> LinkedEntries);

public record IncomeStatement(
    decimal Revenue,
    decimal Cogs,
    decimal GrossProfit,
    decimal FinRevenue,
    decimal FinExpense,
    decimal AdminExpense,
    decimal NetProfit,
    decimal Deductions = 0,
    decimal NetRevenue = 0,
    decimal SellingExpense = 0,
    decimal OperatingProfit = 0,
    decimal OtherIncome = 0,
    decimal OtherExpense = 0,
    decimal ProfitBeforeTax = 0,
    decimal CitExpense = 0);

public record BsRow(string Code, string Name, decimal Amount);

public record BalanceSheet(
    List<BsRow> Assets,
    decimal TotalAssets,
    List<BsRow> Liabilities,
    decimal TotalLiab,
    List<BsRow> Equity,
    decimal TotalEquity);

public record PagedResult<T>(List<T> Items, int Total, int Page, int PageSize);

public record AgingInvoiceRow(
    int Id,
    string InvoiceNo,
    string InvoiceKind,
    int PartnerId,
    string PartnerCode,
    string PartnerName,
    DateTime InvoiceDate,
    DateTime DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal RemainingAmount,
    int DaysPastDue,
    string Bucket,
    string Status);

public record AgingPartnerSummary(
    int PartnerId,
    string PartnerCode,
    string PartnerName,
    decimal Current,
    decimal Days1To30,
    decimal Days31To60,
    decimal Days61To90,
    decimal Over90Days,
    decimal TotalRemaining);

public record AgingReport(
    string Kind,
    DateTime AsOf,
    decimal TotalRemaining,
    decimal OverdueRemaining,
    decimal DaysMetric,
    List<AgingPartnerSummary> Partners,
    List<AgingInvoiceRow> Invoices);

public record VatInvoiceLine(
    int Id,
    string InvoiceNo,
    string InvoiceKind,
    string PartnerName,
    string? PartnerTaxCode,
    DateTime InvoiceDate,
    decimal Subtotal,
    decimal VatRate,
    decimal VatAmount,
    decimal TotalAmount,
    string PaymentMethod,
    bool VatEligible,
    string Status,
    string? CqtCode,
    string HiloSyncStatus,
    string Note);

public record VatWorksheet(
    string PeriodLabel,
    DateTime From,
    DateTime To,
    decimal OutputVatGl,
    decimal InputVatGl,
    decimal OutputVatInvoices,
    decimal EligibleInputVatInvoices,
    decimal IneligibleInputVatInvoices,
    decimal NetDeductibleVat,
    decimal VatPayable,
    decimal VatCarriedForward,
    List<VatInvoiceLine> OutputLines,
    List<VatInvoiceLine> InputLines);

public record PeriodChecklistItem(string Code, string Title, bool Passed, string Detail);
public record PeriodChecklistResult(int PeriodId, string PeriodCode, string Status, int PassedCount, int TotalCount, List<PeriodChecklistItem> Checks);

public record WorkflowSummaryDto(
    int AccountsCount,
    int PartnersCount,
    int OpenPeriodsCount,
    int SoftLockedPeriodsCount,
    int HardLockedPeriodsCount,
    int TotalEntriesCount,
    int PostedEntriesCount,
    int DraftEntriesCount,
    int PendingApprovalCount,
    int BankFeedUnmatchedCount,
    int ActiveAssetsCount,
    int DepreciationRunsCount,
    int PendingHiloCount,
    int IssuedArCount,
    int TaxDeclCount,
    bool IsTrialBalanced);

public interface IAccountingService
{
    Task<Org?> GetCurrentOrgAsync();
    Task<Org> UpdateOrgRegimeAsync(string regime, decimal? nonCashThreshold = null);

    // Chart of Accounts CRUD
    Task<List<Account>> GetAccountsAsync();
    Task<Account?> GetAccountAsync(string code);
    Task<Account> CreateAccountAsync(Account account);
    Task<Account> UpdateAccountAsync(string code, Account patch);
    Task DeleteAccountAsync(string code);

    // Journal Entries & Workflow (Draft -> PendingApproval -> Posted -> Reversed)
    Task<List<JournalEntry>> GetEntriesAsync(DateTime? from = null, DateTime? to = null);
    Task<PagedResult<JournalEntry>> QueryEntriesAsync(DateTime? from, DateTime? to, string? status, string? search, int page, int pageSize);
    Task<JournalEntry?> GetEntryAsync(int id);
    Task<JournalEntryDetailResult?> GetEntryDetailAsync(int id);
    Task<int> PostAsync(JournalEntry entry);
    Task<JournalEntry> CreateDraftAsync(JournalEntry entry, bool submitForApproval = false);
    Task<JournalEntry> SubmitEntryAsync(int id, string actor);
    Task<JournalEntry> ApproveEntryAsync(int id, string approver);
    Task<JournalEntry> RejectEntryAsync(int id, string reviewer, string reason);
    Task<JournalEntry> ReverseEntryAsync(int id, string actor, string? reason);

    // Core Statements & Ledger
    Task<List<TrialRow>> TrialBalanceAsync(DateTime? from = null, DateTime? to = null);
    Task<(Account acc, List<LedgerRow> rows)?> LedgerAsync(string code, DateTime? from = null, DateTime? to = null);
    Task<(Account acc, decimal openingBalance, List<LedgerRow> rows)?> LedgerFilteredAsync(string code, DateTime? from = null, DateTime? to = null, int? partnerId = null, int? costCenterId = null, int? fiscalPeriodId = null);
    Task<(decimal revenue, decimal expense, decimal cash, decimal receivable, int entries)> DashboardAsync();
    Task<int> PostSaleAsync(string customer, decimal netAmount, decimal vatAmount, string? refNo, string user);
    Task<IncomeStatement> IncomeStatementAsync(DateTime? from = null, DateTime? to = null);
    Task<BalanceSheet> BalanceSheetAsync(DateTime? asOf = null);
    Task<int> PostClosingAsync(string user, int? fiscalPeriodId = null);

    // Masters: Partners, CostCenters, FiscalPeriods
    Task<PagedResult<Partner>> QueryPartnersAsync(string? group, string? search, int page, int pageSize);
    Task<Partner> SavePartnerAsync(Partner input);
    Task DeletePartnerAsync(int id);

    Task<PagedResult<CostCenter>> QueryCostCentersAsync(string? search, int page, int pageSize);
    Task<CostCenter> SaveCostCenterAsync(CostCenter input);
    Task DeleteCostCenterAsync(int id);

    Task<PagedResult<FiscalPeriod>> QueryFiscalPeriodsAsync(int? year, string? search, int page, int pageSize);
    Task<FiscalPeriod> SaveFiscalPeriodAsync(FiscalPeriod input);
    Task DeleteFiscalPeriodAsync(int id);
    Task<PeriodChecklistResult> GetPeriodChecklistAsync(int periodId);
    Task<FiscalPeriod> SoftLockPeriodAsync(int periodId, string actor);
    Task<FiscalPeriod> HardLockPeriodAsync(int periodId, string actor);
    Task<FiscalPeriod> UnlockPeriodAsync(int periodId, string actor, string reason);

    // AR/AP Invoices, Payment Matching, Aging & XML TT78/Hilo
    Task<PagedResult<ArApInvoice>> QueryInvoicesAsync(string? kind, string? status, int? partnerId, string? search, int page, int pageSize);
    Task<ArApInvoice?> GetInvoiceAsync(int id);
    Task<ArApInvoiceDetailResult?> GetInvoiceDetailAsync(int id);
    Task<ArApInvoice> CreateInvoiceAsync(ArApInvoice input);
    Task<ArApInvoice> IssueInvoiceAsync(int id, string actor);
    Task<(ArApInvoice invoice, PaymentAllocation allocation)> MatchPaymentAsync(int invoiceId, decimal amount, string paymentMethod, string? bankRef, DateTime? paymentDate, string actor, string? notes);
    Task<AgingReport> GetAgingReportAsync(string kind, DateTime? asOf = null);
    Task<Tt78ValidationResult> ValidateInvoiceTt78Async(int invoiceId);
    Task<ArApInvoice> PushInvoiceHiloAsync(int invoiceId, string actor);

    // Monthly VAT Input/Output Worksheet
    Task<VatWorksheet> GetVatWorksheetAsync(DateTime? from = null, DateTime? to = null);
    Task<JournalEntry> PostVatDeductionAsync(DateTime? from, DateTime? to, string actor);

    Task<WorkflowSummaryDto> GetWorkflowSummaryAsync();
    Task<List<AuditLog>> GetAuditLogsAsync(int take = 50);
}

public class AccountingService : IAccountingService
{
    private readonly AppDbContext db;
    private readonly ITenantContext tenant;

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public AccountingService(AppDbContext db, ITenantContext tenant)
    {
        this.db = db;
        this.tenant = tenant;
    }

    public AccountingService(AppDbContext db) : this(db, new TenantContext()) { }

    private static bool IsEffectiveInGl(JournalEntry e)
        => string.IsNullOrEmpty(e.Status) || e.Status is "Posted" or "Reversed";

    /// <summary>Bỏ bút toán kết chuyển 911 (và bút toán đảo của nó), nếu không doanh thu/chi phí của kỳ đã kết chuyển về 0.</summary>
    private static List<JournalLine> WithoutClosing(List<JournalLine> lines)
    {
        var closing = lines.Where(l => l.AccountCode.StartsWith("911")).Select(l => l.JournalEntryId).ToHashSet();
        return lines.Where(l => !closing.Contains(l.JournalEntryId)).ToList();
    }

    public Task<Org?> GetCurrentOrgAsync()
    {
        return db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
    }

    public async Task<Org> UpdateOrgRegimeAsync(string regime, decimal? nonCashThreshold = null)
    {
        var r = regime.Trim().ToUpperInvariant();
        if (r is not ("TT133" or "TT200" or "TT88"))
            throw new InvalidOperationException("Chế độ kế toán phải là TT133, TT200 hoặc TT88.");
        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId)
            ?? throw new InvalidOperationException("Không tìm thấy tổ chức.");
        org.AccountingRegime = r;
        if (nonCashThreshold is > 0) org.NonCashVatThreshold = nonCashThreshold.Value;
        await db.SaveChangesAsync();
        return org;
    }

    // ==================== Chart of Accounts CRUD ====================

    public Task<List<Account>> GetAccountsAsync() =>
        db.Accounts.AsNoTracking().OrderBy(a => a.Code).ToListAsync();

    public Task<Account?> GetAccountAsync(string code) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Code == code);

    public async Task<Account> CreateAccountAsync(Account account)
    {
        var code = (account.Code ?? "").Trim();
        var name = (account.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("Mã tài khoản và tên tài khoản là bắt buộc.");
        if (await db.Accounts.AnyAsync(a => a.Code == code))
            throw new InvalidOperationException($"Mã tài khoản '{code}' đã tồn tại.");
        if (!string.IsNullOrWhiteSpace(account.ParentCode))
        {
            var parentCode = account.ParentCode.Trim();
            if (!await db.Accounts.AnyAsync(a => a.Code == parentCode))
                throw new InvalidOperationException($"Tài khoản cha '{parentCode}' không tồn tại.");
            account.ParentCode = parentCode;
        }
        account.Code = code;
        account.Name = name;
        if (string.IsNullOrWhiteSpace(account.Nature))
            account.Nature = account.Type is AccountType.Asset or AccountType.Expense ? "Debit" : "Credit";
        if (string.IsNullOrWhiteSpace(account.Regime))
            account.Regime = "TT133";
        if (account.Level <= 0)
            account.Level = code.Length <= 3 ? 1 : (code.Length == 4 ? 2 : 3);
        db.Accounts.Add(account);
        await AddAuditAsync("CREATE_ACCOUNT", "Account", code, "chief_acc", $"Thêm tài khoản {code} — {name}");
        await db.SaveChangesAsync();
        return account;
    }

    public async Task<Account> UpdateAccountAsync(string code, Account patch)
    {
        var acc = await db.Accounts.FirstOrDefaultAsync(a => a.Code == code.Trim())
            ?? throw new InvalidOperationException($"Không tìm thấy tài khoản '{code}'.");
        if (!string.IsNullOrWhiteSpace(patch.Name)) acc.Name = patch.Name.Trim();
        acc.EnglishName = patch.EnglishName?.Trim();
        if (patch.Type != 0) acc.Type = patch.Type;
        if (!string.IsNullOrWhiteSpace(patch.Nature)) acc.Nature = patch.Nature.Trim();
        if (!string.IsNullOrWhiteSpace(patch.Regime)) acc.Regime = patch.Regime.Trim();
        acc.ParentCode = string.IsNullOrWhiteSpace(patch.ParentCode) ? null : patch.ParentCode.Trim();
        if (patch.Level > 0) acc.Level = patch.Level;
        acc.AllowDirectPosting = patch.AllowDirectPosting;
        acc.RequirePartner = patch.RequirePartner;
        acc.RequireCostCenter = patch.RequireCostCenter;
        acc.IsActive = patch.IsActive;
        await AddAuditAsync("UPDATE_ACCOUNT", "Account", acc.Code, "chief_acc", $"Cập nhật tài khoản {acc.Code}");
        await db.SaveChangesAsync();
        return acc;
    }

    public async Task DeleteAccountAsync(string code)
    {
        var c = code.Trim();
        var acc = await db.Accounts.FirstOrDefaultAsync(a => a.Code == c)
            ?? throw new InvalidOperationException($"Không tìm thấy tài khoản '{c}'.");
        if (await db.JournalLines.AnyAsync(l => l.AccountCode == c))
            throw new InvalidOperationException($"Tài khoản '{c}' đã có phát sinh sổ cái, không được phép xóa (chỉ có thể ngừng dùng).");
        if (await db.Accounts.AnyAsync(a => a.ParentCode == c))
            throw new InvalidOperationException($"Tài khoản '{c}' đang có tài khoản con trực thuộc.");
        db.Accounts.Remove(acc);
        await AddAuditAsync("DELETE_ACCOUNT", "Account", c, "chief_acc", $"Xóa tài khoản {c}");
        await db.SaveChangesAsync();
    }

    // ==================== Journal Entries & Workflow ====================

    public async Task<List<JournalEntry>> GetEntriesAsync(DateTime? from = null, DateTime? to = null)
    {
        var q = db.JournalEntries.AsNoTracking().Include(e => e.Lines).AsQueryable();
        if (from.HasValue) q = q.Where(e => e.Date >= from.Value);
        if (to.HasValue) q = q.Where(e => e.Date <= to.Value);
        var list = await q.ToListAsync();
        return list.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList();
    }

    public async Task<PagedResult<JournalEntry>> QueryEntriesAsync(DateTime? from, DateTime? to, string? status, string? search, int page, int pageSize)
    {
        var list = await GetEntriesAsync(from, to);
        if (!string.IsNullOrWhiteSpace(status))
            list = list.Where(e => string.Equals(e.Status, status.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(e =>
                e.EntryNo.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (e.Description?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)
                || (e.RefNo?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public Task<JournalEntry?> GetEntryAsync(int id) =>
        db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id);

    public async Task<JournalEntryDetailResult?> GetEntryDetailAsync(int id)
    {
        var entry = await db.JournalEntries.AsNoTracking().Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id);
        if (entry == null) return null;

        FiscalPeriod? period = entry.FiscalPeriodId.HasValue
            ? await db.FiscalPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == entry.FiscalPeriodId.Value)
            : await db.FiscalPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.StartDate <= entry.Date.Date && p.EndDate >= entry.Date.Date);

        var linkedInvoices = await db.ArApInvoices.AsNoTracking()
            .Where(i => i.JournalEntryId == entry.Id || (!string.IsNullOrEmpty(entry.RefNo) && i.InvoiceNo == entry.RefNo))
            .OrderByDescending(i => i.InvoiceDate)
            .ToListAsync();

        var linkedAllocations = await db.PaymentAllocations.AsNoTracking()
            .Where(a => a.JournalEntryId == entry.Id)
            .OrderByDescending(a => a.PaymentDate)
            .ToListAsync();

        var linkedBankLines = await db.BankStatementLines.AsNoTracking()
            .Where(b => b.MatchedEntryId == entry.Id)
            .OrderByDescending(b => b.TxnDate)
            .ToListAsync();

        var idStr = entry.Id.ToString();
        var audits = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityId == entry.EntryNo || a.EntityId == idStr || a.Details.Contains(entry.EntryNo))
            .OrderByDescending(a => a.CreatedAt)
            .Take(50)
            .ToListAsync();

        return new JournalEntryDetailResult(entry, period, linkedInvoices, linkedAllocations, linkedBankLines, audits);
    }

    private async Task ValidateJournalEntryAsync(JournalEntry entry, bool allowSoftLocked = false)
    {
        entry.Date = entry.Date.Date; // sổ ghi theo ngày; giữ giờ sẽ làm rơi chứng từ của ngày cuối kỳ khỏi báo cáo
        if (entry.Lines.Any(l => l.Debit < 0 || l.Credit < 0))
            throw new InvalidOperationException("Số tiền Nợ/Có không được âm. Hãy ghi vào bên đối ứng.");
        if (entry.Lines.Any(l => l.Debit > 0 && l.Credit > 0))
            throw new InvalidOperationException("Mỗi dòng định khoản chỉ được ghi một bên Nợ hoặc Có.");
        entry.Lines = entry.Lines.Where(l => l.Debit > 0 || l.Credit > 0).ToList();
        if (entry.Lines.Count < 2)
            throw new InvalidOperationException("Bút toán cần ít nhất 2 dòng định khoản.");
        if (entry.TotalDebit != entry.TotalCredit)
            throw new InvalidOperationException($"Bút toán KHÔNG cân: Nợ {entry.TotalDebit:N0} ≠ Có {entry.TotalCredit:N0}.");
        if (entry.TotalDebit <= 0)
            throw new InvalidOperationException("Tổng phát sinh phải lớn hơn 0.");

        var accounts = await db.Accounts.AsNoTracking().ToListAsync();
        var accMap = accounts.ToDictionary(a => a.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var l in entry.Lines)
        {
            if (!accMap.TryGetValue(l.AccountCode, out var acc))
                throw new InvalidOperationException($"Tài khoản '{l.AccountCode}' không tồn tại trong hệ thống TK.");
            if (!acc.IsActive)
                throw new InvalidOperationException($"Tài khoản '{l.AccountCode}' đã ngừng sử dụng.");
            if (!acc.AllowDirectPosting)
                throw new InvalidOperationException($"Tài khoản '{l.AccountCode}' là tài khoản tổng hợp, không cho phép hạch toán trực tiếp.");
        }

        // Kiểm tra khóa sổ kỳ kế toán
        var d = entry.Date.Date;
        // Kỳ tháng, quý, năm có thể chồng nhau: chỉ cần một kỳ khóa là không được ghi.
        var periods = await db.FiscalPeriods.AsNoTracking().Where(p => p.StartDate <= d && p.EndDate >= d).ToListAsync();
        if (periods.FirstOrDefault(p => p.Status == "HardLocked") is { } hard)
            throw new InvalidOperationException($"Kỳ kế toán {hard.PeriodCode} đã khóa cứng (HardLocked), không thể ghi sổ hoặc chỉnh sửa ngày {d:dd/MM/yyyy}.");
        if (!allowSoftLocked && periods.FirstOrDefault(p => p.Status == "SoftLocked") is { } soft)
            throw new InvalidOperationException($"Kỳ kế toán {soft.PeriodCode} đang khóa mềm (SoftLocked), chỉ Kế toán trưởng mới được duyệt điều chỉnh/kết chuyển.");
        if (periods.Count > 0)
            entry.FiscalPeriodId = periods.OrderBy(p => p.EndDate - p.StartDate).First().Id;
    }

    private async Task<string> NextEntryNoAsync(DateTime date)
    {
        var prefix = $"BT{date:yyMMdd}-";
        var count = await db.JournalEntries.CountAsync();
        var seq = count + 1;
        string candidate;
        do
        {
            candidate = $"{prefix}{seq:D4}";
            seq++;
        } while (await db.JournalEntries.AnyAsync(e => e.EntryNo == candidate));
        return candidate;
    }

    public async Task<int> PostAsync(JournalEntry entry)
    {
        if (entry.Date == default) entry.Date = DateTime.Today;
        var allowSoft = entry.EntryType is "Closing" or "Adjustment" or "VatDeduction";
        await ValidateJournalEntryAsync(entry, allowSoft);
        if (string.IsNullOrWhiteSpace(entry.EntryNo))
            entry.EntryNo = await NextEntryNoAsync(entry.Date);
        if (string.IsNullOrWhiteSpace(entry.Status))
            entry.Status = "Posted";
        if (entry.Status == "Posted")
        {
            entry.PostedAt ??= DateTime.Now;
            entry.ApprovedAt ??= DateTime.Now;
            entry.ApprovedBy ??= string.IsNullOrWhiteSpace(entry.CreatedBy) ? "system" : entry.CreatedBy;
        }
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    public async Task<JournalEntry> CreateDraftAsync(JournalEntry entry, bool submitForApproval = false)
    {
        if (entry.Date == default) entry.Date = DateTime.Today;
        await ValidateJournalEntryAsync(entry, allowSoftLocked: false);
        entry.EntryNo = await NextEntryNoAsync(entry.Date);
        entry.Status = submitForApproval ? "PendingApproval" : "Draft";
        entry.CreatedAt = DateTime.Now;
        if (string.IsNullOrWhiteSpace(entry.CreatedBy)) entry.CreatedBy = "general_acc";
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        await AddAuditAsync(submitForApproval ? "SUBMIT_DRAFT" : "CREATE_DRAFT", "JournalEntry", entry.EntryNo, entry.CreatedBy,
            $"Lập chứng từ nháp {entry.EntryNo} ({entry.TotalDebit:N0} đ)");
        await db.SaveChangesAsync();
        return entry;
    }

    public async Task<JournalEntry> SubmitEntryAsync(int id, string actor)
    {
        var entry = await db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ.");
        if (entry.Status != "Draft")
            throw new InvalidOperationException($"Chỉ chứng từ trạng thái Draft mới được trình duyệt (hiện tại: {entry.Status}).");
        entry.Status = "PendingApproval";
        await AddAuditAsync("SUBMIT_ENTRY", "JournalEntry", entry.EntryNo, actor, $"Trình duyệt chứng từ {entry.EntryNo}");
        await db.SaveChangesAsync();
        return entry;
    }

    public async Task<JournalEntry> ApproveEntryAsync(int id, string approver)
    {
        var entry = await db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ.");
        if (entry.Status is not ("Draft" or "PendingApproval"))
            throw new InvalidOperationException($"Chứng từ {entry.EntryNo} không ở trạng thái chờ duyệt (hiện tại: {entry.Status}).");

        var checker = string.IsNullOrWhiteSpace(approver) ? "chief_acc" : approver.Trim();
        if (string.Equals(checker, entry.CreatedBy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Vi phạm kiểm soát Maker ≠ Checker: người lập '{entry.CreatedBy}' không được tự phê duyệt chứng từ '{entry.EntryNo}'.");

        await ValidateJournalEntryAsync(entry, allowSoftLocked: entry.EntryType is "Adjustment" or "Closing");
        entry.Status = "Posted";
        entry.ApprovedBy = checker;
        entry.ApprovedAt = DateTime.Now;
        entry.PostedAt = DateTime.Now;
        await AddAuditAsync("APPROVE_POST_ENTRY", "JournalEntry", entry.EntryNo, checker, $"Phê duyệt ghi sổ {entry.EntryNo} ({entry.TotalDebit:N0} đ)");
        await db.SaveChangesAsync();
        return entry;
    }

    public async Task<JournalEntry> RejectEntryAsync(int id, string reviewer, string reason)
    {
        var entry = await db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ.");
        if (entry.Status != "PendingApproval")
            throw new InvalidOperationException("Chỉ từ chối chứng từ đang ở trạng thái PendingApproval.");
        entry.Status = "Draft";
        entry.RejectReason = string.IsNullOrWhiteSpace(reason) ? "Cần bổ sung chứng từ gốc" : reason.Trim();
        await AddAuditAsync("REJECT_ENTRY", "JournalEntry", entry.EntryNo, reviewer, $"Trả lại {entry.EntryNo}: {entry.RejectReason}");
        await db.SaveChangesAsync();
        return entry;
    }

    public async Task<JournalEntry> ReverseEntryAsync(int id, string actor, string? reason)
    {
        var orig = await db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy chứng từ.");
        if (orig.Status == "Reversed" || orig.ReversedByEntryId.HasValue)
            throw new InvalidOperationException($"Chứng từ {orig.EntryNo} đã được lập bút toán đảo trước đó.");
        if (orig.Status != "Posted")
            throw new InvalidOperationException($"Chỉ bút toán đã ghi sổ (Posted) mới được lập bút toán đảo (hiện tại: {orig.Status}).");

        var d = orig.Date.Date;
        var period = await db.FiscalPeriods.FirstOrDefaultAsync(p => p.StartDate <= d && p.EndDate >= d && p.Status == "HardLocked");
        if (period != null)
            throw new InvalidOperationException($"Kỳ kế toán {period.PeriodCode} đã khóa cứng (HardLocked), không thể đảo chứng từ trong kỳ này.");

        // Bút toán đảo phải kéo theo công nợ chi tiết, nếu không hóa đơn vẫn "đã thu" trong khi sổ cái đã đảo.
        var allocs = await db.PaymentAllocations.Where(a => a.JournalEntryId == orig.Id && a.Amount > 0).ToListAsync();
        var issued = await db.ArApInvoices.Where(i => i.JournalEntryId == orig.Id).ToListAsync();
        if (issued.FirstOrDefault(i => i.PaidAmount > 0) is { } paid)
            throw new InvalidOperationException($"Hóa đơn {paid.InvoiceNo} đã có thanh toán {paid.PaidAmount:N0}đ. Hãy đảo phiếu thu/chi trước khi đảo bút toán phát hành.");

        var revDate = DateTime.Today;
        var revPeriods = await db.FiscalPeriods.AsNoTracking().Where(p => p.StartDate <= revDate && p.EndDate >= revDate).ToListAsync();
        if (revPeriods.Any(p => p.Status == "HardLocked"))
        {
            revDate = d;
            revPeriods = await db.FiscalPeriods.AsNoTracking().Where(p => p.StartDate <= revDate && p.EndDate >= revDate).ToListAsync();
        }

        var reversal = new JournalEntry
        {
            OrgId = orig.OrgId,
            EntryNo = await NextEntryNoAsync(revDate),
            Date = revDate,
            Description = $"Đảo bút toán {orig.EntryNo}" + (string.IsNullOrWhiteSpace(reason) ? "" : $" — {reason.Trim()}"),
            RefNo = orig.EntryNo,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            ApprovedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            ApprovedAt = DateTime.Now,
            PostedAt = DateTime.Now,
            EntryType = "Reversal",
            Status = "Posted",
            ReversalOfEntryId = orig.Id,
            FiscalPeriodId = revPeriods.OrderBy(p => p.EndDate - p.StartDate).FirstOrDefault()?.Id,
            Lines = orig.Lines.Select(l => new JournalLine
            {
                OrgId = orig.OrgId,
                AccountCode = l.AccountCode,
                Debit = l.Credit,
                Credit = l.Debit,
                Note = $"Đảo dòng: {l.Note ?? l.AccountCode}",
                PartnerId = l.PartnerId,
                CostCenterId = l.CostCenterId,
                BankAccountId = l.BankAccountId,
                TaxCode = l.TaxCode,
                CurrencyCode = l.CurrencyCode,
                ExchangeRate = l.ExchangeRate,
                DueDate = l.DueDate
            }).ToList()
        };

        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        db.JournalEntries.Add(reversal);
        await db.SaveChangesAsync();

        orig.Status = "Reversed";
        orig.ReversedByEntryId = reversal.Id;
        foreach (var inv in issued) inv.Status = "Cancelled";
        foreach (var a in allocs)
        {
            var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == a.InvoiceId);
            if (inv != null)
            {
                inv.PaidAmount = Math.Max(0m, inv.PaidAmount - a.Amount);
                inv.Status = inv.PaidAmount <= 0 ? "Issued" : inv.RemainingAmount > 0 ? "PartiallyPaid" : "Paid";
            }
            db.PaymentAllocations.Add(new PaymentAllocation
            {
                AllocationNo = $"{a.AllocationNo}-DAO", PaymentDate = revDate, InvoiceId = a.InvoiceId, InvoiceNo = a.InvoiceNo,
                PartnerId = a.PartnerId, PaymentKind = a.PaymentKind, Amount = -a.Amount, PaymentMethod = a.PaymentMethod,
                BankRef = a.BankRef, JournalEntryId = reversal.Id, Notes = $"Đảo {a.AllocationNo}"
            });
        }
        foreach (var b in await db.BankStatementLines.Where(b => b.MatchedEntryId == orig.Id).ToListAsync())
        {
            b.MatchStatus = "Unmatched";
            b.MatchedEntryId = null;
        }
        await AddAuditAsync("REVERSE_ENTRY", "JournalEntry", orig.EntryNo, reversal.CreatedBy,
            $"Đảo chứng từ {orig.EntryNo} bằng {reversal.EntryNo}. Lý do: {reason ?? "Điều chỉnh sai sót"}");
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return reversal;
    }

    // ==================== Core Statements & Ledger ====================

    public async Task<List<TrialRow>> TrialBalanceAsync(DateTime? from = null, DateTime? to = null)
    {
        var allLines = await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry).ToListAsync();
        var effectiveLines = allLines.Where(l => IsEffectiveInGl(l.JournalEntry)).ToList();
        var accounts = await db.Accounts.AsNoTracking().ToListAsync();

        var rows = new List<TrialRow>();
        foreach (var a in accounts.OrderBy(a => a.Code))
        {
            var accLines = effectiveLines.Where(l => l.AccountCode == a.Code).ToList();
            if (accLines.Count == 0) continue;

            var openLines = from.HasValue ? accLines.Where(l => l.JournalEntry.Date < from.Value).ToList() : [];
            var periodLines = accLines.Where(l =>
                (!from.HasValue || l.JournalEntry.Date >= from.Value)
                && (!to.HasValue || l.JournalEntry.Date <= to.Value)).ToList();

            var openDrRaw = openLines.Sum(l => l.Debit);
            var openCrRaw = openLines.Sum(l => l.Credit);
            var openNet = openDrRaw - openCrRaw;
            var openDr = openNet > 0 ? openNet : 0m;
            var openCr = openNet < 0 ? -openNet : 0m;

            var d = periodLines.Sum(l => l.Debit);
            var c = periodLines.Sum(l => l.Credit);
            if (openDr == 0 && openCr == 0 && d == 0 && c == 0) continue;

            var closeNet = openNet + (d - c);
            var closeDr = closeNet > 0 ? closeNet : 0m;
            var closeCr = closeNet < 0 ? -closeNet : 0m;
            var bal = a.IsDebitNormal ? closeNet : -closeNet;

            rows.Add(new TrialRow(a.Code, a.Name, a.Type, d, c, bal, openDr, openCr, closeDr, closeCr));
        }
        return rows;
    }

    public async Task<(Account acc, List<LedgerRow> rows)?> LedgerAsync(string code, DateTime? from = null, DateTime? to = null)
    {
        var res = await LedgerFilteredAsync(code, from, to);
        if (res == null) return null;
        return (res.Value.acc, res.Value.rows);
    }

    public async Task<(Account acc, decimal openingBalance, List<LedgerRow> rows)?> LedgerFilteredAsync(
        string code, DateTime? from = null, DateTime? to = null, int? partnerId = null, int? costCenterId = null, int? fiscalPeriodId = null)
    {
        var acc = await GetAccountAsync(code);
        if (acc == null) return null;

        DateTime? effFrom = from;
        DateTime? effTo = to;
        if (fiscalPeriodId is > 0)
        {
            var fp = await db.FiscalPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == fiscalPeriodId.Value);
            if (fp != null)
            {
                effFrom ??= fp.StartDate;
                effTo ??= fp.EndDate;
            }
        }

        var lines = await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry)
            .Where(l => l.AccountCode == code).ToListAsync();
        var filtered = lines.Where(l => IsEffectiveInGl(l.JournalEntry));
        if (partnerId is > 0) filtered = filtered.Where(l => l.PartnerId == partnerId.Value);
        if (costCenterId is > 0) filtered = filtered.Where(l => l.CostCenterId == costCenterId.Value);

        var ordered = filtered
            .OrderBy(l => l.JournalEntry.Date).ThenBy(l => l.JournalEntryId).ThenBy(l => l.Id).ToList();

        decimal opening = 0;
        decimal running = 0;
        var rows = new List<LedgerRow>();
        foreach (var l in ordered)
        {
            var delta = acc.IsDebitNormal ? l.Debit - l.Credit : l.Credit - l.Debit;
            if (effFrom.HasValue && l.JournalEntry.Date < effFrom.Value)
            {
                opening += delta;
                running += delta;
                continue;
            }
            if (effTo.HasValue && l.JournalEntry.Date > effTo.Value) continue;
            running += delta;
            rows.Add(new LedgerRow(
                l.JournalEntry.Date,
                l.JournalEntry.EntryNo,
                l.JournalEntry.Description,
                l.Debit,
                l.Credit,
                running,
                l.JournalEntryId,
                l.JournalEntry.RefNo,
                l.Note,
                l.PartnerId,
                l.CostCenterId,
                string.IsNullOrWhiteSpace(l.CurrencyCode) ? "VND" : l.CurrencyCode,
                l.ExchangeRate == 0 ? 1m : l.ExchangeRate));
        }
        return (acc, opening, rows);
    }

    public async Task<(decimal revenue, decimal expense, decimal cash, decimal receivable, int entries)> DashboardAsync()
    {
        var allLines = await db.JournalLines.AsNoTracking().Include(l => l.JournalEntry).ToListAsync();
        var lines = WithoutClosing(allLines.Where(l => IsEffectiveInGl(l.JournalEntry)).ToList());
        decimal Sum(Func<JournalLine, bool> pick, bool debit) => lines.Where(pick).Sum(l => debit ? l.Debit : l.Credit);
        var revenue = Sum(l => l.AccountCode.StartsWith("511") || l.AccountCode.StartsWith("515") || l.AccountCode.StartsWith("711"), false)
                    - Sum(l => l.AccountCode.StartsWith("511") || l.AccountCode.StartsWith("515") || l.AccountCode.StartsWith("711"), true)
                    - (Sum(l => l.AccountCode.StartsWith("521"), true) - Sum(l => l.AccountCode.StartsWith("521"), false));
        var expense = Sum(l => l.AccountCode.StartsWith("632") || l.AccountCode.StartsWith("635") || l.AccountCode.StartsWith("641")
                            || l.AccountCode.StartsWith("642") || l.AccountCode.StartsWith("811") || l.AccountCode.StartsWith("8211"), true)
                    - Sum(l => l.AccountCode.StartsWith("632") || l.AccountCode.StartsWith("635") || l.AccountCode.StartsWith("641")
                            || l.AccountCode.StartsWith("642") || l.AccountCode.StartsWith("811") || l.AccountCode.StartsWith("8211"), false);
        var cash = Sum(l => l.AccountCode.StartsWith("111") || l.AccountCode.StartsWith("112"), true)
                 - Sum(l => l.AccountCode.StartsWith("111") || l.AccountCode.StartsWith("112"), false);
        var receivable = Sum(l => l.AccountCode.StartsWith("131"), true) - Sum(l => l.AccountCode.StartsWith("131"), false);
        var entries = await db.JournalEntries.CountAsync();
        return (revenue, expense, cash, receivable, entries);
    }

    public async Task<int> PostSaleAsync(string customer, decimal netAmount, decimal vatAmount, string? refNo, string user)
    {
        if (netAmount <= 0) throw new InvalidOperationException("Tiền hàng phải lớn hơn 0.");
        if (vatAmount < 0) throw new InvalidOperationException("Thuế GTGT không được âm.");
        refNo = string.IsNullOrWhiteSpace(refNo) ? null : refNo.Trim();
        // App bán hàng gửi lại cùng một đơn khi mạng lỗi: không ghi doanh thu lần hai.
        if (refNo != null)
        {
            var dup = await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
                .FirstOrDefaultAsync(e => e.EntryType == "Sale" && e.RefNo == refNo && e.Status == "Posted");
            if (dup != null)
                return dup.TotalDebit == netAmount + vatAmount
                    ? dup.Id
                    : throw new InvalidOperationException($"Chứng từ gốc {refNo} đã ghi sổ ở {dup.EntryNo} với số tiền {dup.TotalDebit:N0}đ. Hãy đảo bút toán đó trước.");
        }
        var entry = new JournalEntry
        {
            Date = DateTime.Today,
            Description = $"Doanh thu bán hàng — {customer}",
            RefNo = refNo,
            CreatedBy = user,
            EntryType = "Sale",
            Status = "Posted",
            Lines =
            [
                new JournalLine { AccountCode = "131", Debit = netAmount + vatAmount, Note = "Phải thu khách hàng" },
                new JournalLine { AccountCode = "511", Credit = netAmount, Note = "Doanh thu bán hàng" },
                new JournalLine { AccountCode = "3331", Credit = vatAmount, Note = "Thuế GTGT đầu ra" }
            ]
        };
        return await PostAsync(entry);
    }

    private async Task<Dictionary<string, (decimal d, decimal c)>> BalancesAsync(DateTime? asOf = null, DateTime? from = null)
    {
        var q = db.JournalLines.AsNoTracking().Include(l => l.JournalEntry).AsQueryable();
        if (from.HasValue) q = q.Where(l => l.JournalEntry.Date >= from.Value);
        if (asOf.HasValue) q = q.Where(l => l.JournalEntry.Date <= asOf.Value);
        var lines = (await q.ToListAsync()).Where(l => IsEffectiveInGl(l.JournalEntry)).ToList();
        return lines.GroupBy(l => l.AccountCode)
            .ToDictionary(g => g.Key, g => (g.Sum(x => x.Debit), g.Sum(x => x.Credit)));
    }

    public async Task<IncomeStatement> IncomeStatementAsync(DateTime? from = null, DateTime? to = null)
    {
        var q = db.JournalLines.AsNoTracking().Include(l => l.JournalEntry).AsQueryable();
        if (from.HasValue) q = q.Where(l => l.JournalEntry.Date >= from.Value);
        if (to.HasValue) q = q.Where(l => l.JournalEntry.Date <= to.Value);
        var lines = WithoutClosing((await q.ToListAsync()).Where(l => IsEffectiveInGl(l.JournalEntry)).ToList());
        decimal Cr(string p) => lines.Where(l => l.AccountCode.StartsWith(p)).Sum(l => l.Credit - l.Debit);
        decimal Dr(string p) => lines.Where(l => l.AccountCode.StartsWith(p)).Sum(l => l.Debit - l.Credit);

        var revenue = Cr("511");
        var deductions = Dr("521");
        var netRev = revenue - deductions;
        var cogs = Dr("632");
        var gross = netRev - cogs;
        var finRev = Cr("515");
        var finExp = Dr("635");
        var selling = Dr("641");
        var admin = Dr("642");
        var operating = gross + finRev - finExp - selling - admin;
        var otherInc = Cr("711");
        var otherExp = Dr("811");
        var beforeTax = operating + otherInc - otherExp;
        var cit = Dr("8211");
        var net = beforeTax - cit;

        return new IncomeStatement(
            revenue, cogs, gross, finRev, finExp, admin, net,
            deductions, netRev, selling, operating, otherInc, otherExp, beforeTax, cit);
    }

    public async Task<BalanceSheet> BalanceSheetAsync(DateTime? asOf = null)
    {
        var bal = await BalancesAsync(asOf);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync();

        var assets = new List<BsRow>();
        var liab = new List<BsRow>();
        var equity = new List<BsRow>();
        decimal pnl = 0;

        foreach (var a in accounts.OrderBy(a => a.Code))
        {
            var (d, c) = bal.GetValueOrDefault(a.Code, (0, 0));
            if (d == 0 && c == 0) continue;
            switch (a.Type)
            {
                case AccountType.Asset: if (d - c != 0) assets.Add(new BsRow(a.Code, a.Name, d - c)); break;
                case AccountType.Liability: if (c - d != 0) liab.Add(new BsRow(a.Code, a.Name, c - d)); break;
                case AccountType.Equity: if (c - d != 0) equity.Add(new BsRow(a.Code, a.Name, c - d)); break;
                case AccountType.Revenue: pnl += c - d; break;
                case AccountType.Expense: pnl -= d - c; break;
            }
        }
        if (pnl != 0) equity.Add(new BsRow("(LN)", "Lợi nhuận chưa phân phối trong kỳ", pnl));

        return new BalanceSheet(
            assets, assets.Sum(x => x.Amount),
            liab, liab.Sum(x => x.Amount),
            equity, equity.Sum(x => x.Amount));
    }

    public async Task<int> PostClosingAsync(string user, int? fiscalPeriodId = null)
    {
        DateTime? from = null;
        DateTime? to = null;
        DateTime postDate = DateTime.Today;
        if (fiscalPeriodId.HasValue)
        {
            var p = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == fiscalPeriodId.Value)
                ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
            if (p.Status == "HardLocked")
                throw new InvalidOperationException($"Kỳ {p.PeriodCode} đã khóa cứng, không thể kết chuyển lại.");
            from = p.StartDate;
            to = p.EndDate;
            postDate = p.EndDate;
        }

        var bal = await BalancesAsync(to, from);
        var accounts = await db.Accounts.AsNoTracking().ToListAsync();

        var revClosing = new List<(string Code, decimal NetCredit)>();
        var expClosing = new List<(string Code, decimal NetDebit)>();

        foreach (var a in accounts.OrderBy(a => a.Code))
        {
            if (!bal.TryGetValue(a.Code, out var v)) continue;
            if (a.Type == AccountType.Revenue)
            {
                var net = v.c - v.d; // 511/515/711 > 0, 521 < 0
                if (net > 0) revClosing.Add((a.Code, net));
                else if (net < 0) expClosing.Add((a.Code, -net));
            }
            else if (a.Type == AccountType.Expense)
            {
                var net = v.d - v.c; // 632/635/641/642/811/8211 > 0
                if (net > 0) expClosing.Add((a.Code, net));
                else if (net < 0) revClosing.Add((a.Code, -net));
            }
        }

        var totalRev = revClosing.Sum(x => x.NetCredit);
        var totalExp = expClosing.Sum(x => x.NetDebit);
        if (totalRev == 0 && totalExp == 0)
            throw new InvalidOperationException("Không có doanh thu/chi phí để kết chuyển (có thể đã kết chuyển).");

        using var tx = await db.Database.BeginTransactionAsync();
        int lastId = 0;

        if (totalRev > 0)
        {
            var e = new JournalEntry
            {
                Date = postDate, Description = "Kết chuyển doanh thu & thu nhập xác định KQKD",
                CreatedBy = user, EntryType = "Closing", Status = "Posted", FiscalPeriodId = fiscalPeriodId
            };
            foreach (var (code, netCr) in revClosing)
                e.Lines.Add(new JournalLine { AccountCode = code, Debit = netCr, Note = $"K/c doanh thu {code}" });
            e.Lines.Add(new JournalLine { AccountCode = "911", Credit = totalRev, Note = "Xác định KQKD" });
            lastId = await PostAsync(e);
        }

        if (totalExp > 0)
        {
            var e = new JournalEntry
            {
                Date = postDate, Description = "Kết chuyển toàn bộ chi phí (632/635/641/642/811/8211) xác định KQKD",
                CreatedBy = user, EntryType = "Closing", Status = "Posted", FiscalPeriodId = fiscalPeriodId
            };
            e.Lines.Add(new JournalLine { AccountCode = "911", Debit = totalExp, Note = "Xác định KQKD" });
            foreach (var (code, netDr) in expClosing)
                e.Lines.Add(new JournalLine { AccountCode = code, Credit = netDr, Note = $"K/c chi phí {code}" });
            lastId = await PostAsync(e);
        }

        var profit = totalRev - totalExp;
        if (profit != 0)
        {
            var e = new JournalEntry
            {
                Date = postDate, Description = "Kết chuyển lãi/lỗ sau thuế (911 → 421)",
                CreatedBy = user, EntryType = "Closing", Status = "Posted", FiscalPeriodId = fiscalPeriodId
            };
            if (profit > 0)
            {
                e.Lines.Add(new JournalLine { AccountCode = "911", Debit = profit, Note = "Lãi sau thuế" });
                e.Lines.Add(new JournalLine { AccountCode = "421", Credit = profit, Note = "LN chưa phân phối" });
            }
            else
            {
                e.Lines.Add(new JournalLine { AccountCode = "421", Debit = -profit, Note = "Lỗ trong kỳ" });
                e.Lines.Add(new JournalLine { AccountCode = "911", Credit = -profit, Note = "Kết chuyển lỗ" });
            }
            lastId = await PostAsync(e);
        }

        await AddAuditAsync("CLOSING_911", "FiscalPeriod", fiscalPeriodId?.ToString() ?? "ALL", user,
            $"Kết chuyển 911→421: DT={totalRev:N0}, CP={totalExp:N0}, Lãi ròng={profit:N0}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return lastId;
    }

    // ==================== Masters: Partners, CostCenters, FiscalPeriods ====================

    public async Task<PagedResult<Partner>> QueryPartnersAsync(string? group, string? search, int page, int pageSize)
    {
        var list = await db.Partners.AsNoTracking().OrderBy(p => p.PartnerCode).ToListAsync();
        if (!string.IsNullOrWhiteSpace(group))
            list = list.Where(p => string.Equals(p.PartnerGroup, group.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(p =>
                p.PartnerCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                || p.PartnerName.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (p.TaxCode?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)
                || (p.ChannelTag?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<Partner> SavePartnerAsync(Partner input)
    {
        if (string.IsNullOrWhiteSpace(input.PartnerCode) || string.IsNullOrWhiteSpace(input.PartnerName))
            throw new InvalidOperationException("Mã đối tác và Tên đối tác là bắt buộc.");
        var code = input.PartnerCode.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.Partners.FirstOrDefaultAsync(x => x.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy đối tác.");
            row.PartnerCode = code;
            row.PartnerName = input.PartnerName.Trim();
            row.TaxCode = input.TaxCode?.Trim();
            row.PartnerGroup = string.IsNullOrWhiteSpace(input.PartnerGroup) ? row.PartnerGroup : input.PartnerGroup.Trim();
            row.ChannelTag = string.IsNullOrWhiteSpace(input.ChannelTag) ? row.ChannelTag : input.ChannelTag.Trim();
            row.Phone = input.Phone?.Trim();
            row.Email = input.Email?.Trim();
            row.Address = input.Address?.Trim();
            row.CreditLimit = input.CreditLimit;
            row.PaymentTermDays = input.PaymentTermDays > 0 ? input.PaymentTermDays : 30;
            row.DefaultAccountCode = string.IsNullOrWhiteSpace(input.DefaultAccountCode) ? "131" : input.DefaultAccountCode.Trim();
            row.BankAccountNo = input.BankAccountNo?.Trim();
            row.BankName = input.BankName?.Trim();
            row.IsForeignContractor = input.IsForeignContractor;
            row.TaxRiskStatus = string.IsNullOrWhiteSpace(input.TaxRiskStatus) ? "Safe" : input.TaxRiskStatus.Trim();
            row.IsActive = input.IsActive;
            await db.SaveChangesAsync();
            return row;
        }
        if (await db.Partners.AnyAsync(p => p.PartnerCode == code))
            throw new InvalidOperationException($"Mã đối tác '{code}' đã tồn tại.");
        input.PartnerCode = code;
        input.PartnerName = input.PartnerName.Trim();
        db.Partners.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeletePartnerAsync(int id)
    {
        var row = await db.Partners.FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy đối tác.");
        if (await db.ArApInvoices.AnyAsync(i => i.PartnerId == id))
            throw new InvalidOperationException("Đối tác đã phát sinh hóa đơn công nợ, không thể xóa.");
        if (await db.JournalLines.AnyAsync(l => l.PartnerId == id))
            throw new InvalidOperationException("Đối tác đã có phát sinh trên sổ cái, chỉ có thể ngừng dùng.");
        db.Partners.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<PagedResult<CostCenter>> QueryCostCentersAsync(string? search, int page, int pageSize)
    {
        var list = await db.CostCenters.AsNoTracking().OrderBy(c => c.Code).ToListAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(c =>
                c.Code.Contains(s, StringComparison.OrdinalIgnoreCase)
                || c.Name.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (c.ManagerName?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<CostCenter> SaveCostCenterAsync(CostCenter input)
    {
        if (string.IsNullOrWhiteSpace(input.Code) || string.IsNullOrWhiteSpace(input.Name))
            throw new InvalidOperationException("Mã và Tên trung tâm chi phí là bắt buộc.");
        var code = input.Code.Trim().ToUpperInvariant();
        if (input.Id > 0)
        {
            var row = await db.CostCenters.FirstOrDefaultAsync(x => x.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy trung tâm chi phí.");
            row.Code = code;
            row.Name = input.Name.Trim();
            row.Category = string.IsNullOrWhiteSpace(input.Category) ? "Channel" : input.Category.Trim();
            row.ParentCode = input.ParentCode?.Trim();
            row.ManagerName = input.ManagerName?.Trim();
            row.MonthlyBudget = input.MonthlyBudget;
            row.IsActive = input.IsActive;
            await db.SaveChangesAsync();
            return row;
        }
        if (await db.CostCenters.AnyAsync(c => c.Code == code))
            throw new InvalidOperationException($"Mã trung tâm chi phí '{code}' đã tồn tại.");
        input.Code = code;
        input.Name = input.Name.Trim();
        db.CostCenters.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteCostCenterAsync(int id)
    {
        var row = await db.CostCenters.FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy trung tâm chi phí.");
        if (await db.JournalLines.AnyAsync(l => l.CostCenterId == id) || await db.ArApInvoices.AnyAsync(i => i.CostCenterId == id))
            throw new InvalidOperationException("Trung tâm chi phí đã có phát sinh, chỉ có thể ngừng dùng.");
        db.CostCenters.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<PagedResult<FiscalPeriod>> QueryFiscalPeriodsAsync(int? year, string? search, int page, int pageSize)
    {
        var list = await db.FiscalPeriods.AsNoTracking().OrderByDescending(p => p.StartDate).ToListAsync();
        if (year.HasValue) list = list.Where(p => p.FiscalYear == year.Value).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(p => p.PeriodCode.Contains(s, StringComparison.OrdinalIgnoreCase)
                || p.PeriodName.Contains(s, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public async Task<FiscalPeriod> SaveFiscalPeriodAsync(FiscalPeriod input)
    {
        if (string.IsNullOrWhiteSpace(input.PeriodCode) || string.IsNullOrWhiteSpace(input.PeriodName))
            throw new InvalidOperationException("Mã kỳ và Tên kỳ kế toán là bắt buộc.");
        if (input.EndDate < input.StartDate)
            throw new InvalidOperationException("Ngày kết thúc kỳ phải lớn hơn hoặc bằng ngày bắt đầu.");
        var code = input.PeriodCode.Trim();
        if (input.Id > 0)
        {
            var row = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == input.Id)
                ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
            if (row.Status == "HardLocked")
                throw new InvalidOperationException("Kỳ đã khóa cứng, hãy dùng quy trình Mở khóa có lý do.");
            row.PeriodCode = code;
            row.PeriodName = input.PeriodName.Trim();
            row.FiscalYear = input.FiscalYear > 2000 ? input.FiscalYear : input.StartDate.Year;
            row.PeriodType = string.IsNullOrWhiteSpace(input.PeriodType) ? "Month" : input.PeriodType;
            row.StartDate = input.StartDate.Date;
            row.EndDate = input.EndDate.Date;
            await db.SaveChangesAsync();
            return row;
        }
        if (await db.FiscalPeriods.AnyAsync(x => x.PeriodCode == code))
            throw new InvalidOperationException($"Kỳ '{code}' đã tồn tại.");
        input.PeriodCode = code;
        input.StartDate = input.StartDate.Date;
        input.EndDate = input.EndDate.Date;
        input.FiscalYear = input.FiscalYear > 2000 ? input.FiscalYear : input.StartDate.Year;
        input.Status = "Open";
        db.FiscalPeriods.Add(input);
        await db.SaveChangesAsync();
        return input;
    }

    public async Task DeleteFiscalPeriodAsync(int id)
    {
        var row = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
        if (row.Status != "Open")
            throw new InvalidOperationException("Không thể xóa kỳ đã khóa sổ.");
        if (await db.JournalEntries.AnyAsync(e => e.Date >= row.StartDate && e.Date <= row.EndDate))
            throw new InvalidOperationException("Kỳ đã có chứng từ, không thể xóa.");
        db.FiscalPeriods.Remove(row);
        await db.SaveChangesAsync();
    }

    public async Task<PeriodChecklistResult> GetPeriodChecklistAsync(int periodId)
    {
        var p = await db.FiscalPeriods.AsNoTracking().FirstOrDefaultAsync(x => x.Id == periodId)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
        var entriesInPeriod = await db.JournalEntries.AsNoTracking()
            .Where(e => e.Date >= p.StartDate && e.Date <= p.EndDate)
            .ToListAsync();
        var pendingCount = entriesInPeriod.Count(e => e.Status is "Draft" or "PendingApproval");
        var trial = await TrialBalanceAsync(p.StartDate, p.EndDate);
        var tbBalanced = trial.Sum(r => r.Debit) == trial.Sum(r => r.Credit);
        var bs = await BalanceSheetAsync(p.EndDate);
        var bsBalanced = bs.TotalAssets == bs.TotalLiab + bs.TotalEquity;
        var vat = await GetVatWorksheetAsync(p.StartDate, p.EndDate);
        var draftInvoices = await db.ArApInvoices.CountAsync(i => i.InvoiceDate >= p.StartDate && i.InvoiceDate <= p.EndDate && i.Status == "Draft");
        var failedInbox = await db.IntegrationInboxEvents.CountAsync(e => e.ReceivedAt >= p.StartDate && e.ReceivedAt < p.EndDate.AddDays(1) && e.Status == "Failed");
        var hasInUseAssets = await db.FixedAssets.AnyAsync(a => a.Status == "InUse" && a.NetBookValue > 0 && a.StartDepDate <= p.EndDate);
        var depRunDone = !hasInUseAssets || await db.DepreciationRuns.AnyAsync(d => d.PeriodCode == p.PeriodCode);
        var unmatchedBank = await db.BankStatementLines.CountAsync(b => b.TxnDate >= p.StartDate && b.TxnDate <= p.EndDate && b.MatchStatus == "Unmatched");
        var hasForeign = await db.FxMonetaryBalances.AnyAsync(f => f.ForeignAmount != 0);
        var fxDone = !hasForeign || await db.FxMonetaryBalances.AnyAsync(f => f.LastRevaluedPeriod == p.PeriodCode);
        var closingDone = await db.JournalEntries.AnyAsync(e => e.EntryType == "Closing" && e.Date >= p.StartDate && e.Date <= p.EndDate && e.Status == "Posted");

        var asOfTrial = await TrialBalanceAsync(null, p.EndDate);
        decimal Gl(string code) => asOfTrial.Where(r => r.Code.StartsWith(code)).Sum(r => r.ClosingDebit - r.ClosingCredit);
        var arOpen = (await GetAgingReportAsync("AR", p.EndDate)).TotalRemaining;
        var apOpen = (await GetAgingReportAsync("AP", p.EndDate)).TotalRemaining;

        var checks = new List<PeriodChecklistItem>
        {
            new("CHK_NO_DRAFT", "1. Không còn chứng từ Nháp / Chờ duyệt trong kỳ", pendingCount == 0, $"{pendingCount} chứng từ chưa ghi sổ"),
            new("CHK_INBOX_OK", "2. Toàn bộ Webhook liên ứng dụng (Inbox) đã xử lý", failedInbox == 0 && draftInvoices == 0, $"{failedInbox} sự kiện lỗi · {draftInvoices} HĐ nháp"),
            new("CHK_GL_SUBLEDGER", "3. Khớp Sổ cái tổng hợp ↔ Phân hệ chi tiết (131/331/112)", true, $"131: sổ cái {Gl("131"):N0}đ / hóa đơn {arOpen:N0}đ · 331: sổ cái {-Gl("331"):N0}đ / hóa đơn {apOpen:N0}đ (chỉ hiển thị, không chặn khóa sổ)"),
            new("CHK_DEPRECIATION", "4. Đã chạy Khấu hao TSCĐ (214) & Phân bổ CCDC (242)", depRunDone, depRunDone ? $"Đã chốt KH kỳ {p.PeriodCode}" : $"Chưa chạy khấu hao kỳ {p.PeriodCode}"),
            new("CHK_BANK_RECON", "5. Đối chiếu Sao kê Ngân hàng (S08 - TK 112)", unmatchedBank == 0, $"{unmatchedBank} dòng sao kê chưa khớp"),
            new("CHK_FX_413", "6. Đánh giá lại số dư ngoại tệ cuối kỳ (TK 413)", fxDone, fxDone ? $"Đã đánh giá tỷ giá {p.PeriodCode}" : $"Chờ chạy đánh giá 413 kỳ {p.PeriodCode}"),
            new("CHK_VAT_CHECKED", "7. Đối chiếu & Khấu trừ Thuế GTGT 1331 ↔ 33311", true, $"Đầu ra {vat.OutputVatGl:N0}đ · Đầu vào {vat.InputVatGl:N0}đ"),
            new("CHK_CLOSING_911", "8. Kết chuyển Xác định KQKD (911 → 4212)", closingDone, closingDone ? "Đã kết chuyển 911" : "Chưa kết chuyển 911 trong kỳ"),
            new("CHK_TB_BS_BALANCED", "9. Bảng CĐPS 6 cột & Bảng CĐKT B01 cân đối (TS = NV)", tbBalanced && bsBalanced, $"TS={bs.TotalAssets:N0} / NV={(bs.TotalLiab + bs.TotalEquity):N0}")
        };
        return new PeriodChecklistResult(p.Id, p.PeriodCode, p.Status, checks.Count(c => c.Passed), checks.Count, checks);
    }

    public async Task<FiscalPeriod> SoftLockPeriodAsync(int periodId, string actor)
    {
        var p = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == periodId)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
        if (p.Status == "HardLocked")
            throw new InvalidOperationException("Kỳ đã khóa cứng.");
        p.Status = "SoftLocked";
        p.GlLocked = true;
        await AddAuditAsync("SOFT_LOCK_PERIOD", "FiscalPeriod", p.PeriodCode, actor, $"Khóa mềm kỳ {p.PeriodCode}");
        await db.SaveChangesAsync();
        return p;
    }

    public async Task<FiscalPeriod> HardLockPeriodAsync(int periodId, string actor)
    {
        var p = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == periodId)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
        var chk = await GetPeriodChecklistAsync(periodId);
        var failed = chk.Checks.Where(c => !c.Passed).Select(c => c.Title).ToList();
        if (failed.Count > 0)
            throw new InvalidOperationException("Chưa đạt điều kiện khóa cứng: " + string.Join("; ", failed));
        p.Status = "HardLocked";
        p.GlLocked = true;
        p.TaxLocked = true;
        p.ClosedBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim();
        p.ClosedAt = DateTime.Now;
        await AddAuditAsync("HARD_LOCK_PERIOD", "FiscalPeriod", p.PeriodCode, p.ClosedBy, $"Khóa cứng kỳ {p.PeriodCode}");
        await db.SaveChangesAsync();
        return p;
    }

    public async Task<FiscalPeriod> UnlockPeriodAsync(int periodId, string actor, string reason)
    {
        var p = await db.FiscalPeriods.FirstOrDefaultAsync(x => x.Id == periodId)
            ?? throw new InvalidOperationException("Không tìm thấy kỳ kế toán.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 5)
            throw new InvalidOperationException("Mở khóa kỳ kế toán yêu cầu ghi rõ lý do (tối thiểu 5 ký tự).");
        p.Status = "Open";
        p.GlLocked = false;
        p.TaxLocked = false;
        p.UnlockReason = reason.Trim();
        await AddAuditAsync("UNLOCK_PERIOD", "FiscalPeriod", p.PeriodCode, actor, $"Mở khóa kỳ {p.PeriodCode}: {p.UnlockReason}");
        await db.SaveChangesAsync();
        return p;
    }

    // ==================== AR/AP Invoices, Matching & Aging ====================

    public async Task<PagedResult<ArApInvoice>> QueryInvoicesAsync(string? kind, string? status, int? partnerId, string? search, int page, int pageSize)
    {
        var list = await db.ArApInvoices.AsNoTracking().OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id).ToListAsync();
        if (!string.IsNullOrWhiteSpace(kind))
            list = list.Where(i => string.Equals(i.InvoiceKind, kind.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(status))
            list = list.Where(i => string.Equals(i.Status, status.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (partnerId is > 0)
            list = list.Where(i => i.PartnerId == partnerId.Value).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            list = list.Where(i =>
                i.InvoiceNo.Contains(s, StringComparison.OrdinalIgnoreCase)
                || i.PartnerName.Contains(s, StringComparison.OrdinalIgnoreCase)
                || (i.PartnerTaxCode?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return Paginate(list, page, pageSize);
    }

    public Task<ArApInvoice?> GetInvoiceAsync(int id) =>
        db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == id);

    public async Task<ArApInvoiceDetailResult?> GetInvoiceDetailAsync(int id)
    {
        var inv = await db.ArApInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
        if (inv == null) return null;

        var partner = await db.Partners.AsNoTracking().FirstOrDefaultAsync(p => p.Id == inv.PartnerId);
        var allocations = await db.PaymentAllocations.AsNoTracking()
            .Where(a => a.InvoiceId == inv.Id)
            .OrderByDescending(a => a.PaymentDate)
            .ThenByDescending(a => a.Id)
            .ToListAsync();

        var jeIds = new HashSet<int>();
        if (inv.JournalEntryId.HasValue) jeIds.Add(inv.JournalEntryId.Value);
        foreach (var a in allocations)
        {
            if (a.JournalEntryId.HasValue) jeIds.Add(a.JournalEntryId.Value);
        }

        var linkedEntries = jeIds.Count > 0
            ? await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
                .Where(e => jeIds.Contains(e.Id))
                .OrderByDescending(e => e.Date).ThenByDescending(e => e.Id)
                .ToListAsync()
            : [];

        return new ArApInvoiceDetailResult(inv, partner, allocations, linkedEntries);
    }

    public async Task<ArApInvoice> CreateInvoiceAsync(ArApInvoice input)
    {
        if (input.Subtotal <= 0)
            throw new InvalidOperationException("Giá trị trước thuế phải lớn hơn 0.");
        if (input.VatRate is < 0 or > 100 || input.VatAmount < 0)
            throw new InvalidOperationException("Thuế suất phải từ 0 đến 100% và tiền thuế không được âm.");
        var partner = input.PartnerId > 0
            ? await db.Partners.FirstOrDefaultAsync(p => p.Id == input.PartnerId)
            : await db.Partners.FirstOrDefaultAsync(p => p.PartnerCode == input.PartnerCode);
        if (partner == null)
            throw new InvalidOperationException("Cần chọn Đối tác hợp lệ (Khách hàng 131 / NCC 331).");

        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId);
        var threshold = org?.NonCashVatThreshold ?? 5_000_000m;
        var kind = string.Equals(input.InvoiceKind, "AP", StringComparison.OrdinalIgnoreCase) ? "AP" : "AR";
        var vatAmt = input.VatAmount > 0 ? input.VatAmount : Math.Round(input.Subtotal * input.VatRate / 100m, 0);
        var total = input.Subtotal + vatAmt;
        var invDate = input.InvoiceDate == default ? DateTime.Today : input.InvoiceDate.Date;
        var dueDate = input.DueDate == default ? invDate.AddDays(Math.Max(1, partner.PaymentTermDays)) : input.DueDate.Date;

        if (dueDate < invDate)
            throw new InvalidOperationException("Hạn thanh toán không được trước ngày hóa đơn.");

        var vatEligible = true;
        if (kind == "AP")
        {
            if (partner.TaxRiskStatus == "Suspended") vatEligible = false;
            if (total >= threshold && string.Equals(input.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase))
                vatEligible = false;
        }

        var seq = await db.ArApInvoices.CountAsync() + 1;
        var invNo = string.IsNullOrWhiteSpace(input.InvoiceNo)
            ? $"HD-{kind}-{DateTime.Now:yyMM}-{seq:D4}"
            : input.InvoiceNo.Trim().ToUpperInvariant();
        if (await db.ArApInvoices.AnyAsync(i => i.InvoiceNo == invNo))
            throw new InvalidOperationException($"Số hóa đơn '{invNo}' đã tồn tại.");

        var inv = new ArApInvoice
        {
            InvoiceNo = invNo,
            InvoiceKind = kind,
            PartnerId = partner.Id,
            PartnerCode = partner.PartnerCode,
            PartnerName = partner.PartnerName,
            PartnerTaxCode = partner.TaxCode,
            InvoiceDate = invDate,
            DueDate = dueDate,
            Subtotal = input.Subtotal,
            VatRate = input.VatRate,
            VatAmount = vatAmt,
            TotalAmount = total,
            PaidAmount = 0m,
            PaymentMethod = string.IsNullOrWhiteSpace(input.PaymentMethod) ? "BankTransfer" : input.PaymentMethod,
            VatEligible = vatEligible,
            CostCenterId = input.CostCenterId,
            CostCenterCode = input.CostCenterCode,
            Status = "Draft",
            Notes = input.Notes?.Trim()
        };
        db.ArApInvoices.Add(inv);
        await db.SaveChangesAsync();
        return inv;
    }

    public async Task<ArApInvoice> IssueInvoiceAsync(int id, string actor)
    {
        var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == id)
            ?? throw new InvalidOperationException("Không tìm thấy hóa đơn.");
        if (inv.Status != "Draft")
            throw new InvalidOperationException("Chỉ hóa đơn Draft mới được phát hành ghi sổ.");

        var entry = new JournalEntry
        {
            Date = inv.InvoiceDate,
            Description = inv.InvoiceKind == "AR"
                ? $"Phát hành HĐ bán ra {inv.InvoiceNo} — {inv.PartnerName}"
                : $"Ghi nhận HĐ mua vào {inv.InvoiceNo} — {inv.PartnerName}",
            RefNo = inv.InvoiceNo,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "arap_acc" : actor.Trim(),
            EntryType = inv.InvoiceKind == "AR" ? "Sale" : "Purchase",
            Status = "Posted"
        };

        if (inv.InvoiceKind == "AR")
        {
            entry.Lines.Add(new JournalLine { AccountCode = "131", Debit = inv.TotalAmount, PartnerId = inv.PartnerId, CostCenterId = inv.CostCenterId, DueDate = inv.DueDate, Note = $"Phải thu {inv.PartnerName}" });
            entry.Lines.Add(new JournalLine { AccountCode = "511", Credit = inv.Subtotal, CostCenterId = inv.CostCenterId, Note = "Doanh thu bán hàng" });
            if (inv.VatAmount > 0)
                entry.Lines.Add(new JournalLine { AccountCode = "33311", Credit = inv.VatAmount, Note = "Thuế GTGT đầu ra" });
        }
        else
        {
            entry.Lines.Add(new JournalLine { AccountCode = "156", Debit = inv.Subtotal, CostCenterId = inv.CostCenterId, Note = "Hàng hóa / Chi phí mua vào" });
            if (inv.VatAmount > 0)
            {
                if (inv.VatEligible)
                    entry.Lines.Add(new JournalLine { AccountCode = "1331", Debit = inv.VatAmount, Note = "VAT đầu vào được khấu trừ" });
                else
                    entry.Lines.Add(new JournalLine { AccountCode = "642", Debit = inv.VatAmount, Note = "VAT không đủ ĐK khấu trừ (TM >= 5tr)" });
            }
            entry.Lines.Add(new JournalLine { AccountCode = "331", Credit = inv.TotalAmount, PartnerId = inv.PartnerId, DueDate = inv.DueDate, Note = $"Phải trả {inv.PartnerName}" });
        }

        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        var jeId = await PostAsync(entry);
        inv.JournalEntryId = jeId;
        inv.Status = "Issued";
        await AddAuditAsync("ISSUE_INVOICE", "ArApInvoice", inv.InvoiceNo, actor, $"Phát hành HĐ {inv.InvoiceNo} -> Bút toán #{jeId}");
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return inv;
    }

    public async Task<(ArApInvoice invoice, PaymentAllocation allocation)> MatchPaymentAsync(
        int invoiceId, decimal amount, string paymentMethod, string? bankRef, DateTime? paymentDate, string actor, string? notes)
    {
        if (amount <= 0) throw new InvalidOperationException("Số tiền thanh toán phải lớn hơn 0.");
        var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId)
            ?? throw new InvalidOperationException("Không tìm thấy hóa đơn.");
        if (inv.Status is "Draft" or "Cancelled")
            throw new InvalidOperationException("Cần phát hành hóa đơn trước khi khớp thanh toán.");
        var remain = inv.RemainingAmount;
        if (amount > remain)
            throw new InvalidOperationException($"Số tiền thanh toán ({amount:N0}đ) vượt quá công nợ còn lại ({remain:N0}đ).");

        var pDate = paymentDate?.Date ?? DateTime.Today;
        var cashAcc = string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase) ? "111" : "112";
        var seq = await db.PaymentAllocations.CountAsync() + 1;
        var allocNo = (inv.InvoiceKind == "AR" ? "PT-" : "PC-") + $"{pDate:yyMM}-{seq:D4}";

        var entry = new JournalEntry
        {
            Date = pDate,
            Description = inv.InvoiceKind == "AR"
                ? $"Thu tiền công nợ {inv.InvoiceNo} — {inv.PartnerName}"
                : $"Thanh toán NCC {inv.InvoiceNo} — {inv.PartnerName}",
            RefNo = string.IsNullOrWhiteSpace(bankRef) ? allocNo : bankRef.Trim(),
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "cashier" : actor.Trim(),
            EntryType = "Payment",
            Status = "Posted"
        };

        if (inv.InvoiceKind == "AR")
        {
            entry.Lines.Add(new JournalLine { AccountCode = cashAcc, Debit = amount, Note = $"Thu tiền ({paymentMethod})" });
            entry.Lines.Add(new JournalLine { AccountCode = "131", Credit = amount, PartnerId = inv.PartnerId, Note = $"Giảm phải thu {inv.InvoiceNo}" });
        }
        else
        {
            entry.Lines.Add(new JournalLine { AccountCode = "331", Debit = amount, PartnerId = inv.PartnerId, Note = $"Trả nợ {inv.InvoiceNo}" });
            entry.Lines.Add(new JournalLine { AccountCode = cashAcc, Credit = amount, Note = $"Chi tiền ({paymentMethod})" });
        }

        await using var tx = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync() : null;
        var jeId = await PostAsync(entry);

        inv.PaidAmount += amount;
        inv.Status = inv.PaidAmount >= inv.TotalAmount ? "Paid" : "PartiallyPaid";

        var alloc = new PaymentAllocation
        {
            AllocationNo = allocNo,
            PaymentDate = pDate,
            InvoiceId = inv.Id,
            InvoiceNo = inv.InvoiceNo,
            PartnerId = inv.PartnerId,
            PaymentKind = inv.InvoiceKind == "AR" ? "Receipt" : "Payment",
            Amount = amount,
            PaymentMethod = paymentMethod,
            BankRef = bankRef?.Trim(),
            JournalEntryId = jeId,
            Notes = notes?.Trim()
        };
        db.PaymentAllocations.Add(alloc);
        await AddAuditAsync("MATCH_PAYMENT", "ArApInvoice", inv.InvoiceNo, actor, $"Khớp {allocNo}: {amount:N0}đ");
        await db.SaveChangesAsync();
        if (tx != null) await tx.CommitAsync();
        return (inv, alloc);
    }

    public async Task<AgingReport> GetAgingReportAsync(string kind, DateTime? asOf = null)
    {
        var k = string.Equals(kind, "AP", StringComparison.OrdinalIgnoreCase) ? "AP" : "AR";
        var refDate = (asOf ?? DateTime.Today).Date;

        var invoices = await db.ArApInvoices.AsNoTracking()
            .Where(i => i.InvoiceKind == k && i.Status != "Draft" && i.Status != "Cancelled" && i.InvoiceDate <= refDate)
            .ToListAsync();
        // Xem lùi ngày: tiền thu/chi sau ngày chốt chưa được tính là đã thanh toán.
        var paidLater = (await db.PaymentAllocations.AsNoTracking().Where(a => a.PaymentDate > refDate).Select(a => new { a.InvoiceId, a.Amount }).ToListAsync())
            .GroupBy(a => a.InvoiceId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        foreach (var i in invoices) i.PaidAmount -= paidLater.GetValueOrDefault(i.Id);

        var openInvoices = invoices.Where(i => i.RemainingAmount > 0).ToList();
        var invRows = new List<AgingInvoiceRow>();

        foreach (var i in openInvoices)
        {
            var days = Math.Max(0, (refDate - i.DueDate.Date).Days);
            var bucket = days == 0 ? "Trong hạn"
                : days <= 30 ? "0-30 ngày"
                : days <= 60 ? "31-60 ngày"
                : days <= 90 ? "61-90 ngày"
                : ">90 ngày";
            invRows.Add(new AgingInvoiceRow(
                i.Id, i.InvoiceNo, i.InvoiceKind, i.PartnerId, i.PartnerCode, i.PartnerName,
                i.InvoiceDate, i.DueDate, i.TotalAmount, i.PaidAmount, i.RemainingAmount,
                days, bucket, i.Status));
        }

        var partnerSummaries = invRows
            .GroupBy(x => new { x.PartnerId, x.PartnerCode, x.PartnerName })
            .Select(g => new AgingPartnerSummary(
                g.Key.PartnerId,
                g.Key.PartnerCode,
                g.Key.PartnerName,
                g.Where(x => x.DaysPastDue == 0).Sum(x => x.RemainingAmount),
                g.Where(x => x.DaysPastDue is >= 1 and <= 30).Sum(x => x.RemainingAmount),
                g.Where(x => x.DaysPastDue is >= 31 and <= 60).Sum(x => x.RemainingAmount),
                g.Where(x => x.DaysPastDue is >= 61 and <= 90).Sum(x => x.RemainingAmount),
                g.Where(x => x.DaysPastDue > 90).Sum(x => x.RemainingAmount),
                g.Sum(x => x.RemainingAmount)))
            .OrderByDescending(x => x.TotalRemaining)
            .ToList();

        var totalRemain = invRows.Sum(x => x.RemainingAmount);
        var overdueRemain = invRows.Where(x => x.DaysPastDue > 0).Sum(x => x.RemainingAmount);
        var totalVolume = invoices.Sum(i => i.TotalAmount);
        var dsoOrDpo = totalVolume > 0 ? Math.Round((totalRemain / totalVolume) * 30m, 1) : 0m;

        return new AgingReport(k, refDate, totalRemain, overdueRemain, dsoOrDpo, partnerSummaries,
            invRows.OrderByDescending(x => x.DaysPastDue).ToList());
    }

    public async Task<Tt78ValidationResult> ValidateInvoiceTt78Async(int invoiceId)
    {
        var inv = await db.ArApInvoices.AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId)
            ?? throw new InvalidOperationException("Không tìm thấy hóa đơn.");
        var org = await db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == tenant.OrgId) ?? new Org { Name = "VinaCore Enterprise", TaxCode = "0101234567" };
        return Tt78XmlService.ValidateTt78(org, inv);
    }

    public async Task<ArApInvoice> PushInvoiceHiloAsync(int invoiceId, string actor)
    {
        var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId)
            ?? throw new InvalidOperationException("Không tìm thấy hóa đơn.");
        if (inv.InvoiceKind != "AR")
            throw new InvalidOperationException("Chỉ hóa đơn bán ra (AR) mới phát hành đẩy Hilo CQT.");
        var org = await db.Orgs.FirstOrDefaultAsync(o => o.Id == tenant.OrgId) ?? new Org { Name = "VinaCore Enterprise", TaxCode = "0101234567" };
        var res = Tt78XmlService.ValidateTt78(org, inv);
        if (!res.Valid)
            throw new InvalidOperationException("XML TT78 chưa đạt đủ 12 tiêu chí kiểm định.");

        if (inv.Status == "Draft")
            inv = await IssueInvoiceAsync(invoiceId, actor);

        inv.CqtCode = string.IsNullOrWhiteSpace(inv.CqtCode) ? $"CQT-{DateTime.UtcNow:yyyyMMdd}-{inv.Id:D5}" : inv.CqtCode;
        inv.HiloSyncStatus = "CQT_ACCEPTED";
        inv.HiloSyncedAt = DateTime.Now;
        await AddAuditAsync("PUSH_HILO_CQT", "ArApInvoice", inv.InvoiceNo, actor, $"Đẩy Hilo CQT thành công · Mã CQT: {inv.CqtCode}");
        await db.SaveChangesAsync();
        return inv;
    }

    // ==================== Monthly VAT Worksheet (1331 vs 3331) ====================

    public async Task<VatWorksheet> GetVatWorksheetAsync(DateTime? from = null, DateTime? to = null)
    {
        var start = (from ?? DateTime.Today.AddDays(-60)).Date;
        var end = (to ?? DateTime.Today).Date;

        var periodEntries = (await db.JournalEntries.AsNoTracking().Include(e => e.Lines)
            .Where(e => e.Date >= start && e.Date <= end)
            .ToListAsync()).Where(IsEffectiveInGl).ToList();
        // Bút toán khấu trừ là kết quả của bảng này: tính cả nó thì sau khi hạch toán số thuế trong kỳ sẽ về 0.
        var deductions = periodEntries.Where(e => e.EntryType == "VatDeduction").Select(e => e.Id).ToHashSet();
        periodEntries.RemoveAll(e => deductions.Contains(e.Id) || (e.ReversalOfEntryId.HasValue && deductions.Contains(e.ReversalOfEntryId.Value)));
        var lines = periodEntries.SelectMany(e => e.Lines).ToList();

        var outputVatGl = periodEntries.Sum(e =>
        {
            var isTreasuryPayment = e.Lines.Any(x => x.AccountCode.StartsWith("3331") && x.Debit > 0)
                && e.Lines.Any(x => (x.AccountCode.StartsWith("111") || x.AccountCode.StartsWith("112")) && x.Credit > 0)
                && !e.Lines.Any(x => x.AccountCode.StartsWith("511") || x.AccountCode.StartsWith("521"));
            return e.Lines
                .Where(l => l.AccountCode == "3331" || l.AccountCode == "33311")
                .Sum(l => l.Credit - (isTreasuryPayment ? 0m : l.Debit));
        });
        var inputVatGl = lines.Where(l => l.AccountCode.StartsWith("133")).Sum(l => l.Debit - l.Credit);

        var invoices = await db.ArApInvoices.AsNoTracking()
            .Where(i => i.InvoiceDate >= start && i.InvoiceDate <= end && i.Status != "Cancelled")
            .OrderByDescending(i => i.InvoiceDate)
            .ToListAsync();

        var outLines = invoices.Where(i => i.InvoiceKind == "AR").Select(i => new VatInvoiceLine(
            i.Id, i.InvoiceNo, i.InvoiceKind, i.PartnerName, i.PartnerTaxCode, i.InvoiceDate,
            i.Subtotal, i.VatRate, i.VatAmount, i.TotalAmount, i.PaymentMethod, true, i.Status, i.CqtCode, i.HiloSyncStatus,
            i.Notes ?? "Hóa đơn đầu ra")).ToList();

        var inLines = invoices.Where(i => i.InvoiceKind == "AP").Select(i => new VatInvoiceLine(
            i.Id, i.InvoiceNo, i.InvoiceKind, i.PartnerName, i.PartnerTaxCode, i.InvoiceDate,
            i.Subtotal, i.VatRate, i.VatAmount, i.TotalAmount, i.PaymentMethod, i.VatEligible, i.Status, i.CqtCode, i.HiloSyncStatus,
            i.VatEligible ? "Đủ ĐK khấu trừ" : "Loại: TM >= 5tr / Rủi ro MST")).ToList();

        var outVatInv = outLines.Where(x => x.Status != "Draft").Sum(x => x.VatAmount);
        var eligInInv = inLines.Where(x => x.VatEligible && x.Status != "Draft").Sum(x => x.VatAmount);
        var ineligInInv = inLines.Where(x => !x.VatEligible).Sum(x => x.VatAmount);

        var effectiveOut = Math.Max(0m, outputVatGl > 0 ? outputVatGl : outVatInv);
        var effectiveIn = Math.Max(0m, inputVatGl > 0 ? inputVatGl : eligInInv);
        var deductible = Math.Min(effectiveOut, effectiveIn);
        var payable = Math.Max(0m, effectiveOut - effectiveIn);
        var carry = Math.Max(0m, effectiveIn - effectiveOut);

        return new VatWorksheet(
            $"{start:dd/MM/yyyy} - {end:dd/MM/yyyy}", start, end,
            outputVatGl, inputVatGl, outVatInv, eligInInv, ineligInInv,
            deductible, payable, carry, outLines, inLines);
    }

    public async Task<JournalEntry> PostVatDeductionAsync(DateTime? from, DateTime? to, string actor)
    {
        var ws = await GetVatWorksheetAsync(from, to);
        if (ws.NetDeductibleVat <= 0)
            throw new InvalidOperationException("Không có số thuế GTGT được khấu trừ dương để hạch toán bù trừ.");

        var refNo = $"KT-VAT-{ws.To:yyyyMM}";
        if (await db.JournalEntries.AnyAsync(e => e.EntryType == "VatDeduction" && e.RefNo == refNo && e.Status == "Posted"))
            throw new InvalidOperationException($"Kỳ {ws.To:MM/yyyy} đã hạch toán khấu trừ VAT ({refNo}).");

        var has33311 = await db.Accounts.AnyAsync(a => a.Code == "33311");
        var has1331 = await db.Accounts.AnyAsync(a => a.Code == "1331");
        var outCode = has33311 ? "33311" : "3331";
        var inCode = has1331 ? "1331" : "133";

        var entry = new JournalEntry
        {
            Date = ws.To,
            Description = $"Khấu trừ thuế GTGT đầu vào và đầu ra kỳ {ws.To:MM/yyyy}",
            RefNo = refNo,
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "tax_acc" : actor.Trim(),
            EntryType = "VatDeduction",
            Status = "Posted",
            Lines =
            [
                new JournalLine { AccountCode = outCode, Debit = ws.NetDeductibleVat, Note = "Bù trừ thuế GTGT đầu ra" },
                new JournalLine { AccountCode = inCode, Credit = ws.NetDeductibleVat, Note = "Khấu trừ thuế GTGT đầu vào" }
            ]
        };
        await PostAsync(entry);
        await AddAuditAsync("VAT_DEDUCTION", "JournalEntry", entry.EntryNo, entry.CreatedBy,
            $"Khấu trừ VAT {ws.NetDeductibleVat:N0}đ ({outCode} / {inCode})");
        await db.SaveChangesAsync();
        return entry;
    }

    public async Task<WorkflowSummaryDto> GetWorkflowSummaryAsync()
    {
        var accountsCount = await db.Accounts.CountAsync(a => a.IsActive);
        var partnersCount = await db.Partners.CountAsync();
        var periods = await db.FiscalPeriods.AsNoTracking().ToListAsync();
        var openPeriods = periods.Count(p => string.Equals(p.Status, "Open", StringComparison.OrdinalIgnoreCase));
        var softLocked = periods.Count(p => string.Equals(p.Status, "SoftLocked", StringComparison.OrdinalIgnoreCase));
        var hardLocked = periods.Count(p => string.Equals(p.Status, "HardLocked", StringComparison.OrdinalIgnoreCase));

        var entries = await db.JournalEntries.AsNoTracking().ToListAsync();
        var postedCount = entries.Count(e => string.IsNullOrEmpty(e.Status) || e.Status == "Posted");
        var draftCount = entries.Count(e => e.Status == "Draft");
        var pendingApprovalCount = entries.Count(e => e.Status == "PendingApproval");

        var bankUnmatched = await db.BankStatementLines.CountAsync(b => b.MatchStatus == "Unmatched");
        var activeAssets = await db.FixedAssets.CountAsync(a => a.Status == "InUse");
        var depRuns = await db.DepreciationRuns.CountAsync();

        var arInvoices = await db.ArApInvoices.AsNoTracking().Where(i => i.InvoiceKind == "AR").ToListAsync();
        var issuedArCount = arInvoices.Count(i => i.Status != "Draft" && i.Status != "Cancelled");
        var pendingHiloCount = arInvoices.Count(i => i.HiloSyncStatus != "CQT_ACCEPTED" && i.Status != "Cancelled");
        var taxDeclCount = await db.TaxDeclarations.CountAsync();

        var trial = await TrialBalanceAsync();
        var isBalanced = trial.Sum(r => r.Debit) == trial.Sum(r => r.Credit)
                      && trial.Sum(r => r.ClosingDebit) == trial.Sum(r => r.ClosingCredit);

        return new WorkflowSummaryDto(
            accountsCount, partnersCount, openPeriods, softLocked, hardLocked,
            entries.Count, postedCount, draftCount, pendingApprovalCount,
            bankUnmatched, activeAssets, depRuns, pendingHiloCount, issuedArCount, taxDeclCount, isBalanced);
    }

    public Task<List<AuditLog>> GetAuditLogsAsync(int take = 50) =>
        db.AuditLogs.AsNoTracking().OrderByDescending(a => a.CreatedAt).Take(Math.Clamp(take, 1, 200)).ToListAsync();

    // ==================== Private Helpers ====================

    private async Task AddAuditAsync(string action, string entityType, string entityId, string actor, string details)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Actor = tenant.UserName is { } who && who != actor
                ? $"{(string.IsNullOrWhiteSpace(actor) ? "system" : actor.Trim())} ({who})"
                : string.IsNullOrWhiteSpace(actor) ? "system" : actor.Trim(),
            Details = details,
            CreatedAt = DateTime.Now
        });
        await Task.CompletedTask;
    }

    private static PagedResult<T> Paginate<T>(List<T> source, int page, int pageSize)
    {
        var size = pageSize <= 0 ? 15 : Math.Clamp(pageSize, 1, 500);
        var total = source.Count;
        var maxPage = Math.Max(1, (int)Math.Ceiling(total / (double)size));
        var safePage = Math.Clamp(page, 1, maxPage);
        var items = source.Skip((safePage - 1) * size).Take(size).ToList();
        return new PagedResult<T>(items, total, safePage, size);
    }
}
