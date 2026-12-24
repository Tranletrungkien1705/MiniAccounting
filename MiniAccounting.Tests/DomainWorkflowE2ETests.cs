using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using MiniAccounting.Data;
using Xunit;

namespace MiniAccounting.Tests;

public sealed class DomainWorkflowE2ETests
{
    [Theory]
    [InlineData("https://miniaccounting-ezw7.onrender.com", true)]
    [InlineData("https://trang-la.onrender.com", false)]
    public async Task Cors_with_cookie_accepts_only_the_app_itself(string origin, bool ok)
    {
        await using var host = await AccountingApiHost.StartAsync();
        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        using var req = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        req.Headers.Add("Origin", origin);
        using var res = await http.SendAsync(req);
        Assert.Equal(ok, res.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task AccountingWorkflow_DraftToGlPosting_TrialBalance_PeriodClose_And_Exports_E2E()
    {
        await using var host = await AccountingApiHost.StartAsync();

        // 1. Health & Anonymous 401 enforcement
        using var anon = new HttpClient { BaseAddress = host.BaseAddress };
        var health = await anon.GetAsync("/healthz");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/entries")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/trial-balance")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/closing", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/export/ledger.xlsx")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/export/reports.pdf")).StatusCode);

        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);

        // 2. Create a clean Open Fiscal Period (2027-01) for end-to-end posting & close
        var createPeriodResp = await http.PostAsJsonAsync("/api/v1/fiscal-periods", new
        {
            periodCode = "2027-01",
            periodName = "Kỳ kế toán Tháng 01/2027 (E2E)",
            fiscalYear = 2027,
            periodType = "Month",
            startDate = "2027-01-01",
            endDate = "2027-01-31"
        });
        Assert.Equal(HttpStatusCode.OK, createPeriodResp.StatusCode);
        var periodJson = await createPeriodResp.Content.ReadFromJsonAsync<JsonElement>();
        int periodId = periodJson.GetProperty("id").GetInt32();
        Assert.Equal("Open", periodJson.GetProperty("status").GetString());

        // 3. Create Draft Journal Entry -> Submit -> Maker cannot self-approve -> Chief Accountant approves (GL Posted)
        var draftResp = await http.PostAsJsonAsync("/api/v1/entries/draft", new
        {
            date = "2027-01-15",
            description = "Doanh thu dịch vụ E2E tháng 01/2027",
            refNo = "E2E-INV-202701",
            entryType = "Standard",
            createdBy = "maker_e2e",
            submitForApproval = false,
            lines = new object[]
            {
                new { accountCode = "112", debit = 11_000_000m, credit = 0m, note = "Thu tiền chuyển khoản E2E" },
                new { accountCode = "511", debit = 0m, credit = 10_000_000m, note = "Doanh thu cung cấp dịch vụ" },
                new { accountCode = "3331", debit = 0m, credit = 1_000_000m, note = "Thuế GTGT đầu ra 10%" }
            }
        });
        Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
        var draftJson = await draftResp.Content.ReadFromJsonAsync<JsonElement>();
        int entryId = draftJson.GetProperty("id").GetInt32();
        Assert.Equal("Draft", draftJson.GetProperty("status").GetString());

        var submitResp = await http.PostAsJsonAsync($"/api/v1/entries/{entryId}/submit", new { actor = "maker_e2e" });
        Assert.Equal(HttpStatusCode.OK, submitResp.StatusCode);
        Assert.Equal("PendingApproval", (await submitResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var selfApproveResp = await http.PostAsJsonAsync($"/api/v1/entries/{entryId}/approve", new { actor = "maker_e2e" });
        Assert.Equal(HttpStatusCode.BadRequest, selfApproveResp.StatusCode);

        var approveResp = await http.PostAsJsonAsync($"/api/v1/entries/{entryId}/approve", new { actor = "chief_acc" });
        Assert.Equal(HttpStatusCode.OK, approveResp.StatusCode);
        Assert.Equal("Posted", (await approveResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        // Post an expense entry in the same period so closing 911 settles both revenue & expense
        var expPostResp = await http.PostAsJsonAsync("/api/v1/entries", new
        {
            date = "2027-01-20",
            description = "Chi phí quản lý E2E tháng 01/2027",
            refNo = "E2E-EXP-202701",
            entryType = "Standard",
            createdBy = "chief_acc",
            saveAsDraft = false,
            lines = new object[]
            {
                new { accountCode = "642", debit = 3_000_000m, credit = 0m, note = "Chi phí văn phòng" },
                new { accountCode = "112", debit = 0m, credit = 3_000_000m, note = "Chi chuyển khoản" }
            }
        });
        Assert.Equal(HttpStatusCode.OK, expPostResp.StatusCode);

        // 4. Verify Journal Entry Detail & Trial Balance (balanced debits == credits)
        var detailResp = await http.GetAsync($"/api/v1/entries/{entryId}");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detailJson = await detailResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Posted", detailJson.GetProperty("status").GetString());
        Assert.True(detailJson.GetProperty("isBalanced").GetBoolean());
        Assert.Equal(11_000_000m, detailJson.GetProperty("totalDebit").GetDecimal());
        Assert.Equal(11_000_000m, detailJson.GetProperty("totalCredit").GetDecimal());

        var tbPeriodResp = await http.GetAsync("/api/v1/trial-balance?from=2027-01-01&to=2027-01-31");
        Assert.Equal(HttpStatusCode.OK, tbPeriodResp.StatusCode);
        var tbRows = (await tbPeriodResp.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
        var tbDebit = tbRows.Sum(r => r.GetProperty("debit").GetDecimal());
        var tbCredit = tbRows.Sum(r => r.GetProperty("credit").GetDecimal());
        Assert.Equal(14_000_000m, tbDebit);
        Assert.Equal(14_000_000m, tbCredit);
        Assert.Contains(tbRows, r => r.GetProperty("code").GetString() == "511" && r.GetProperty("credit").GetDecimal() == 10_000_000m);
        Assert.Contains(tbRows, r => r.GetProperty("code").GetString() == "642" && r.GetProperty("debit").GetDecimal() == 3_000_000m);

        // 5. Period Close Workflow: Depreciation -> FX Revaluation (413) -> Closing (911->421) -> SoftLock -> HardLock -> Block Post
        var depResp = await http.PostAsJsonAsync("/api/v1/depreciation-runs/execute", new { periodCode = "2027-01", actor = "chief_acc" });
        Assert.Equal(HttpStatusCode.OK, depResp.StatusCode);

        // Adjust closing rate on a foreign currency so FX 413 produces a non-zero revaluation entry
        var currPaged = await http.GetFromJsonAsync<JsonElement>("/api/v1/currencies?page=1&pageSize=20");
        var usd = currPaged.GetProperty("items").EnumerateArray().FirstOrDefault(c => c.GetProperty("currencyCode").GetString() == "USD");
        if (usd.ValueKind == JsonValueKind.Object)
        {
            int usdId = usd.GetProperty("id").GetInt32();
            decimal curClose = usd.GetProperty("closingRate").GetDecimal();
            var updCurr = await http.PutAsJsonAsync($"/api/v1/currencies/{usdId}", new
            {
                id = usdId,
                currencyCode = "USD",
                currencyName = usd.GetProperty("currencyName").GetString(),
                buyRate = usd.GetProperty("buyRate").GetDecimal(),
                sellRate = usd.GetProperty("sellRate").GetDecimal(),
                bookRate = usd.GetProperty("bookRate").GetDecimal(),
                closingRate = curClose + 150m,
                source = "VCB"
            });
            Assert.Equal(HttpStatusCode.OK, updCurr.StatusCode);
        }
        var fxResp = await http.PostAsJsonAsync("/api/v1/fx/revaluate", new { periodCode = "2027-01", actor = "chief_acc" });
        Assert.Equal(HttpStatusCode.OK, fxResp.StatusCode);

        var closingResp = await http.PostAsJsonAsync($"/api/v1/closing?fiscalPeriodId={periodId}", new { });
        Assert.Equal(HttpStatusCode.OK, closingResp.StatusCode);

        var checklist = await http.GetFromJsonAsync<JsonElement>($"/api/v1/fiscal-periods/{periodId}/checklist");
        Assert.Equal(checklist.GetProperty("totalCount").GetInt32(), checklist.GetProperty("passedCount").GetInt32());

        var softLockResp = await http.PostAsJsonAsync($"/api/v1/fiscal-periods/{periodId}/soft-lock", new { actor = "chief_acc" });
        Assert.Equal(HttpStatusCode.OK, softLockResp.StatusCode);
        Assert.Equal("SoftLocked", (await softLockResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        var hardLockResp = await http.PostAsJsonAsync($"/api/v1/fiscal-periods/{periodId}/hard-lock", new { actor = "chief_acc" });
        Assert.Equal(HttpStatusCode.OK, hardLockResp.StatusCode);
        Assert.Equal("HardLocked", (await hardLockResp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());

        // Posting into HardLocked period must be rejected
        var blockedPost = await http.PostAsJsonAsync("/api/v1/entries", new
        {
            date = "2027-01-25",
            description = "Bút toán cố tình ghi vào kỳ đã khóa cứng",
            createdBy = "chief_acc",
            lines = new object[]
            {
                new { accountCode = "111", debit = 500_000m, credit = 0m },
                new { accountCode = "511", debit = 0m, credit = 500_000m }
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, blockedPost.StatusCode);

        // 6. Export Excel (PK) & PDF (%PDF-) verification
        var xlsxResp = await http.GetAsync("/api/v1/export/ledger.xlsx?from=2027-01-01&to=2027-01-31");
        Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", xlsxResp.Content.Headers.ContentType?.MediaType);
        var xlsxBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
        Assert.True(xlsxBytes.Length > 100);
        Assert.Equal((byte)'P', xlsxBytes[0]);
        Assert.Equal((byte)'K', xlsxBytes[1]);
        using (var wb = new XLWorkbook(new MemoryStream(xlsxBytes)))
        {
            Assert.True(wb.Worksheets.Contains("HeThongTaiKhoan"));
            Assert.True(wb.Worksheets.Contains("SoNhatKyChung"));
            Assert.True(wb.Worksheets.Contains("CanDoiPhatSinh"));
        }

        var repPdfResp = await http.GetAsync("/api/v1/export/reports.pdf?from=2027-01-01&to=2027-01-31");
        Assert.Equal(HttpStatusCode.OK, repPdfResp.StatusCode);
        Assert.Equal("application/pdf", repPdfResp.Content.Headers.ContentType?.MediaType);
        var repPdfBytes = await repPdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(repPdfBytes.Length > 100);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(repPdfBytes, 0, 5));

        var voucherPdfResp = await http.GetAsync($"/api/v1/export/entries/{entryId}/voucher.pdf");
        Assert.Equal(HttpStatusCode.OK, voucherPdfResp.StatusCode);
        Assert.Equal("application/pdf", voucherPdfResp.Content.Headers.ContentType?.MediaType);
        var voucherPdfBytes = await voucherPdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(voucherPdfBytes.Length > 100);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(voucherPdfBytes, 0, 5));
    }

    private sealed class AccountingApiHost : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dbPath;
        public Uri BaseAddress { get; }

        private AccountingApiHost(Process process, string dbPath, Uri baseAddress)
        {
            _process = process;
            _dbPath = dbPath;
            BaseAddress = baseAddress;
        }

        public static async Task<AccountingApiHost> StartAsync()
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
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSO_AUTHORITY")))
                psi.Environment["SSO_AUTHORITY"] = "https://minisso-pw2f.onrender.com";

            var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start MiniAccounting host");
            var errBuf = new StringBuilder();
            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (errBuf) errBuf.AppendLine(e.Data); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            var baseUri = new Uri($"http://127.0.0.1:{port}");
            var host = new AccountingApiHost(proc, dbPath, baseUri);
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
                catch (Exception ex)
                {
                    Debug.WriteLine($"Waiting for MiniAccounting /healthz: {ex.Message}");
                }
                await Task.Delay(250);
            }

            await host.DisposeAsync();
            throw new TimeoutException("Timed out waiting for MiniAccounting /healthz");
        }

        public async ValueTask DisposeAsync()
        {
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch (Exception ex) { Debug.WriteLine(ex.Message); }
            _process.Dispose();
            await Task.Delay(100);
            foreach (var ext in new[] { "", "-shm", "-wal" })
            {
                try { File.Delete(_dbPath + ext); } catch (Exception ex) { Debug.WriteLine(ex.Message); }
            }
        }
    }
}
