using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Xunit;

namespace MiniAccounting.Tests;

public sealed class CopilotAndConsentTests
{
    [Fact]
    public async Task ConsentEndpoints_EnforceTier1Validation_AndPersistToDatabase()
    {
        await using var host = await AccountingApiHost.StartAsync();
        using var http = new HttpClient { BaseAddress = host.BaseAddress };

        var policyResp = await http.GetAsync("/api/v1/consent/policy");
        Assert.Equal(HttpStatusCode.OK, policyResp.StatusCode);
        var policy = await policyResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("2026.1", policy.GetProperty("policyVersion").GetString());

        var rejectResp = await http.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "acc-01",
            email = "ketoantruong@miniaccounting.vn",
            fullName = "Trần Kế Toán",
            role = "ChiefAccountant",
            systemCode = "MiniAccounting",
            consentProfileAndLogin = false,
            consentPreferencesAndAiHistory = true,
            policyVersion = "2026.1"
        });
        Assert.Equal(HttpStatusCode.BadRequest, rejectResp.StatusCode);

        var okResp = await http.PostAsJsonAsync("/api/v1/consent/accept", new
        {
            userId = "acc-01",
            email = "ketoantruong@miniaccounting.vn",
            fullName = "Trần Kế Toán",
            phone = "0909888777",
            role = "ChiefAccountant",
            systemCode = "MiniAccounting",
            consentProfileAndLogin = true,
            consentPreferencesAndAiHistory = true,
            policyVersion = "2026.1"
        });
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);

        // Khách không đọc được bản ghi của người khác; chính chủ đọc lại được: xem VinaConsentAccessTests.
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/v1/consent/me?userId=acc-01")).StatusCode);
    }

    [Fact]
    public async Task AccountingCopilot_ExecutesRealDbTools_ConfirmCard_AndEnforcesRbac()
    {
        using var sso = new TestSso();
        await using var host = await AccountingApiHost.StartAsync(sso.BaseUrl);
        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Authorization = new("Bearer", sso.Token("ketoan", "ChiefAccountant"));

        var metaResp = await http.GetAsync("/api/v1/copilot/meta");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);
        var meta = await metaResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("AccountingCopilot", meta.GetProperty("persona").GetProperty("botName").GetString());
        Assert.True(meta.GetProperty("allowedTools").GetArrayLength() >= 4);

        // Read 1: check_account_balance
        var balResp = await http.PostAsJsonAsync("/api/v1/copilot/chat", new
        {
            message = "Kiểm tra số dư tài khoản 111 112 131 331 511"
        });
        Assert.Equal(HttpStatusCode.OK, balResp.StatusCode);
        var balJson = await balResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("check_account_balance", balJson.GetProperty("toolExecuted").GetString());
        Assert.True(balJson.GetProperty("table").GetProperty("rows").GetArrayLength() >= 5);

        // Read 2: get_financial_kpi_summary
        var kpiResp = await http.PostAsJsonAsync("/api/v1/copilot/chat", new
        {
            message = "Tổng hợp KPI tài chính B02-DN và thuế GTGT"
        });
        Assert.Equal(HttpStatusCode.OK, kpiResp.StatusCode);
        var kpiJson = await kpiResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("get_financial_kpi_summary", kpiJson.GetProperty("toolExecuted").GetString());

        // Read 3: check_period_close_status
        var periodResp = await http.PostAsJsonAsync("/api/v1/copilot/chat", new
        {
            message = "Kiểm tra checklist khóa sổ kỳ kế toán 9 bước"
        });
        Assert.Equal(HttpStatusCode.OK, periodResp.StatusCode);
        var periodJson = await periodResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("check_period_close_status", periodJson.GetProperty("toolExecuted").GetString());
        Assert.Equal(9, periodJson.GetProperty("table").GetProperty("rows").GetArrayLength());

        // Anonymous business API MUST be blocked with 401
        using var anon = new HttpClient { BaseAddress = host.BaseAddress };
        var anonDashResp = await anon.GetAsync("/api/v1/dashboard");
        Assert.Equal(HttpStatusCode.Unauthorized, anonDashResp.StatusCode);

        using var authHttp = new HttpClient { BaseAddress = host.BaseAddress };
        authHttp.DefaultRequestHeaders.Add("X-Api-Key", MiniAccounting.Data.TenantContext.DefaultApiKey);

        var beforeDash = await authHttp.GetFromJsonAsync<JsonElement>("/api/v1/dashboard");
        var entriesBefore = beforeDash.GetProperty("entries").GetInt32();

        // Mutation: create_journal_entry_draft -> MUST pause for Confirm Card
        var draftResp = await http.PostAsJsonAsync("/api/v1/copilot/chat", new
        {
            message = "Lập bút toán nháp Nợ TK 642 Có TK 111 số tiền 3 triệu"
        });
        Assert.Equal(HttpStatusCode.OK, draftResp.StatusCode);
        var draftJson = await draftResp.Content.ReadFromJsonAsync<JsonElement>();
        var pendingAction = draftJson.GetProperty("pendingAction");
        Assert.Equal("create_journal_entry_draft", pendingAction.GetProperty("toolName").GetString());
        Assert.Equal("Pending", pendingAction.GetProperty("status").GetString());
        var actionId = pendingAction.GetProperty("actionId").GetString()!;

        var confirmResp = await http.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
        Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
        var confirmJson = await confirmResp.Content.ReadFromJsonAsync<JsonElement>();
        var entryNo = confirmJson.GetProperty("entityCode").GetString();
        Assert.False(string.IsNullOrWhiteSpace(entryNo));

        var afterDash = await authHttp.GetFromJsonAsync<JsonElement>("/api/v1/dashboard");
        Assert.Equal(entriesBefore + 1, afterDash.GetProperty("entries").GetInt32());

        // Tên người làm do trình duyệt gửi không thay được tài khoản thật trong nhật ký.
        var logged = await http.PostAsJsonAsync("/api/v1/entries/draft", new
        {
            date = DateTime.Today, description = "Nháp kiểm nhật ký", createdBy = "director",
            lines = new object[] { new { accountCode = "642", debit = 1000m, credit = 0m }, new { accountCode = "111", debit = 0m, credit = 1000m } }
        });
        Assert.Equal(HttpStatusCode.OK, logged.StatusCode);
        var loggedId = (await logged.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var loggedDetail = await http.GetFromJsonAsync<JsonElement>($"/api/v1/entries/{loggedId}");
        Assert.Contains("ketoan@x.vn", loggedDetail.GetProperty("audits")[0].GetProperty("actor").GetString());

        // Khách hỏi số liệu hay ra lệnh ghi đều bị từ chối trên mọi đường của trợ lý, kể cả khi tự khai vai trong header.
        using var guest = new HttpClient { BaseAddress = host.BaseAddress };
        foreach (var asked in new string?[] { null, "Guest", "Admin,ChiefAccountant" })
        {
            guest.DefaultRequestHeaders.Remove("X-Copilot-Role");
            if (asked is not null) guest.DefaultRequestHeaders.Add("X-Copilot-Role", asked);
            foreach (var message in new[] { "Kiểm tra số dư tài khoản 111 112 131 331 511", "Lập bút toán nháp Nợ TK 642 Có TK 111 số tiền 2 triệu" })
            {
                var denied = await guest.PostAsJsonAsync("/api/v1/copilot/chat", new { message, role = "Admin" });
                Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
                var body = await denied.Content.ReadFromJsonAsync<JsonElement>();
                Assert.True(body.GetProperty("blockedByRbac").GetBoolean());
                Assert.False(body.TryGetProperty("table", out var table) && table.ValueKind == JsonValueKind.Object);
            }
            foreach (var path in new[] { "history", "audit", "apis" })
                Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync("/api/v1/copilot/" + path)).StatusCode);
            foreach (var path in new[] { "confirm/", "cancel/" })
                Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsync("/api/v1/copilot/" + path + actionId, null)).StatusCode);
            var guestMeta = await guest.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
            Assert.Equal(0, guestMeta.GetProperty("allowedTools").GetArrayLength());
        }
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

        public static async Task<AccountingApiHost> StartAsync(string? sso = null)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var dbPath = Path.Combine(Path.GetTempPath(), $"miniacc_copilot_test_{Guid.NewGuid():N}.db");
            var apiDll = typeof(MiniAccounting.Data.AppDbContext).Assembly.Location;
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
            if (sso is not null) psi.Environment["SSO_AUTHORITY"] = sso;
            else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSO_AUTHORITY")))
                psi.Environment["SSO_AUTHORITY"] = "https://minisso-pw2f.onrender.com";

            var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start MiniAccounting host");
            var errBuf = new System.Text.StringBuilder();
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
            foreach (var ext in new[] { "", "-shm", "-wal" })
            {
                try { File.Delete(_dbPath + ext); } catch { }
            }
        }
    }
}
