using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

public class DunningAndRecurringTests
{
    private static async Task<(AppDbContext db, IAccountingService acc, IDunningAutomationService dun, IRecurringBillingService rec, SqliteConnection conn)> NewHarness()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var opt = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options;
        var db = new AppDbContext(opt, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        await Seeder.SeedAsync(db);
        var acc = new AccountingService(db);
        var dun = new DunningAutomationService(db);
        var rec = new RecurringBillingService(db, acc);
        return (db, acc, dun, rec, conn);
    }

    [Fact]
    public async Task RunNow_on_a_schedule_already_billed_elsewhere_creates_nothing()
    {
        var (db, _, _, rec, conn) = await NewHarness();
        using var _conn = conn;
        var id = await db.RecurringSchedules.Where(s => s.Status == "Active").Select(s => s.Id).FirstAsync();
        await using var late = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options, new TenantContext { OrgId = TenantContext.DefaultOrgId });
        await late.RecurringSchedules.FirstAsync(s => s.Id == id); // đọc trước khi nơi khác phát hành
        Assert.False((await rec.GenerateRecurringRunAsync(id, "Manual", "a")).Skipped);
        var before = (await db.ArApInvoices.CountAsync(), await db.JournalEntries.CountAsync());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new RecurringBillingService(late, new AccountingService(late)).GenerateRecurringRunAsync(id, "Manual", "b"));
        Assert.Equal("Lịch này vừa được phát hành, hãy tải lại.", ex.Message);
        Assert.Equal(before, (await db.ArApInvoices.CountAsync(), await db.JournalEntries.CountAsync()));
    }

    [Fact]
    public void LateFeeCalculator_AppliesGracePeriod_DailyRate_And_MaxCap()
    {
        var zeroInGrace = LateFeeCalculator.Calculate(100_000_000m, daysOverdue: 3, gracePeriodDays: 3, dailyRatePct: 0.05m, maxCapPct: 10m);
        Assert.Equal(0, zeroInGrace.BillableDays);
        Assert.Equal(0m, zeroInGrace.FinalLateFee);

        var normal = LateFeeCalculator.Calculate(100_000_000m, daysOverdue: 13, gracePeriodDays: 3, dailyRatePct: 0.05m, maxCapPct: 10m);
        Assert.Equal(10, normal.BillableDays);
        Assert.Equal(500_000m, normal.FinalLateFee); // 100M * 0.05% * 10 = 500,000

        var capped = LateFeeCalculator.Calculate(100_000_000m, daysOverdue: 500, gracePeriodDays: 3, dailyRatePct: 0.05m, maxCapPct: 10m);
        Assert.Equal(10_000_000m, capped.CapAmount);
        Assert.Equal(10_000_000m, capped.FinalLateFee);
    }

    [Fact]
    public async Task DunningAutomation_Cadence_Pause_Preview_And_Execute_WorksEndToEnd()
    {
        var (db, _, dun, _, conn) = await NewHarness();
        using (conn)
        {
            var initial = await dun.GetSchedulesAsync(null, null, null);
            Assert.True(initial.Policies.Count >= 2);
            Assert.Equal(4, initial.ActivePolicy.Stages.Count);
            Assert.Contains(initial.ActivePolicy.Stages, s => s.OffsetDays == -3);
            Assert.Contains(initial.ActivePolicy.Stages, s => s.OffsetDays == 3);
            Assert.Contains(initial.ActivePolicy.Stages, s => s.OffsetDays == 10);
            Assert.Contains(initial.ActivePolicy.Stages, s => s.OffsetDays == 30);

            var invTd = await db.ArApInvoices.AsNoTracking().FirstAsync(i => i.InvoiceNo == "HD-TD-2026-099");

            // Pause dunning for HD-TD-2026-099
            var paused = await dun.PauseInvoiceDunningAsync(invTd.Id, new PauseDunningRequest(true, DateTime.Today.AddDays(7), "Khách xin gia hạn 7 ngày"), "chief_acc");
            Assert.NotNull(paused);
            Assert.True(paused!.IsDunningPaused);

            // Preview must skip paused invoice
            var preview = await dun.PreviewRunAsync(new DunningRunRequest());
            var tdPreview = preview.Items.First(i => i.InvoiceId == invTd.Id);
            Assert.True(tdPreview.IsPaused);
            Assert.Equal("SkippedPaused", tdPreview.ActionStatus);

            // Execute while paused -> SkippedPaused logged
            var execWhilePaused = await dun.ExecuteRunAsync(new DunningRunRequest(InvoiceIds: [invTd.Id]), "chief_acc");
            Assert.Equal(0, execWhilePaused.SentCount);
            Assert.Equal(1, execWhilePaused.SkippedPausedCount);
            Assert.Equal("SkippedPaused", execWhilePaused.Logs.Single().Status);

            // Resume dunning & execute -> Sent with LateFee + VietQR
            var resumed = await dun.PauseInvoiceDunningAsync(invTd.Id, new PauseDunningRequest(false), "chief_acc");
            Assert.False(resumed!.IsDunningPaused);

            var execResumed = await dun.ExecuteRunAsync(new DunningRunRequest(InvoiceIds: [invTd.Id], ApplyLateFeeToInvoice: true), "chief_acc");
            Assert.Equal(1, execResumed.SentCount);
            var sentLog = execResumed.Logs.Single();
            Assert.Equal("Sent", sentLog.Status);
            Assert.True(sentLog.LateFeeAmount > 0m);
            Assert.StartsWith("https://img.vietqr.io/image/", sentLog.VietQrUrl);

            var logs = await dun.GetLogsAsync(invTd.Id, null, null, null, null);
            Assert.True(logs.Total >= 2);
        }
    }

    [Fact]
    public async Task RecurringBilling_MrrArr_RunNow_Idempotency_And_6MonthForecast_Work()
    {
        var (db, acc, _, rec, conn) = await NewHarness();
        using (conn)
        {
            var ov = await rec.GetSchedulesAsync(null, null, null);
            Assert.True(ov.Items.Count >= 4);
            Assert.True(ov.Plans.Count >= 4);
            Assert.True(ov.Summary.Mrr > 0m);
            Assert.Equal(ov.Summary.Mrr * 12m, ov.Summary.Arr);

            var partner = await db.Partners.AsNoTracking().FirstAsync(p => p.PartnerCode == "KH-TIKTOK");
            var created = await rec.UpsertScheduleAsync(null, new RecurringScheduleUpsertReq(
                ScheduleName: "Thuê bao API Tự động Hóa đơn",
                PartnerId: partner.Id,
                Frequency: "Monthly",
                IntervalCount: 1,
                DayOfMonth: 10,
                Subtotal: 10_000_000m,
                VatRate: 10m,
                AutoIssue: true,
                StartDate: DateTime.Today,
                NextRunDate: DateTime.Today), "chief_acc");

            Assert.Equal(11_000_000m, created.TotalAmount);
            Assert.Equal(10_000_000m, created.NormalizedMrr);

            // Pause & resume
            var paused = await rec.PauseScheduleAsync(created.Id, "Chờ ký phụ lục", "chief_acc");
            Assert.Equal("Paused", paused!.Status);
            var resumed = await rec.ResumeScheduleAsync(created.Id, DateTime.Today, "chief_acc");
            Assert.Equal("Active", resumed!.Status);

            // Run Now -> creates & issues ArApInvoice + GL entry
            var run = await rec.GenerateRecurringRunAsync(created.Id, "Manual", "chief_acc");
            Assert.False(run.Skipped);
            Assert.NotNull(run.Invoice);
            Assert.Equal("Issued", run.Invoice!.Status);
            Assert.NotNull(run.Invoice.JournalEntryId);

            var je = await acc.GetEntryAsync(run.Invoice.JournalEntryId!.Value);
            Assert.NotNull(je);
            Assert.True(je!.IsBalanced);
            Assert.Contains(je.Lines, l => l.AccountCode == "131" && l.Debit == 11_000_000m);
            Assert.Contains(je.Lines, l => l.AccountCode == "511" && l.Credit == 10_000_000m);
            Assert.Contains(je.Lines, l => l.AccountCode == "33311" && l.Credit == 1_000_000m);

            // AutoWorker idempotency for a due schedule
            var dueSch = await rec.UpsertScheduleAsync(null, new RecurringScheduleUpsertReq(
                ScheduleName: "Lịch AutoWorker Test",
                PartnerId: partner.Id,
                Frequency: "Monthly",
                DayOfMonth: 5,
                Subtotal: 5_000_000m,
                VatRate: 10m,
                AutoIssue: true,
                StartDate: DateTime.Today,
                NextRunDate: DateTime.Today), "chief_acc");

            var processed1 = await rec.ProcessDueSchedulesAsync("AutoRenewalWorker");
            Assert.True(processed1 >= 1);
            var afterWorker = await db.RecurringSchedules.AsNoTracking().FirstAsync(s => s.Id == dueSch.Id);
            Assert.True(afterWorker.NextRunDate > DateTime.Today);

            // 6-month forecast
            var forecast = await rec.GetForecastAsync(6);
            Assert.Equal(6, forecast.Buckets.Count);
            Assert.True(forecast.TotalProjectedTotal > 0m);
        }
    }

    [Fact]
    public async Task HttpEndpoints_DunningAndRecurring_EnforceAuth_And_WorkEndToEnd()
    {
        await using var host = await FinanceApiHost.StartAsync();
        using var anon = new HttpClient { BaseAddress = host.BaseAddress };

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/dunning/schedules")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/recurring-schedules")).StatusCode);

        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);

        // 1. Dunning endpoints
        var dunSchedResp = await http.GetAsync("/api/v1/dunning/schedules");
        Assert.Equal(HttpStatusCode.OK, dunSchedResp.StatusCode);
        var dunJson = await dunSchedResp.Content.ReadFromJsonAsync<JsonElement>();
        var firstInvId = dunJson.GetProperty("invoices")[0].GetProperty("invoiceId").GetInt32();

        var previewResp = await http.PostAsJsonAsync("/api/v1/dunning/run-preview", new { });
        Assert.Equal(HttpStatusCode.OK, previewResp.StatusCode);

        var pauseResp = await http.PostAsJsonAsync($"/api/v1/invoices/{firstInvId}/dunning/pause", new { paused = true, reason = "E2E test pause" });
        Assert.Equal(HttpStatusCode.OK, pauseResp.StatusCode);
        var pauseJson = await pauseResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(pauseJson.GetProperty("isDunningPaused").GetBoolean());

        var resumeDunResp = await http.PostAsJsonAsync($"/api/v1/invoices/{firstInvId}/dunning/pause", new { paused = false });
        Assert.Equal(HttpStatusCode.OK, resumeDunResp.StatusCode);

        var execResp = await http.PostAsJsonAsync("/api/v1/dunning/execute", new { invoiceIds = new[] { firstInvId } });
        Assert.Equal(HttpStatusCode.OK, execResp.StatusCode);
        var execJson = await execResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, execJson.GetProperty("sentCount").GetInt32());

        var logsResp = await http.GetAsync("/api/v1/dunning/logs");
        Assert.Equal(HttpStatusCode.OK, logsResp.StatusCode);
        var logsJson = await logsResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(logsJson.GetProperty("total").GetInt32() >= 1);

        // 2. Recurring Billing endpoints
        var recListResp = await http.GetAsync("/api/v1/recurring-schedules");
        Assert.Equal(HttpStatusCode.OK, recListResp.StatusCode);
        var recJson = await recListResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(recJson.GetProperty("summary").GetProperty("mrr").GetDecimal() > 0m);
        var firstRecId = recJson.GetProperty("items")[0].GetProperty("id").GetInt32();
        var partnerId = recJson.GetProperty("items")[0].GetProperty("partnerId").GetInt32();

        var createRecResp = await http.PostAsJsonAsync("/api/v1/recurring-schedules", new
        {
            scheduleName = "E2E HTTP Recurring Contract",
            partnerId,
            frequency = "Monthly",
            intervalCount = 1,
            dayOfMonth = 15,
            subtotal = 8_000_000m,
            vatRate = 10m,
            autoIssue = true
        });
        Assert.Equal(HttpStatusCode.Created, createRecResp.StatusCode);
        var createdRec = await createRecResp.Content.ReadFromJsonAsync<JsonElement>();
        var createdRecId = createdRec.GetProperty("id").GetInt32();

        var updRecResp = await http.PutAsJsonAsync("/api/v1/recurring-schedules", new
        {
            id = createdRecId,
            scheduleName = "E2E HTTP Recurring Contract Updated",
            partnerId,
            frequency = "Quarterly",
            intervalCount = 1,
            dayOfMonth = 15,
            subtotal = 9_000_000m,
            vatRate = 10m,
            autoIssue = true
        });
        Assert.Equal(HttpStatusCode.OK, updRecResp.StatusCode);

        var pauseRecResp = await http.PostAsJsonAsync($"/api/v1/recurring-schedules/{createdRecId}/pause", new { reason = "E2E pause" });
        Assert.Equal(HttpStatusCode.OK, pauseRecResp.StatusCode);
        var resumeRecResp = await http.PostAsJsonAsync($"/api/v1/recurring-schedules/{createdRecId}/resume", new { });
        Assert.Equal(HttpStatusCode.OK, resumeRecResp.StatusCode);

        var runNowResp = await http.PostAsJsonAsync($"/api/v1/recurring-schedules/{firstRecId}/run-now", new { });
        Assert.Equal(HttpStatusCode.OK, runNowResp.StatusCode);
        var runNowJson = await runNowResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(runNowJson.GetProperty("skipped").GetBoolean());
        Assert.False(string.IsNullOrWhiteSpace(runNowJson.GetProperty("invoice").GetProperty("invoiceNo").GetString()));

        var fcResp = await http.GetAsync("/api/v1/recurring-schedules/forecast?months=6");
        Assert.Equal(HttpStatusCode.OK, fcResp.StatusCode);
        var fcJson = await fcResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(6, fcJson.GetProperty("buckets").GetArrayLength());
    }

    private sealed class FinanceApiHost : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dbPath;
        public Uri BaseAddress { get; }

        private FinanceApiHost(Process process, string dbPath, Uri baseAddress)
        {
            _process = process;
            _dbPath = dbPath;
            BaseAddress = baseAddress;
        }

        public static async Task<FinanceApiHost> StartAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var dbPath = Path.Combine(Path.GetTempPath(), $"miniacc_fin_biz_{Guid.NewGuid():N}.db");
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
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (errBuf) errBuf.AppendLine(e.Data); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var baseUri = new Uri($"http://127.0.0.1:{port}");
            var host = new FinanceApiHost(proc, dbPath, baseUri);

            using var probe = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(2) };
            for (var i = 0; i < 60; i++)
            {
                if (proc.HasExited)
                {
                    string err;
                    lock (errBuf) err = errBuf.ToString();
                    throw new InvalidOperationException($"MiniAccounting exited ({proc.ExitCode}): {err}");
                }
                try
                {
                    var r = await probe.GetAsync("/healthz");
                    if (r.IsSuccessStatusCode) return host;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    // Host still warming up
                }
                await Task.Delay(250);
            }

            await host.DisposeAsync();
            throw new TimeoutException("Timed out waiting for MiniAccounting /healthz");
        }

        public async ValueTask DisposeAsync()
        {
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
            _process.Dispose();
            await Task.Delay(100);
            foreach (var ext in new[] { "", "-shm", "-wal" })
            {
                try { File.Delete(_dbPath + ext); }
                catch (Exception ex) { Debug.WriteLine(ex.Message); }
            }
        }
    }
}
