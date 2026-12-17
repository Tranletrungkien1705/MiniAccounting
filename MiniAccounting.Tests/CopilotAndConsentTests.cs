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

        var latestResp = await http.GetAsync("/api/v1/consent/me?userId=acc-01");
        Assert.Equal(HttpStatusCode.OK, latestResp.StatusCode);
        var latest = await latestResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(latest.GetProperty("hasAcceptedTier1").GetBoolean());
        Assert.True(latest.GetProperty("latestRecord").GetProperty("consentProfileAndLogin").GetBoolean());
    }

    [Fact]
    public async Task AccountingCopilot_ExecutesRealDbTools_ConfirmCard_AndEnforcesRbac()
    {
        await using var host = await AccountingApiHost.StartAsync();
        using var http = new HttpClient { BaseAddress = host.BaseAddress };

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
        var anonDashResp = await http.GetAsync("/api/v1/dashboard");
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

        // RBAC enforcement: Guest role denied with 401/403 + blockedByRbac=true
        using var rbacReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/copilot/chat")
        {
            Content = JsonContent.Create(new { message = "Lập bút toán nháp Nợ TK 642 Có TK 111 số tiền 2 triệu" })
        };
        rbacReq.Headers.Add("X-Copilot-Role", "Guest");
        var rbacResp = await http.SendAsync(rbacReq);
        Assert.True(rbacResp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden,
            $"Expected 401 or 403 for Guest role, got {rbacResp.StatusCode}");
        var rbacJson = await rbacResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(rbacJson.GetProperty("blockedByRbac").GetBoolean());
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
            psi.Environment["CONNECTION_STRING"] = $"Data Source={dbPath}";
            psi.Environment["REDIS_URL"] = "";
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SSO_AUTHORITY")))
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
