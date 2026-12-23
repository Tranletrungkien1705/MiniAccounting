using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

/// <summary>Chốt các lỗi tiền và phân tách tổ chức đã sửa ngày 23/12/2026.</summary>
public class BugFixes1223Tests
{
    private sealed class Ctx : IDisposable
    {
        public readonly SqliteConnection Conn = new("DataSource=:memory:");
        public readonly AppDbContext Db;
        public readonly AccountingService Acc;
        public readonly EnterpriseModulesService Ent;

        public Ctx()
        {
            Conn.Open();
            Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(Conn).Options, new TenantContext());
            Seeder.SeedAsync(Db).GetAwaiter().GetResult();
            Acc = new AccountingService(Db);
            Ent = new EnterpriseModulesService(Db, Acc);
        }

        public async Task<ArApInvoice> IssueArAsync(decimal subtotal)
        {
            var partner = await Db.Partners.FirstAsync();
            var inv = await Acc.CreateInvoiceAsync(new ArApInvoice { InvoiceKind = "AR", PartnerId = partner.Id, Subtotal = subtotal, VatRate = 10, InvoiceDate = DateTime.Today });
            return inv.Status == "Issued" ? inv : await Acc.IssueInvoiceAsync(inv.Id, "test");
        }

        public void Dispose() { Db.Dispose(); Conn.Dispose(); }
    }

    private static JournalEntry Entry(string dr, string cr, decimal amount, DateTime? date = null) => new()
    {
        Description = "Test", Date = date ?? DateTime.Today,
        Lines = { new JournalLine { AccountCode = dr, Debit = amount }, new JournalLine { AccountCode = cr, Credit = amount } }
    };

    [Fact]
    public async Task OrgId_LayTuPhien_KhongNhanTuNguoiGoi()
    {
        using var c = new Ctx();
        var other = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var cc = new CostCenter { OrgId = other, Code = "CC-X", Name = "X" };
        c.Db.CostCenters.Add(cc);
        await c.Db.SaveChangesAsync();
        Assert.Equal(TenantContext.DefaultOrgId, cc.OrgId);
        cc.OrgId = other;
        cc.Name = "Y";
        await c.Db.SaveChangesAsync();
        c.Db.ChangeTracker.Clear();
        var saved = await c.Db.CostCenters.SingleAsync(x => x.Code == "CC-X");
        Assert.Equal((TenantContext.DefaultOrgId, "Y"), (saved.OrgId, saved.Name));
    }

    [Fact]
    public async Task Dashboard_KeepsRevenue_AfterClosing911()
    {
        using var c = new Ctx();
        await c.Acc.PostAsync(Entry("111", "511", 1_000_000));
        var before = (await c.Acc.DashboardAsync()).revenue;
        await c.Acc.PostAsync(Entry("511", "911", 1_000_000));
        Assert.Equal(before, (await c.Acc.DashboardAsync()).revenue);
    }

    [Fact]
    public async Task Post_NegativeOrTwoSidedLine_Throws()
    {
        using var c = new Ctx();
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Acc.PostAsync(Entry("111", "511", -5)));
        var both = Entry("111", "511", 100);
        both.Lines.Add(new JournalLine { AccountCode = "112", Debit = 50, Credit = 50 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Acc.PostAsync(both));
    }

    [Fact]
    public async Task PostSale_SameRefTwice_RecordsOnce()
    {
        using var c = new Ctx();
        var a = await c.Acc.PostSaleAsync("Khách", 100_000, 10_000, "DH-1", "t");
        Assert.Equal(a, await c.Acc.PostSaleAsync("Khách", 100_000, 10_000, "DH-1", "t"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Acc.PostSaleAsync("Khách", 200_000, 0, "DH-1", "t"));
    }

    [Fact]
    public async Task ReversingReceipt_ReopensInvoice()
    {
        using var c = new Ctx();
        var inv = await c.IssueArAsync(1_000_000);
        var (_, alloc) = await c.Acc.MatchPaymentAsync(inv.Id, 1_100_000, "BankTransfer", "REF", DateTime.Today, "t", null);
        await c.Acc.ReverseEntryAsync(alloc.JournalEntryId!.Value, "t", "sai");
        var back = await c.Db.ArApInvoices.AsNoTracking().FirstAsync(i => i.Id == inv.Id);
        Assert.Equal(0, back.PaidAmount);
        Assert.Equal("Issued", back.Status);
    }

    [Fact]
    public async Task BankOverpayment_PostsWholeAmount()
    {
        using var c = new Ctx();
        var inv = await c.IssueArAsync(1_000_000);
        var line = new BankStatementLine { RefNo = "FT-OVER", TxnDate = DateTime.Today, Inflow = 1_500_000, Description = "x", MatchStatus = "Unmatched" };
        c.Db.BankStatementLines.Add(line);
        await c.Db.SaveChangesAsync();
        await c.Ent.MatchBankFeedLineAsync(line.Id, inv.Id, "t");
        var bank = await c.Db.JournalLines.Include(l => l.JournalEntry).Where(l => l.JournalEntry.RefNo == "FT-OVER" && l.AccountCode.StartsWith("112")).ToListAsync();
        Assert.Equal(1_500_000, bank.Sum(l => l.Debit));
    }

    [Fact]
    public void VietQr_WithoutAccount_IsEmpty()
    {
        Assert.Equal("", VietQrPayloadHelper.BuildVietQrImageUrl("", "", 1000, "x", ""));
        Assert.Equal("", VietQrPayloadHelper.BuildEmvCoPayload("970436", "", 1000, "x"));
    }
}
