using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MiniAccounting.Controllers;
using MiniAccounting.Data;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

public class ExportTests
{
    private sealed class NullCache : ICache
    {
        public bool Enabled => false;
        public Task<T?> GetAsync<T>(string key) => Task.FromResult<T?>(default);
        public Task SetAsync<T>(string key, T value, TimeSpan ttl) => Task.CompletedTask;
        public Task RemoveByPrefixAsync(string prefix) => Task.CompletedTask;
    }

    private static async Task<(ApiV1Controller ctrl, IAccountingService acc, SqliteConnection conn)> NewControllerAsync()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var tenant = new TenantContext { OrgId = TenantContext.DefaultOrgId };
        var db = new AppDbContext(opt, tenant);
        db.Database.EnsureCreated();
        await Seeder.SeedAsync(db);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore();
        var sp = services.BuildServiceProvider();

        var acc = new AccountingService(db);
        var export = new ExportService(acc);
        var ctrl = new ApiV1Controller(acc, export, new NullCache(), tenant)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = sp }
            }
        };
        ctrl.HttpContext.Response.Body = new MemoryStream();
        return (ctrl, acc, conn);
    }

    private static async Task<(int statusCode, string? contentType, byte[] body)> ExecuteAsync(ApiV1Controller ctrl, IActionResult result)
    {
        var ms = new MemoryStream();
        ctrl.HttpContext.Response.Body = ms;
        await result.ExecuteResultAsync(ctrl.ControllerContext);
        return (ctrl.HttpContext.Response.StatusCode, ctrl.HttpContext.Response.ContentType, ms.ToArray());
    }

    [Fact]
    public async Task ExportLedgerXlsx_Returns200_ValidWorkbookWithFiveSheets()
    {
        var (ctrl, _, conn) = await NewControllerAsync();
        using (conn)
        {
            var actionResult = await ctrl.ExportLedgerXlsx(null, null);
            var fileResult = Assert.IsType<FileContentResult>(actionResult);
            var (status, contentType, bytes) = await ExecuteAsync(ctrl, fileResult);

            Assert.Equal(StatusCodes.Status200OK, status);
            Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", contentType);
            Assert.True(bytes.Length > 4);
            Assert.Equal((byte)'P', bytes[0]);
            Assert.Equal((byte)'K', bytes[1]);
            Assert.Equal(0x03, bytes[2]);
            Assert.Equal(0x04, bytes[3]);

            using var wb = new XLWorkbook(new MemoryStream(bytes));
            Assert.Equal(5, wb.Worksheets.Count);

            var expectedSheets = new[]
            {
                "HeThongTaiKhoan",
                "SoNhatKyChung",
                "CanDoiPhatSinh",
                "BaoCaoKQKD",
                "CanDoiKeToan"
            };
            foreach (var name in expectedSheets)
            {
                Assert.True(wb.Worksheets.Contains(name), $"Missing worksheet {name}");
                var ws = wb.Worksheet(name);
                Assert.True(ws.LastRowUsed()?.RowNumber() > 1, $"Worksheet {name} has no data rows");
            }
        }
    }

    [Fact]
    public async Task ExportReportsPdf_Returns200_ValidPdfBytes()
    {
        var (ctrl, _, conn) = await NewControllerAsync();
        using (conn)
        {
            var actionResult = await ctrl.ExportReportsPdf(null, null);
            var fileResult = Assert.IsType<FileContentResult>(actionResult);
            var (status, contentType, bytes) = await ExecuteAsync(ctrl, fileResult);

            Assert.Equal(StatusCodes.Status200OK, status);
            Assert.Equal("application/pdf", contentType);
            Assert.True(bytes.Length > 100);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
        }
    }

    [Fact]
    public async Task ExportVoucherPdf_ValidEntry_Returns200_ValidPdfBytes()
    {
        var (ctrl, acc, conn) = await NewControllerAsync();
        using (conn)
        {
            var entries = await acc.GetEntriesAsync();
            Assert.NotEmpty(entries);
            var firstId = entries[0].Id;

            var actionResult = await ctrl.ExportVoucherPdf(firstId);
            var fileResult = Assert.IsType<FileContentResult>(actionResult);
            var (status, contentType, bytes) = await ExecuteAsync(ctrl, fileResult);

            Assert.Equal(StatusCodes.Status200OK, status);
            Assert.Equal("application/pdf", contentType);
            Assert.True(bytes.Length > 100);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(bytes, 0, 5));
        }
    }

    [Fact]
    public async Task ExportVoucherPdf_InvalidEntry_Returns404()
    {
        var (ctrl, _, conn) = await NewControllerAsync();
        using (conn)
        {
            var actionResult = await ctrl.ExportVoucherPdf(999_999);
            var notFound = Assert.IsType<NotFoundObjectResult>(actionResult);
            Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        }
    }
}
