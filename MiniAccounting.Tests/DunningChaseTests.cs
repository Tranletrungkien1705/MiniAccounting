using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using MiniAccounting.Data;
using Xunit;

namespace MiniAccounting.Tests;

public sealed class DunningChaseTests
{
    [Fact]
    public async Task KhoaMau_ConTrongDb_BiTuChoiNgoaiDevelopment()
    {
        await using var host = await DunningApiHost.StartAsync("Production");
        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/api/v1/dunning-chase")).StatusCode);
    }

    [Fact]
    public async Task DunningChase_MultiStageEscalation_And_VietQr_WorksEndToEnd()
    {
        await using var host = await DunningApiHost.StartAsync();
        using var anonHttp = new HttpClient { BaseAddress = host.BaseAddress };

        // 1. Anonymous MUST be blocked with 401
        var anonResp = await anonHttp.GetAsync("/api/v1/dunning-chase");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);

        // 2. GET /api/v1/dunning-chase -> seeded >= 10 overdue AR/AP accounts across all 4 aging buckets & 4 stages
        var listResp = await http.GetAsync("/api/v1/dunning-chase");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var listJson = await listResp.Content.ReadFromJsonAsync<JsonElement>();
        var items = listJson.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 10, $"Expected >= 10 seeded overdue accounts, got {items.GetArrayLength()}");

        var buckets = new HashSet<string>();
        var stages = new HashSet<string>();
        foreach (var el in items.EnumerateArray())
        {
            buckets.Add(el.GetProperty("agingBucket").GetString()!);
            stages.Add(el.GetProperty("escalationStage").GetString()!);
        }
        Assert.Contains("Quá hạn 1–7 ngày", buckets);
        Assert.Contains("8–15 ngày", buckets);
        Assert.Contains("16–30 ngày", buckets);
        Assert.Contains(">30 ngày", buckets);
        Assert.Contains("Nhắc nhẹ trước hạn", stages);
        Assert.Contains("Nhắc lần 1 + VietQR", stages);
        Assert.Contains("Cảnh báo quá hạn lần 2", stages);
        Assert.Contains("Chuyển thu hồi công nợ", stages);

        // 3. POST /api/v1/dunning-chase -> create new overdue schedule
        var createResp = await http.PostAsJsonAsync("/api/v1/dunning-chase", new
        {
            accountType = "AR",
            accountCode = "131",
            partnerCode = "KH-TEST99",
            partnerName = "Công ty TNHH Kiểm thử Công nợ Việt",
            taxCode = "0108887776",
            contactEmail = "ap@testviet.vn",
            contactPhone = "0909123123",
            invoiceNo = "HD-TEST-9901",
            remainingAmount = 35_000_000m,
            daysOverdue = 5,
            escalationStage = "Nhắc nhẹ trước hạn",
            channel = "Email Brevo + Zalo ZNS"
        });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await createResp.Content.ReadFromJsonAsync<JsonElement>();
        var createdId = created.GetProperty("id").GetString()!;
        Assert.Equal("Quá hạn 1–7 ngày", created.GetProperty("agingBucket").GetString());
        Assert.Equal(1, created.GetProperty("stageLevel").GetInt32());
        Assert.StartsWith("https://img.vietqr.io/image/", created.GetProperty("vietQrUrl").GetString()!);

        // 4. POST /api/v1/dunning-chase/{id}/send-reminder -> VietQR + Brevo/ZNS log + escalate stage 1 -> 2
        var remResp = await http.PostAsJsonAsync($"/api/v1/dunning-chase/{createdId}/send-reminder", new
        {
            channel = "Email Brevo + Zalo ZNS",
            actor = "Kế toán trưởng"
        });
        Assert.Equal(HttpStatusCode.OK, remResp.StatusCode);
        var remJson = await remResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("https://img.vietqr.io/image/", remJson.GetProperty("vietQrUrl").GetString()!);
        Assert.Equal(2, remJson.GetProperty("schedule").GetProperty("stageLevel").GetInt32());
        Assert.Equal("Nhắc lần 1 + VietQR", remJson.GetProperty("schedule").GetProperty("escalationStage").GetString());
        Assert.Equal(1, remJson.GetProperty("schedule").GetProperty("reminderCount").GetInt32());
        Assert.Equal("Nhắc lần 1 + VietQR", remJson.GetProperty("historyEntry").GetProperty("stageTo").GetString());

        // 5. POST /api/v1/dunning-chase/batch-chase -> batch trigger across multiple accounts
        var firstSeedId = items[0].GetProperty("id").GetString()!;
        var batchResp = await http.PostAsJsonAsync("/api/v1/dunning-chase/batch-chase", new
        {
            ids = new[] { createdId, firstSeedId },
            channel = "Zalo ZNS"
        });
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
        var batchJson = await batchResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, batchJson.GetProperty("processedCount").GetInt32());
        Assert.Equal(0, batchJson.GetProperty("failedCount").GetInt32());
    }

    private sealed class DunningApiHost : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dbPath;
        public Uri BaseAddress { get; }

        private DunningApiHost(Process process, string dbPath, Uri baseAddress)
        {
            _process = process;
            _dbPath = dbPath;
            BaseAddress = baseAddress;
        }

        public static async Task<DunningApiHost> StartAsync(string environment = "Development")
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var dbPath = Path.Combine(Path.GetTempPath(), $"miniacc_dunning_test_{Guid.NewGuid():N}.db");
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
            psi.Environment["ASPNETCORE_ENVIRONMENT"] = environment; // khóa mẫu chỉ dùng được ở Development
            psi.Environment["DEFAULT_ORG_API_KEY"] = TenantContext.DefaultApiKey;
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
            var host = new DunningApiHost(proc, dbPath, baseUri);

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
            await Task.Delay(100);
            foreach (var ext in new[] { "", "-shm", "-wal" })
            {
                try { File.Delete(_dbPath + ext); } catch { }
            }
        }
    }
}
