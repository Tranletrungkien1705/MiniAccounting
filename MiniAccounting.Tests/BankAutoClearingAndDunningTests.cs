using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Controllers;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

public class BankAutoClearingAndDunningTests
{
    private static async Task<(AppDbContext db, IAccountingService acc, IEnterpriseModulesService ent, SqliteConnection conn)> NewHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        await Seeder.SeedAsync(db);
        var acc = new AccountingService(db);
        var ent = new EnterpriseModulesService(db, acc);
        return (db, acc, ent, conn);
    }

    [Fact]
    public async Task BankCreditAutoClear_ExtractsInvoiceViaRegex_ReconcilesAr131_And_PostsReceipt112131()
    {
        var (db, acc, ent, conn) = await NewHarness();
        using (conn)
        {
            var invBefore = await db.ArApInvoices.AsNoTracking().FirstAsync(i => i.InvoiceNo == "HD-SP-2026-002");
            Assert.Equal("PartiallyPaid", invBefore.Status);
            Assert.Equal(17_600_000m, invBefore.RemainingAmount);

            var rules = await ent.QueryBankAutoClearingRulesAsync(null, 1, 15);
            Assert.True(rules.Total >= 3);

            // Trigger VietQR / bank credit webhook matching HD-SP-2026-002
            var res = await ent.ProcessBankCreditAutoClearAsync(new BankCreditWebhookReq(
                EventId: "VQR-TEST-SP-002",
                BankCode: "VCB",
                RefNo: "VCB-VQR-889901",
                Amount: 17_600_000m,
                Description: "KH SHOPEE CHUYEN KHOAN VIETQR HD-SP-2026-002",
                CounterpartyName: "Công ty TNHH Shopee Việt Nam",
                SourceApp: "MiniPay-VietQR"
            ), "webhook-test");

            Assert.True(res.Matched, $"Expected Matched=true, got Status={res.Status}, Extracted={res.ExtractedInvoiceCode}, Rule={res.MatchedRuleCode}, Msg={res.Message}");
            Assert.False(res.IdempotentHit);
            Assert.Equal("HD-SP-2026-002", res.InvoiceNo);
            Assert.Equal(17_600_000m, res.ClearedAmount);
            Assert.Equal("Paid", res.Status);
            Assert.NotNull(res.JournalEntryId);

            // Verify Journal Entry is balanced Phiếu thu Nợ 112 / Có 131
            var je = await acc.GetEntryAsync(res.JournalEntryId!.Value);
            Assert.NotNull(je);
            Assert.True(je!.IsBalanced);
            Assert.Equal("Posted", je.Status);
            Assert.Contains(je.Lines, l => l.AccountCode == "112" && l.Debit == 17_600_000m);
            Assert.Contains(je.Lines, l => l.AccountCode == "131" && l.Credit == 17_600_000m);

            // Verify AR invoice fully reconciled & ArDunningSchedule marked Paid
            var invAfter = await db.ArApInvoices.AsNoTracking().FirstAsync(i => i.InvoiceNo == "HD-SP-2026-002");
            Assert.Equal("Paid", invAfter.Status);
            Assert.Equal(0m, invAfter.RemainingAmount);

            var schedule = await db.ArDunningSchedules.AsNoTracking().FirstOrDefaultAsync(s => s.InvoiceNo == "HD-SP-2026-002");
            Assert.NotNull(schedule);
            Assert.Equal("Paid", schedule!.Status);
            Assert.Equal(0m, schedule.RemainingAmount);

            // Verify idempotency on duplicate EventId
            var dup = await ent.ProcessBankCreditAutoClearAsync(new BankCreditWebhookReq(
                EventId: "VQR-TEST-SP-002",
                BankCode: "VCB",
                RefNo: "VCB-VQR-889901",
                Amount: 17_600_000m,
                Description: "KH SHOPEE CHUYEN KHOAN VIETQR HD-SP-2026-002"
            ), "webhook-test");
            Assert.True(dup.IdempotentHit);
            Assert.Equal(res.JournalEntryId, dup.JournalEntryId);
        }
    }

    [Fact]
    public async Task BankCreditAutoClear_UnmatchedMemo_RecordsUnmatchedStatementLine()
    {
        var (db, _, ent, conn) = await NewHarness();
        using (conn)
        {
            var res = await ent.ProcessBankCreditAutoClearAsync(new BankCreditWebhookReq(
                EventId: "VQR-TEST-UNMATCHED-01",
                BankCode: "VCB",
                RefNo: "VCB-UNK-001",
                Amount: 5_000_000m,
                Description: "CHUYEN KHOAN KHONG GHI SO HOA DON"
            ), "webhook-test");

            Assert.False(res.Matched);
            Assert.Equal("Unmatched", res.Status);
            Assert.Null(res.JournalEntryId);
            Assert.NotNull(res.BankStatementLineId);

            var line = await db.BankStatementLines.AsNoTracking().FirstAsync(b => b.RefNo == "VCB-UNK-001");
            Assert.Equal("Unmatched", line.MatchStatus);
            Assert.Equal(5_000_000m, line.Inflow);
        }
    }

    [Fact]
    public async Task BankAutoClearingRule_Crud_And_InvalidRegexValidation_Works()
    {
        var (_, _, ent, conn) = await NewHarness();
        using (conn)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => ent.SaveBankAutoClearingRuleAsync(new BankAutoClearingRule
            {
                RuleCode = "ACR-BAD",
                RuleName = "Regex lỗi",
                RegexPattern = "([unclosed"
            }));

            var saved = await ent.SaveBankAutoClearingRuleAsync(new BankAutoClearingRule
            {
                RuleCode = "ACR-CUSTOM-99",
                RuleName = "Quy tắc tùy chỉnh hóa đơn lẻ",
                BankCode = "VCB",
                RegexPattern = @"(HD-CUSTOM-\d{4})",
                Priority = 10
            });
            Assert.True(saved.Id > 0);

            await ent.DeleteBankAutoClearingRuleAsync(saved.Id);
            var after = await ent.QueryBankAutoClearingRulesAsync("ACR-CUSTOM-99", 1, 15);
            Assert.Equal(0, after.Total);
        }
    }

    [Fact]
    public async Task ArAging_SendDunningBatch_GeneratesDynamicVietQr_And_AdvancesStage()
    {
        var (db, _, ent, conn) = await NewHarness();
        using (conn)
        {
            var overview = await ent.GetArDunningSchedulesAsync(null, null, null);
            Assert.True(overview.TotalCount >= 2);
            Assert.Contains(overview.Items, s => s.InvoiceNo == "HD-TD-2026-099");

            var target = overview.Items.First(s => s.InvoiceNo == "HD-TD-2026-099");
            var batch = await ent.SendArDunningBatchAsync(new ArDunningBatchReq(
                ScheduleIds: [target.Id],
                Channel: "Email Brevo + Zalo ZNS",
                Note: "Nhắc nợ đợt kiểm thử"
            ), "arap_acc");

            Assert.Equal(1, batch.SentCount);
            Assert.StartsWith("DUNB-", batch.BatchRef);
            var item = Assert.Single(batch.Items);
            Assert.Equal("HD-TD-2026-099", item.InvoiceNo);
            Assert.StartsWith("https://img.vietqr.io/image/", item.VietQrUrl);
            Assert.Contains("A000000727", item.VietQrPayload);
            Assert.True(item.RemainingAmount > 0);

            var updated = await db.ArDunningSchedules.AsNoTracking().FirstAsync(s => s.Id == target.Id);
            Assert.True(updated.SentCount >= 1);
            Assert.Equal(batch.BatchRef, updated.LastBatchRef);
        }
    }

    [Fact]
    public async Task HttpEndpoints_BankAutoClearAndArDunningBatch_WorkEndToEnd()
    {
        await using var host = await MiniAccTestHost.StartAsync();
        using var anon = new HttpClient { BaseAddress = host.BaseAddress };
        var unauth = await anon.PostAsJsonAsync("/api/v1/webhooks/bank-credit-auto-clear", new { amount = 1000 });
        Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);

        // 1. GET rules & schedules
        var rulesResp = await http.GetAsync("/api/v1/bank-clearing-rules");
        Assert.Equal(HttpStatusCode.OK, rulesResp.StatusCode);
        var rulesJson = await rulesResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(rulesJson.GetProperty("total").GetInt32() >= 3);

        var schedResp = await http.GetAsync("/api/v1/ar-aging/dunning-schedules");
        Assert.Equal(HttpStatusCode.OK, schedResp.StatusCode);
        var schedJson = await schedResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(schedJson.GetProperty("totalCount").GetInt32() >= 2);

        // 2. POST /api/v1/ar-aging/send-dunning-batch
        var batchResp = await http.PostAsJsonAsync("/api/v1/ar-aging/send-dunning-batch", new
        {
            channel = "Email Brevo + Zalo ZNS"
        });
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
        var batchJson = await batchResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(batchJson.GetProperty("sentCount").GetInt32() >= 1);
        Assert.StartsWith("https://img.vietqr.io/image/", batchJson.GetProperty("items")[0].GetProperty("vietQrUrl").GetString()!);

        // 3. POST /api/v1/webhooks/bank-credit-auto-clear
        var whResp = await http.PostAsJsonAsync("/api/v1/webhooks/bank-credit-auto-clear", new
        {
            eventId = "VQR-HTTP-E2E-001",
            bankCode = "VCB",
            refNo = "VCB-HTTP-001",
            amount = 17_600_000m,
            description = "TT VIETQR HD-SP-2026-002 KH-SHOPEE"
        });
        Assert.Equal(HttpStatusCode.OK, whResp.StatusCode);
        var whJson = await whResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(whJson.GetProperty("matched").GetBoolean());
        Assert.Equal("HD-SP-2026-002", whJson.GetProperty("invoiceNo").GetString());
        Assert.Equal("Paid", whJson.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(whJson.GetProperty("entryNo").GetString()));
    }

    private sealed class MiniAccTestHost : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dbPath;
        public Uri BaseAddress { get; }

        private MiniAccTestHost(Process process, string dbPath, Uri baseAddress)
        {
            _process = process;
            _dbPath = dbPath;
            BaseAddress = baseAddress;
        }

        public static async Task<MiniAccTestHost> StartAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var dbPath = Path.Combine(Path.GetTempPath(), $"miniacc_e2e_{Guid.NewGuid():N}.db");
            var apiDll = typeof(AppDbContext).Assembly.Location;
            var apiDir = Path.GetDirectoryName(apiDll)!;

            var psi = new ProcessStartInfo("dotnet", $"\"{apiDll}\"")
            {
                WorkingDirectory = apiDir,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            psi.Environment["PORT"] = port.ToString();
            psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Development"; // khóa mẫu chỉ dùng được ở Development
            psi.Environment["CONNECTION_STRING"] = $"Data Source={dbPath}";
            psi.Environment["REDIS_URL"] = "";
            psi.Environment["SSO_AUTHORITY"] = "https://minisso-pw2f.onrender.com";

            var errBuf = new System.Text.StringBuilder();
            var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start MiniAccounting host");
            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, e) => { if (e.Data != null) errBuf.AppendLine(e.Data); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var baseUri = new Uri($"http://127.0.0.1:{port}");
            var host = new MiniAccTestHost(proc, dbPath, baseUri);

            using var probe = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(2) };
            for (var i = 0; i < 60; i++)
            {
                if (proc.HasExited)
                    throw new InvalidOperationException($"MiniAccounting exited ({proc.ExitCode}): {errBuf}");
                try
                {
                    var r = await probe.GetAsync("/healthz");
                    if (r.IsSuccessStatusCode) return host;
                }
                catch { }
                await Task.Delay(250);
            }

            await host.DisposeAsync();
            throw new TimeoutException("Timed out waiting for MiniAccounting /healthz");
        }

        public async ValueTask DisposeAsync()
        {
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch { }
            _process.Dispose();
            await Task.Delay(100);
            foreach (var ext in new[] { "", "-shm", "-wal" })
            {
                try { File.Delete(_dbPath + ext); } catch { }
            }
        }
    }
}
