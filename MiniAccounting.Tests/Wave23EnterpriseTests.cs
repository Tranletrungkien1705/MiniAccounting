using System.Text;
using ClosedXML.Excel;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

public class Wave23EnterpriseTests
{
    private static async Task<(AppDbContext db, IAccountingService acc, IEnterpriseModulesService ent, IExportService exp, SqliteConnection conn)> NewHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        await Seeder.SeedAsync(db);
        var acc = new AccountingService(db);
        var ent = new EnterpriseModulesService(db, acc);
        var exp = new ExportService(acc, ent);
        return (db, acc, ent, exp, conn);
    }

    [Fact]
    public async Task FixedAssetDepreciation_And_Disposal_PostBalancedEntries()
    {
        var (_, acc, ent, exp, conn) = await NewHarness();
        using (conn)
        {
            var periodCode = DateTime.Today.ToString("yyyy-MM");
            var run = await ent.ExecuteMonthlyDepreciationAsync(periodCode, "chief_acc");
            Assert.True(run.TotalDepreciation > 0);
            Assert.Equal(4, run.AssetCount);
            Assert.NotNull(run.JournalEntryId);

            // Idempotent check
            await Assert.ThrowsAnyAsync<InvalidOperationException>(() => ent.ExecuteMonthlyDepreciationAsync(periodCode, "chief_acc"));

            var entry = await acc.GetEntryAsync(run.JournalEntryId!.Value);
            Assert.True(entry!.IsBalanced);

            var assets = await ent.QueryFixedAssetsAsync(null, null, null, 1, 15);
            var disposed = await ent.DisposeFixedAssetAsync(assets.Items[0].Id, 300_000_000m, DateTime.Today, "chief_acc");
            Assert.Equal("Disposed", disposed.Status);

            var xlsx = await exp.BuildFixedAssetsWorkbookAsync();
            Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, xlsx[..4]);
            var pdf = await exp.BuildFixedAssetsPdfAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        }
    }

    [Fact]
    public async Task FxRevaluation413_PostsBalancedEntry_AndTransfersTo515Or635()
    {
        var (_, acc, ent, exp, conn) = await NewHarness();
        using (conn)
        {
            var periodCode = DateTime.Today.ToString("yyyy-MM");
            var preview = await ent.GetFxRevaluationPreviewAsync(periodCode);
            Assert.NotEmpty(preview.Items);
            Assert.True(preview.TotalGain > 0 || preview.TotalLoss > 0);

            var entry = await ent.ExecuteFxRevaluationAsync(periodCode, "chief_acc");
            Assert.Equal("FxRevaluation", entry.EntryType);
            Assert.True(entry.IsBalanced);
            Assert.Contains(entry.Lines, l => l.AccountCode == "413");
            Assert.Contains(entry.Lines, l => l.AccountCode is "515" or "635");

            var pdf = await exp.BuildFxRevalPdfAsync(periodCode);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        }
    }

    [Fact]
    public async Task CashBankFeed_CashFlowB03_And_CostCenterBudget_WorkAndExport()
    {
        var (_, _, ent, exp, conn) = await NewHarness();
        using (conn)
        {
            var banks = await ent.QueryBankAccountsAsync("Bank", null, 1, 15);
            Assert.NotEmpty(banks.Items);

            var import = await ent.ImportBankFeedAsync(banks.Items[0].Id,
            [
                new BankFeedRowInput(DateTime.Today, "VCB-NEW-88", "KH-SHOPEE", "Thanh toan HD-SP-2026-002", 17_600_000m, 0m),
                new BankFeedRowInput(DateTime.Today, "VCB-NEW-88", "KH-SHOPEE", "Duplicate row", 17_600_000m, 0m)
            ], "cashier");
            Assert.Equal(1, import.Added);
            Assert.Equal(1, import.SkippedDuplicates);

            var cf = await ent.GetCashFlowStatementAsync(DateTime.Today.AddDays(-60), DateTime.Today);
            Assert.True(cf.IsReconciled);
            Assert.Equal(13, cf.Forecast13Weeks.Count);

            var ccBi = await ent.GetCostCenterBudgetBiAsync(DateTime.Today.AddDays(-60), DateTime.Today);
            Assert.True(ccBi.Channels.Count >= 5);

            var cfPdf = await exp.BuildCashFlowPdfAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(cfPdf, 0, 5));
            var chPdf = await exp.BuildChannelPnlPdfAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(chPdf, 0, 5));
            var bookXlsx = await exp.BuildCashBankWorkbookAsync(banks.Items[0].Id);
            Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, bookXlsx[..4]);
        }
    }

    [Fact]
    public async Task TaxDeclaration01Gtgt_NineStepChecklist_And_ControlTower_Work()
    {
        var (_, acc, ent, exp, conn) = await NewHarness();
        using (conn)
        {
            await acc.PostSaleAsync("Công ty Test VAT Kỳ Hiện Tại", 50_000_000m, 5_000_000m, "HD-VAT-CUR-01", "tax_acc");
            var decl = await ent.GenerateTaxDeclarationAsync("01/GTGT", DateTime.Today.ToString("yyyy-MM"), 0m, "tax_acc");
            Assert.Equal("01/GTGT", decl.FormCode);
            Assert.True(decl.OutputVat35 >= 5_000_000m);
            var submitted = await ent.SubmitTaxDeclarationAsync(decl.Id, "tax_acc");
            Assert.Equal("Submitted", submitted.Status);

            var periods = await acc.QueryFiscalPeriodsAsync(null, null, 1, 15);
            var checklist = await acc.GetPeriodChecklistAsync(periods.Items[0].Id);
            Assert.Equal(9, checklist.TotalCount);

            var tower = await ent.GetControlTowerAsync();
            Assert.Equal(4, tower.Checks.Count);

            var taxPdf = await exp.BuildTax01GtgtPdfAsync();
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(taxPdf, 0, 5));
            using var wb = new XLWorkbook(new MemoryStream(await exp.BuildTax01GtgtWorkbookAsync()));
            Assert.True(wb.Worksheets.Contains("ToKhai_01GTGT"));
        }
    }
}
