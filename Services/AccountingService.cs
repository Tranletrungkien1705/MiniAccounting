using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record TrialRow(string Code, string Name, AccountType Type, decimal Debit, decimal Credit, decimal Balance);
public record LedgerRow(DateTime Date, string EntryNo, string Description, decimal Debit, decimal Credit, decimal Running);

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
}
