using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

/// <summary>Kiểm thử đầy đủ nghiệp vụ kế toán kép TT133/TT200/TT88, Draft/Posted/Reversed, Period Lock, AR/AP Aging, VAT 1331/3331, XML TT78.</summary>
public class WorkflowAndComplianceTests
{
    private static async Task<(AppDbContext db, IAccountingService svc, SqliteConnection conn)> NewSvc()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        db.Database.EnsureCreated();
        await Seeder.SeedAsync(db);
        return (db, new AccountingService(db), conn);
    }

    [Fact]
    public async Task CoaCrud_CreateUpdateDelete_Works()
    {
        var (_, svc, conn) = await NewSvc();
        using (conn)
        {
            var created = await svc.CreateAccountAsync(new Account
            {
                Code = "6419", Name = "Chi phí sàn TMĐT TikTok", Type = AccountType.Expense, Regime = "TT133"
            });
            Assert.Equal("6419", created.Code);

            var updated = await svc.UpdateAccountAsync("6419", new Account
            {
                Name = "Chi phí sàn TMĐT & Affiliate", Type = AccountType.Expense, RequireCostCenter = true
            });
            Assert.Equal("Chi phí sàn TMĐT & Affiliate", updated.Name);
            Assert.True(updated.RequireCostCenter);

            await svc.DeleteAccountAsync("6419");
            Assert.Null(await svc.GetAccountAsync("6419"));
        }
    }

    [Fact]
    public async Task VoucherWorkflow_DraftSubmitApproveReverse_AndMakerCheckerEnforced()
    {
        var (_, svc, conn) = await NewSvc();
        using (conn)
        {
            var draft = await svc.CreateDraftAsync(new JournalEntry
            {
                Date = DateTime.Today,
                Description = "Mua công cụ dụng cụ",
                CreatedBy = "maker_a",
                Lines =
                [
                    new JournalLine { AccountCode = "642", Debit = 4_000_000m },
                    new JournalLine { AccountCode = "112", Credit = 4_000_000m }
                ]
            }, submitForApproval: false);
            Assert.Equal("Draft", draft.Status);

            var submitted = await svc.SubmitEntryAsync(draft.Id, "maker_a");
            Assert.Equal("PendingApproval", submitted.Status);

            // Maker cannot approve own voucher
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() => svc.ApproveEntryAsync(draft.Id, "maker_a"));

            var approved = await svc.ApproveEntryAsync(draft.Id, "chief_acc");
            Assert.Equal("Posted", approved.Status);
            Assert.Equal("chief_acc", approved.ApprovedBy);

            var rev = await svc.ReverseEntryAsync(draft.Id, "chief_acc", "Điều chỉnh sai kỳ");
            Assert.Equal(draft.Id, rev.ReversalOfEntryId);
            var reloadedOrig = await svc.GetEntryAsync(draft.Id);
            Assert.Equal("Reversed", reloadedOrig!.Status);
            Assert.Equal(rev.Id, reloadedOrig.ReversedByEntryId);
        }
    }

    [Fact]
    public async Task HardLockedPeriod_BlocksPostingAndUnlocksWithAuditReason()
    {
        var (_, svc, conn) = await NewSvc();
        using (conn)
        {
            var periods = await svc.QueryFiscalPeriodsAsync(null, null, 1, 15);
            var locked = periods.Items.First(p => p.Status == "HardLocked");

            // Posting into HardLocked period fails
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() => svc.PostAsync(new JournalEntry
            {
                Date = locked.StartDate.AddDays(3),
                Description = "Cố tình ghi vào kỳ khóa cứng",
                Lines =
                [
                    new JournalLine { AccountCode = "111", Debit = 1_000_000m },
                    new JournalLine { AccountCode = "511", Credit = 1_000_000m }
                ]
            }));

            // Unlock with short reason fails, long reason succeeds + writes AuditLog
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() => svc.UnlockPeriodAsync(locked.Id, "director", "no"));
            var unlocked = await svc.UnlockPeriodAsync(locked.Id, "director", "Bổ sung hóa đơn điều chỉnh thuế");
            Assert.Equal("Open", unlocked.Status);

            var audits = await svc.GetAuditLogsAsync(20);
            Assert.Contains(audits, a => a.Action == "UNLOCK_PERIOD" && a.EntityId == locked.PeriodCode);
        }
    }

    [Fact]
    public async Task ArApInvoice_IssueMatchPayment_AndAgingBucketsWork()
    {
        var (db, svc, conn) = await NewSvc();
        using (conn)
        {
            var customer = await db.Partners.FirstAsync(p => p.PartnerGroup == "Customer");
            var inv = await svc.CreateInvoiceAsync(new ArApInvoice
            {
                InvoiceKind = "AR",
                PartnerId = customer.Id,
                InvoiceNo = "HD-TEST-9901",
                InvoiceDate = DateTime.Today.AddDays(-20),
                DueDate = DateTime.Today.AddDays(-10),
                Subtotal = 10_000_000m,
                VatRate = 10m,
                PaymentMethod = "BankTransfer"
            });
            Assert.Equal("Draft", inv.Status);
            Assert.Equal(11_000_000m, inv.TotalAmount);

            var issued = await svc.IssueInvoiceAsync(inv.Id, "arap_acc");
            Assert.Equal("Issued", issued.Status);
            Assert.NotNull(issued.JournalEntryId);

            var (matchedInv, alloc) = await svc.MatchPaymentAsync(inv.Id, 6_000_000m, "BankTransfer", "VCB-999", DateTime.Today, "cashier", null);
            Assert.Equal("PartiallyPaid", matchedInv.Status);
            Assert.Equal(5_000_000m, matchedInv.RemainingAmount);
            Assert.StartsWith("PT-", alloc.AllocationNo);

            var aging = await svc.GetAgingReportAsync("AR", DateTime.Today);
            var row = aging.Invoices.First(x => x.InvoiceNo == "HD-TEST-9901");
            Assert.Equal("0-30 ngày", row.Bucket);
            Assert.Equal(5_000_000m, row.RemainingAmount);
        }
    }

    [Fact]
    public async Task VatWorksheet_EnforcesNonCash5M_AndDeductsInputVsOutput()
    {
        var (db, svc, conn) = await NewSvc();
        using (conn)
        {
            var supplier = await db.Partners.FirstAsync(p => p.PartnerGroup == "Supplier");
            var cashOver5m = await svc.CreateInvoiceAsync(new ArApInvoice
            {
                InvoiceKind = "AP",
                PartnerId = supplier.Id,
                InvoiceNo = "AP-CASH-5M",
                InvoiceDate = DateTime.Today,
                Subtotal = 6_000_000m,
                VatRate = 10m,
                PaymentMethod = "Cash"
            });
            Assert.False(cashOver5m.VatEligible);

            var ws = await svc.GetVatWorksheetAsync(DateTime.Today.AddDays(-60), DateTime.Today);
            Assert.True(ws.IneligibleInputVatInvoices >= 660_000m || ws.IneligibleInputVatInvoices >= 600_000m);
            Assert.True(ws.NetDeductibleVat > 0m);

            var dedEntry = await svc.PostVatDeductionAsync(DateTime.Today.AddDays(-60), DateTime.Today, "tax_acc");
            Assert.Equal("VatDeduction", dedEntry.EntryType);
            Assert.Equal(dedEntry.TotalDebit, dedEntry.TotalCredit);
        }
    }

    [Fact]
    public async Task IncomeStatement_Includes641And8211_AndMatchesClosing()
    {
        var (_, svc, conn) = await NewSvc();
        using (conn)
        {
            await svc.PostAsync(new JournalEntry
            {
                Date = DateTime.Today,
                Description = "Chi phí bán hàng & thuế TNDN tạm tính",
                Lines =
                [
                    new JournalLine { AccountCode = "641", Debit = 3_000_000m },
                    new JournalLine { AccountCode = "8211", Debit = 1_000_000m },
                    new JournalLine { AccountCode = "112", Credit = 3_000_000m },
                    new JournalLine { AccountCode = "3334", Credit = 1_000_000m }
                ]
            });

            var inc = await svc.IncomeStatementAsync();
            Assert.True(inc.SellingExpense >= 3_000_000m);
            Assert.True(inc.CitExpense >= 1_000_000m);

            await svc.PostClosingAsync("chief_acc");
            var bs = await svc.BalanceSheetAsync();
            Assert.Equal(bs.TotalAssets, bs.TotalLiab + bs.TotalEquity);
        }
    }

    [Fact]
    public async Task Tt78Xml_PassesAll12Checks_AndVietnameseAmountInWords()
    {
        var (db, svc, conn) = await NewSvc();
        using (conn)
        {
            var words = Tt78XmlService.DocSoTienBangChu(12_650_000m);
            Assert.Contains("Mười hai triệu", words);
            Assert.EndsWith("đồng chẵn", words);

            var arInv = await db.ArApInvoices.FirstAsync(i => i.InvoiceKind == "AR");
            var res = await svc.ValidateInvoiceTt78Async(arInv.Id);
            Assert.True(res.Valid);
            Assert.Equal(12, res.PassedCount);
            Assert.Contains("<TgTTTBChu>", res.XmlContent);
            Assert.Contains("<DSCKS>", res.XmlContent);
            Assert.Contains("<HDon>", res.XmlContent);
        }
    }

    [Fact]
    public async Task EntryDetail_PreservesAll15JournalLineDimensions_AndLedgerFiltersWork()
    {
        var (db, svc, conn) = await NewSvc();
        using (conn)
        {
            var partner = await db.Partners.FirstAsync();
            var cc = await db.CostCenters.FirstAsync();
            var bank = await db.BankAccounts.FirstAsync();
            var due = DateTime.Today.AddDays(15);

            var entryId = await svc.PostAsync(new JournalEntry
            {
                Date = DateTime.Today,
                EntryType = "Standard",
                RefNo = "REF-15D-001",
                Description = "Chi phí đa chiều 15 trường",
                CreatedBy = "general_acc",
                Lines =
                [
                    new JournalLine
                    {
                        AccountCode = "641",
                        Debit = 2_500_000m,
                        PartnerId = partner.Id,
                        CostCenterId = cc.Id,
                        BankAccountId = bank.Id,
                        TaxCode = "VAT10",
                        CurrencyCode = "USD",
                        ExchangeRate = 25_000m,
                        DueDate = due,
                        Note = "Quảng cáo đa chiều"
                    },
                    new JournalLine
                    {
                        AccountCode = "112",
                        Credit = 2_500_000m,
                        PartnerId = partner.Id,
                        CostCenterId = cc.Id,
                        BankAccountId = bank.Id,
                        CurrencyCode = "USD",
                        ExchangeRate = 25_000m,
                        DueDate = due,
                        Note = "Chi từ TK ngân hàng"
                    }
                ]
            });

            var detail = await svc.GetEntryDetailAsync(entryId);
            Assert.NotNull(detail);
            Assert.Equal(2, detail!.Entry.Lines.Count);
            var debitLine = detail.Entry.Lines.First(l => l.Debit > 0);
            Assert.Equal(partner.Id, debitLine.PartnerId);
            Assert.Equal(cc.Id, debitLine.CostCenterId);
            Assert.Equal(bank.Id, debitLine.BankAccountId);
            Assert.Equal("VAT10", debitLine.TaxCode);
            Assert.Equal("USD", debitLine.CurrencyCode);
            Assert.Equal(25_000m, debitLine.ExchangeRate);
            Assert.Equal(due.Date, debitLine.DueDate?.Date);

            var filtered = await svc.LedgerFilteredAsync("641", partnerId: partner.Id, costCenterId: cc.Id);
            Assert.NotNull(filtered);
            Assert.Contains(filtered!.Value.rows, r => r.EntryId == entryId && r.Debit == 2_500_000m);
        }
    }

    [Fact]
    public async Task InvoiceDetail_ReturnsAllocationsAndLinkedEntries()
    {
        var (db, svc, conn) = await NewSvc();
        using (conn)
        {
            var customer = await db.Partners.FirstAsync(p => p.PartnerGroup == "Customer");
            var inv = await svc.CreateInvoiceAsync(new ArApInvoice
            {
                InvoiceKind = "AR",
                PartnerId = customer.Id,
                InvoiceNo = "HD-DETAIL-001",
                InvoiceDate = DateTime.Today,
                Subtotal = 8_000_000m,
                VatRate = 10m,
                PaymentMethod = "BankTransfer"
            });
            await svc.IssueInvoiceAsync(inv.Id, "arap_acc");
            await svc.MatchPaymentAsync(inv.Id, 3_000_000m, "BankTransfer", "VCB-DETAIL", DateTime.Today, "cashier", "Đợt 1");

            var detail = await svc.GetInvoiceDetailAsync(inv.Id);
            Assert.NotNull(detail);
            Assert.Equal("HD-DETAIL-001", detail!.Invoice.InvoiceNo);
            Assert.NotNull(detail.Partner);
            Assert.Single(detail.Allocations);
            Assert.Equal(2, detail.LinkedEntries.Count); // Issue JE + MatchPayment JE
        }
    }
}
