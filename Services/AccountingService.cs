using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record TrialRow(string Code, string Name, AccountType Type, decimal Debit, decimal Credit, decimal Balance);
public record LedgerRow(DateTime Date, string EntryNo, string Description, decimal Debit, decimal Credit, decimal Running);
public record IncomeStatement(decimal Revenue, decimal Cogs, decimal GrossProfit,
    decimal FinRevenue, decimal FinExpense, decimal AdminExpense, decimal NetProfit);
public record BsRow(string Code, string Name, decimal Amount);
public record BalanceSheet(List<BsRow> Assets, decimal TotalAssets,
    List<BsRow> Liabilities, decimal TotalLiab, List<BsRow> Equity, decimal TotalEquity);

public interface IAccountingService
{
    Task<List<Account>> GetAccountsAsync();
    Task<Account?> GetAccountAsync(string code);
    Task<List<JournalEntry>> GetEntriesAsync(DateTime? from = null, DateTime? to = null);
    Task<JournalEntry?> GetEntryAsync(int id);
    Task<int> PostAsync(JournalEntry entry);
    Task<List<TrialRow>> TrialBalanceAsync(DateTime? from = null, DateTime? to = null);
    Task<(Account acc, List<LedgerRow> rows)?> LedgerAsync(string code, DateTime? from = null, DateTime? to = null);
    Task<(decimal revenue, decimal expense, decimal cash, decimal receivable, int entries)> DashboardAsync();
    /// <summary>Ghi nhận 1 nghiệp vụ bán hàng: Nợ 131 (phải thu) / Có 511 (doanh thu) + Có 3331 (thuế GTGT).</summary>
    Task<int> PostSaleAsync(string customer, decimal netAmount, decimal vatAmount, string? refNo, string user);
    Task<IncomeStatement> IncomeStatementAsync(DateTime? from = null, DateTime? to = null);
    Task<BalanceSheet> BalanceSheetAsync(DateTime? asOf = null);
    /// <summary>Kết chuyển cuối kỳ qua TK 911: doanh thu/chi phí → 911, lãi/lỗ → 421.</summary>
    Task<int> PostClosingAsync(string user);
}

public class AccountingService(AppDbContext db) : IAccountingService
{
    public Task<List<Account>> GetAccountsAsync() =>
        db.Accounts.OrderBy(a => a.Code).ToListAsync();

    public Task<Account?> GetAccountAsync(string code) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Code == code);

    public async Task<List<JournalEntry>> GetEntriesAsync(DateTime? from = null, DateTime? to = null)
    {
        var q = db.JournalEntries.Include(e => e.Lines).AsQueryable();
        if (from.HasValue) q = q.Where(e => e.Date >= from.Value);
        if (to.HasValue) q = q.Where(e => e.Date <= to.Value);
        var list = await q.ToListAsync();
        return list.OrderByDescending(e => e.Date).ThenByDescending(e => e.Id).ToList();
    }

    public Task<JournalEntry?> GetEntryAsync(int id) =>
        db.JournalEntries.Include(e => e.Lines).FirstOrDefaultAsync(e => e.Id == id);

    public async Task<int> PostAsync(JournalEntry entry)
    {
        entry.Lines = entry.Lines.Where(l => l.Debit > 0 || l.Credit > 0).ToList();
        if (entry.Lines.Count < 2)
            throw new InvalidOperationException("Bút toán cần ít nhất 2 dòng định khoản.");
        if (entry.TotalDebit != entry.TotalCredit)
            throw new InvalidOperationException($"Bút toán KHÔNG cân: Nợ {entry.TotalDebit:N0} ≠ Có {entry.TotalCredit:N0}.");
        if (entry.TotalDebit <= 0)
            throw new InvalidOperationException("Tổng phát sinh phải lớn hơn 0.");

        var validCodes = await db.Accounts.Select(a => a.Code).ToListAsync();
        foreach (var l in entry.Lines)
            if (!validCodes.Contains(l.AccountCode))
                throw new InvalidOperationException($"Tài khoản '{l.AccountCode}' không tồn tại trong hệ thống TK.");

        var count = await db.JournalEntries.CountAsync();
        entry.EntryNo = $"BT{DateTime.Now:yyMMdd}-{count + 1:D4}";
        db.JournalEntries.Add(entry);
        await db.SaveChangesAsync();
        return entry.Id;
    }

    public async Task<List<TrialRow>> TrialBalanceAsync(DateTime? from = null, DateTime? to = null)
    {
        var q = db.JournalLines.Include(l => l.JournalEntry).AsQueryable();
        if (from.HasValue) q = q.Where(l => l.JournalEntry.Date >= from.Value);
        if (to.HasValue) q = q.Where(l => l.JournalEntry.Date <= to.Value);
        var lines = await q.ToListAsync();               // materialize (SQLite không SUM decimal server-side)
        var accounts = await db.Accounts.ToListAsync();

        var rows = new List<TrialRow>();
        foreach (var a in accounts.OrderBy(a => a.Code))
        {
            var accLines = lines.Where(l => l.AccountCode == a.Code).ToList();
            if (accLines.Count == 0) continue;
            var d = accLines.Sum(l => l.Debit);
            var c = accLines.Sum(l => l.Credit);
            var bal = a.IsDebitNormal ? d - c : c - d;
            rows.Add(new TrialRow(a.Code, a.Name, a.Type, d, c, bal));
        }
        return rows;
    }

    public async Task<(Account acc, List<LedgerRow> rows)?> LedgerAsync(string code, DateTime? from = null, DateTime? to = null)
    {
        var acc = await GetAccountAsync(code);
        if (acc == null) return null;

        var lines = await db.JournalLines.Include(l => l.JournalEntry)
            .Where(l => l.AccountCode == code).ToListAsync();
        var ordered = lines.OrderBy(l => l.JournalEntry.Date).ThenBy(l => l.JournalEntryId).ToList();

        decimal running = 0;
        var rows = new List<LedgerRow>();
        foreach (var l in ordered)
        {
            if (from.HasValue && l.JournalEntry.Date < from.Value) { running += acc.IsDebitNormal ? l.Debit - l.Credit : l.Credit - l.Debit; continue; }
            if (to.HasValue && l.JournalEntry.Date > to.Value) continue;
            running += acc.IsDebitNormal ? l.Debit - l.Credit : l.Credit - l.Debit;
            rows.Add(new LedgerRow(l.JournalEntry.Date, l.JournalEntry.EntryNo, l.JournalEntry.Description, l.Debit, l.Credit, running));
        }
        return (acc, rows);
    }

    public async Task<(decimal revenue, decimal expense, decimal cash, decimal receivable, int entries)> DashboardAsync()
    {
        var lines = await db.JournalLines.ToListAsync();
        decimal Sum(Func<JournalLine, bool> pick, bool debit) => lines.Where(pick).Sum(l => debit ? l.Debit : l.Credit);
        var revenue = Sum(l => l.AccountCode.StartsWith("511"), false) - Sum(l => l.AccountCode.StartsWith("511"), true);
        var expense = Sum(l => l.AccountCode.StartsWith("632") || l.AccountCode.StartsWith("642") || l.AccountCode.StartsWith("641"), true)
                    - Sum(l => l.AccountCode.StartsWith("632") || l.AccountCode.StartsWith("642") || l.AccountCode.StartsWith("641"), false);
        var cash = Sum(l => l.AccountCode.StartsWith("111") || l.AccountCode.StartsWith("112"), true)
                 - Sum(l => l.AccountCode.StartsWith("111") || l.AccountCode.StartsWith("112"), false);
        var receivable = Sum(l => l.AccountCode.StartsWith("131"), true) - Sum(l => l.AccountCode.StartsWith("131"), false);
        var entries = await db.JournalEntries.CountAsync();
        return (revenue, expense, cash, receivable, entries);
    }

    public Task<int> PostSaleAsync(string customer, decimal netAmount, decimal vatAmount, string? refNo, string user)
    {
        if (netAmount <= 0) throw new InvalidOperationException("Tiền hàng phải lớn hơn 0.");
        if (vatAmount < 0) throw new InvalidOperationException("Thuế GTGT không được âm.");
        var entry = new JournalEntry
        {
            Date = DateTime.Today,
            Description = $"Doanh thu bán hàng — {customer}",
            RefNo = refNo,
            CreatedBy = user,
            Lines =
            [
                new JournalLine { AccountCode = "131", Debit = netAmount + vatAmount, Note = "Phải thu khách hàng" },
                new JournalLine { AccountCode = "511", Credit = netAmount, Note = "Doanh thu bán hàng" },
                new JournalLine { AccountCode = "3331", Credit = vatAmount, Note = "Thuế GTGT đầu ra" }
            ]
        };
        return PostAsync(entry);
    }

    // Số dư (sumNợ, sumCó) theo từng tài khoản, tính đến ngày asOf.
    private async Task<Dictionary<string, (decimal d, decimal c)>> BalancesAsync(DateTime? asOf = null)
    {
        var q = db.JournalLines.Include(l => l.JournalEntry).AsQueryable();
        if (asOf.HasValue) q = q.Where(l => l.JournalEntry.Date <= asOf.Value);
        var lines = await q.ToListAsync();
        return lines.GroupBy(l => l.AccountCode)
            .ToDictionary(g => g.Key, g => (g.Sum(x => x.Debit), g.Sum(x => x.Credit)));
    }

    public async Task<IncomeStatement> IncomeStatementAsync(DateTime? from = null, DateTime? to = null)
    {
        var q = db.JournalLines.Include(l => l.JournalEntry).AsQueryable();
        if (from.HasValue) q = q.Where(l => l.JournalEntry.Date >= from.Value);
        if (to.HasValue) q = q.Where(l => l.JournalEntry.Date <= to.Value);
        var lines = await q.ToListAsync();
        decimal Cr(string p) => lines.Where(l => l.AccountCode.StartsWith(p)).Sum(l => l.Credit - l.Debit); // TK dư Có
        decimal Dr(string p) => lines.Where(l => l.AccountCode.StartsWith(p)).Sum(l => l.Debit - l.Credit); // TK dư Nợ

        var revenue = Cr("511");
        var cogs = Dr("632");
        var gross = revenue - cogs;
        var finRev = Cr("515");
        var finExp = Dr("635");
        var admin = Dr("642");
        var net = gross + finRev - finExp - admin;
        return new IncomeStatement(revenue, cogs, gross, finRev, finExp, admin, net);
    }

    public async Task<BalanceSheet> BalanceSheetAsync(DateTime? asOf = null)
    {
        var bal = await BalancesAsync(asOf);
        var accounts = await db.Accounts.ToListAsync();
        var byType = accounts.ToDictionary(a => a.Code, a => a);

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

    public async Task<int> PostClosingAsync(string user)
    {
        var bal = await BalancesAsync();
        decimal Net(string p, bool creditNormal)
        {
            var keys = bal.Keys.Where(k => k.StartsWith(p));
            return keys.Sum(k => creditNormal ? bal[k].c - bal[k].d : bal[k].d - bal[k].c);
        }

        var revenue = Net("511", true) + Net("515", true);
        var expense = Net("632", false) + Net("635", false) + Net("642", false);
        if (revenue == 0 && expense == 0)
            throw new InvalidOperationException("Không có doanh thu/chi phí để kết chuyển (có thể đã kết chuyển).");

        using var tx = await db.Database.BeginTransactionAsync();
        int lastId = 0;
        // 1) Kết chuyển doanh thu → 911
        if (revenue != 0)
        {
            var e = new JournalEntry { Date = DateTime.Today, Description = "Kết chuyển doanh thu xác định KQKD", CreatedBy = user };
            if (Net("511", true) != 0) e.Lines.Add(new JournalLine { AccountCode = "511", Debit = Net("511", true), Note = "K/c doanh thu" });
            if (Net("515", true) != 0) e.Lines.Add(new JournalLine { AccountCode = "515", Debit = Net("515", true), Note = "K/c DT tài chính" });
            e.Lines.Add(new JournalLine { AccountCode = "911", Credit = revenue, Note = "Xác định KQKD" });
            lastId = await PostAsync(e);
        }
        // 2) Kết chuyển chi phí → 911
        if (expense != 0)
        {
            var e = new JournalEntry { Date = DateTime.Today, Description = "Kết chuyển chi phí xác định KQKD", CreatedBy = user };
            e.Lines.Add(new JournalLine { AccountCode = "911", Debit = expense, Note = "Xác định KQKD" });
            if (Net("632", false) != 0) e.Lines.Add(new JournalLine { AccountCode = "632", Credit = Net("632", false), Note = "K/c giá vốn" });
            if (Net("635", false) != 0) e.Lines.Add(new JournalLine { AccountCode = "635", Credit = Net("635", false), Note = "K/c CP tài chính" });
            if (Net("642", false) != 0) e.Lines.Add(new JournalLine { AccountCode = "642", Credit = Net("642", false), Note = "K/c CP QLKD" });
            lastId = await PostAsync(e);
        }
        // 3) Kết chuyển lãi/lỗ → 421
        var profit = revenue - expense;
        if (profit != 0)
        {
            var e = new JournalEntry { Date = DateTime.Today, Description = "Kết chuyển lãi/lỗ sau thuế", CreatedBy = user };
            if (profit > 0) { e.Lines.Add(new JournalLine { AccountCode = "911", Debit = profit, Note = "Lãi" }); e.Lines.Add(new JournalLine { AccountCode = "421", Credit = profit, Note = "LN chưa phân phối" }); }
            else { e.Lines.Add(new JournalLine { AccountCode = "421", Debit = -profit, Note = "Lỗ" }); e.Lines.Add(new JournalLine { AccountCode = "911", Credit = -profit, Note = "Kết chuyển lỗ" }); }
            lastId = await PostAsync(e);
        }
        await tx.CommitAsync();
        return lastId;
    }
}
