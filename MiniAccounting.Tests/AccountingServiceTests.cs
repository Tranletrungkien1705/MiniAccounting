using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

/// <summary>Test kế toán kép: guard Nợ=Có, CĐPS cân, ghi doanh thu (131/511/3331), số dư sổ cái.</summary>
public class AccountingServiceTests
{
    private static async Task<(AppDbContext db, IAccountingService svc, SqliteConnection conn)> NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:"); conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        await Seeder.SeedAsync(db);   // nạp hệ thống tài khoản
        return (db, new AccountingService(db), conn);
    }

    private static JournalEntry Balanced(decimal amount)
        => new() { Description = "Test", Lines = { new JournalLine { AccountCode = "111", Debit = amount }, new JournalLine { AccountCode = "511", Credit = amount } } };

    [Fact]
    public async Task Post_Balanced_Ok()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            var id = await svc.PostAsync(Balanced(1_000_000));
            Assert.True(id > 0);
        }
    }

    [Fact]
    public async Task Post_Unbalanced_Throws()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            var e = new JournalEntry { Description = "Lệch", Lines = { new JournalLine { AccountCode = "111", Debit = 100 }, new JournalLine { AccountCode = "511", Credit = 90 } } };
            await Assert.ThrowsAnyAsync<Exception>(() => svc.PostAsync(e));
        }
    }

    [Fact]
    public async Task TrialBalance_TotalsMatch()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            await svc.PostAsync(Balanced(5_000_000));
            var rows = await svc.TrialBalanceAsync();
            var td = rows.Sum(r => r.Debit); var tc = rows.Sum(r => r.Credit);
            Assert.Equal(td, tc);   // tổng phát sinh Nợ = Có
        }
    }

    [Fact]
    public async Task PostSale_CreatesReceivableRevenueVat()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            // Seed có sẵn giao dịch mẫu → đo DELTA sau khi ghi doanh thu.
            var d131_0 = (await svc.LedgerAsync("131"))!.Value.rows.Sum(r => r.Debit);
            var c511_0 = (await svc.LedgerAsync("511"))!.Value.rows.Sum(r => r.Credit);
            await svc.PostSaleAsync("KH A", 10_000_000, 1_000_000, "HD1", "test");
            var d131_1 = (await svc.LedgerAsync("131"))!.Value.rows.Sum(r => r.Debit);
            var c511_1 = (await svc.LedgerAsync("511"))!.Value.rows.Sum(r => r.Credit);
            Assert.Equal(11_000_000, d131_1 - d131_0);   // phải thu tăng = tiền + VAT
            Assert.Equal(10_000_000, c511_1 - c511_0);   // doanh thu tăng
        }
    }

    [Fact]
    public async Task IncomeStatement_ComputesNetProfit()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            var r0 = (await svc.IncomeStatementAsync()).Revenue;
            await svc.PostSaleAsync("KH", 20_000_000, 2_000_000, null, "t");
            var r1 = (await svc.IncomeStatementAsync()).Revenue;
            Assert.Equal(20_000_000, r1 - r0);   // doanh thu tăng đúng phần ghi
        }
    }

    [Fact]
    public async Task BalanceSheet_AssetsEqualLiabilitiesPlusEquity()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            await svc.PostSaleAsync("KH B", 15_000_000, 1_500_000, "HD-B", "test");
            var bs = await svc.BalanceSheetAsync();
            Assert.Equal(bs.TotalAssets, bs.TotalLiab + bs.TotalEquity);
        }
    }

    [Fact]
    public async Task PostClosing_MovesNetProfitTo421()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            var id = await svc.PostClosingAsync("test");
            Assert.True(id > 0);
            var l421 = (await svc.LedgerAsync("421"))!.Value.rows;
            Assert.NotEmpty(l421);
            var bs = await svc.BalanceSheetAsync();
            Assert.Equal(bs.TotalAssets, bs.TotalLiab + bs.TotalEquity);
        }
    }

    [Fact]
    public async Task Seeder_IsIdempotent_AndBalancesAllRichEntries()
    {
        var (db, svc, conn) = await NewSvc(); using (conn)
        {
            await Seeder.SeedAsync(db); // chạy lần 2 kiểm tra idempotent
            var codes = (await svc.GetAccountsAsync()).Select(a => a.Code).ToHashSet();
            foreach (var req in new[] { "1331", "33311", "33312", "3333", "3334", "352", "641", "8211" })
                Assert.Contains(req, codes);

            var entries = await svc.GetEntriesAsync();
            Assert.Equal(23, entries.Count);
            Assert.All(entries, e => Assert.True(e.IsBalanced, $"Unbalanced: {e.EntryNo}"));

            var tb = await svc.TrialBalanceAsync();
            Assert.Equal(tb.Sum(r => r.Debit), tb.Sum(r => r.Credit));
        }
    }
}
