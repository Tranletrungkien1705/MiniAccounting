using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiniAccounting.Data;
using Xunit;

namespace MiniAccounting.Tests;

public sealed class Vat01CrossCheckTests
{
    [Fact]
    public async Task Vat01CrossCheck_Reconcile_ExcludeRisk_BatchExclude_And_HtkkXml_WorksEndToEnd()
    {
        await using var host = await VatApiHost.StartAsync();
        using var anonHttp = new HttpClient { BaseAddress = host.BaseAddress };

        // 1. Anonymous requests MUST be blocked with 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonHttp.GetAsync("/api/v1/vat-crosscheck/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonHttp.GetAsync("/api/v1/vat-crosscheck/items")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonHttp.PostAsJsonAsync("/api/v1/vat-crosscheck/reconcile", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonHttp.GetAsync("/api/v1/vat-crosscheck/export-htkk-xml?period=2026-12")).StatusCode);

        using var http = new HttpClient { BaseAddress = host.BaseAddress };
        http.DefaultRequestHeaders.Add("X-Api-Key", TenantContext.DefaultApiKey);

        // 2. GET /summary -> >= 8 watchlist entries covering Active, HighRisk, Stopped, Absconded + KPIs
        var sumResp = await http.GetAsync("/api/v1/vat-crosscheck/summary?period=2026-12");
        Assert.Equal(HttpStatusCode.OK, sumResp.StatusCode);
        var sumJson = await sumResp.Content.ReadFromJsonAsync<JsonElement>();

        var watchlist = sumJson.GetProperty("watchlist");
        Assert.True(watchlist.GetArrayLength() >= 8, $"Expected >= 8 CQT watchlist entries, got {watchlist.GetArrayLength()}");
        var riskStatuses = watchlist.EnumerateArray().Select(x => x.GetProperty("riskStatus").GetString()!).ToHashSet();
        Assert.Contains("Active", riskStatuses);
        Assert.Contains("HighRisk", riskStatuses);
        Assert.Contains("Stopped", riskStatuses);
        Assert.Contains("Absconded", riskStatuses);

        var initialKpi = sumJson.GetProperty("kpi");
        Assert.True(initialKpi.GetProperty("inputLedgerVat").GetDecimal() > 0);
        Assert.True(initialKpi.GetProperty("outputLedgerVat").GetDecimal() > 0);
        Assert.True(initialKpi.GetProperty("totalVarianceVat").GetDecimal() > 0);
        Assert.True(initialKpi.GetProperty("riskyInvoiceCount").GetInt32() >= 4);
        Assert.True(initialKpi.GetProperty("abscondedInvoiceCount").GetInt32() >= 2);
        Assert.True(initialKpi.GetProperty("riskyDeductionVatAtRisk").GetDecimal() > 0);

        var initialCt25 = sumJson.GetProperty("taxLines").GetProperty("ct25").GetInt64();

        // 3. GET /items -> >= 12 input/output VAT reconciliation rows + filter verification
        var itemsResp = await http.GetAsync("/api/v1/vat-crosscheck/items?period=2026-12");
        Assert.Equal(HttpStatusCode.OK, itemsResp.StatusCode);
        var itemsJson = await itemsResp.Content.ReadFromJsonAsync<JsonElement>();
        var items = itemsJson.GetProperty("items");
        Assert.True(items.GetArrayLength() >= 12, $"Expected >= 12 seeded VAT cross-check items, got {items.GetArrayLength()}");

        var directions = items.EnumerateArray().Select(x => x.GetProperty("direction").GetString()!).ToHashSet();
        Assert.Contains("input", directions);
        Assert.Contains("output", directions);

        var riskOnlyResp = await http.GetAsync("/api/v1/vat-crosscheck/items?period=2026-12&direction=input&riskOnly=true");
        Assert.Equal(HttpStatusCode.OK, riskOnlyResp.StatusCode);
        var riskOnlyJson = await riskOnlyResp.Content.ReadFromJsonAsync<JsonElement>();
        var riskyInputs = riskOnlyJson.GetProperty("items").EnumerateArray().ToList();
        Assert.True(riskyInputs.Count >= 3, $"Expected >= 3 risky input invoices, got {riskyInputs.Count}");
        Assert.All(riskyInputs, el =>
        {
            Assert.Equal("input", el.GetProperty("direction").GetString());
            Assert.NotEqual("Active", el.GetProperty("riskStatus").GetString());
        });

        // 4. POST /reconcile -> persisted AccVatReconcileRun with valid 64-char SHA-256 hash
        var recResp = await http.PostAsJsonAsync("/api/v1/vat-crosscheck/reconcile", new
        {
            period = "2026-12",
            actor = "Kế toán trưởng Kiểm thử",
            note = "Chạy đối soát tự động 3 chiều kỳ 2026-12"
        });
        Assert.Equal(HttpStatusCode.OK, recResp.StatusCode);
        var recJson = await recResp.Content.ReadFromJsonAsync<JsonElement>();
        var run = recJson.GetProperty("run");
        var sha = run.GetProperty("sha256Hash").GetString()!;
        Assert.Matches(new Regex("^[0-9a-f]{64}$"), sha);
        Assert.Equal("2026-12", run.GetProperty("period").GetString());
        Assert.True(run.GetProperty("totalInvoices").GetInt32() >= 12);

        // 5. POST /items/{id}/exclude-risk -> exclude 1 Absconded MST invoice & verify before/after audit diff
        var abscondedItem = riskyInputs.First(x => x.GetProperty("riskStatus").GetString() == "Absconded");
        var abscondedId = abscondedItem.GetProperty("id").GetString()!;
        var abscondedVat = (long)Math.Round(abscondedItem.GetProperty("ledgerVatAmount").GetDecimal(), 0, MidpointRounding.AwayFromZero);

        var exResp = await http.PostAsJsonAsync($"/api/v1/vat-crosscheck/items/{abscondedId}/exclude-risk", new
        {
            actor = "Kế toán trưởng",
            reason = "Loại khấu trừ theo TB bỏ địa chỉ kinh doanh của CQT"
        });
        Assert.Equal(HttpStatusCode.OK, exResp.StatusCode);
        var exJson = await exResp.Content.ReadFromJsonAsync<JsonElement>();
        var exItem = exJson.GetProperty("item");
        Assert.True(exItem.GetProperty("excludedFromDeduction").GetBoolean());
        Assert.Equal("ExcludedFromDeduction", exItem.GetProperty("deductionStatus").GetString());

        var auditEntry = exJson.GetProperty("auditEntry");
        Assert.False(auditEntry.GetProperty("before").GetProperty("excludedFromDeduction").GetBoolean());
        Assert.True(auditEntry.GetProperty("after").GetProperty("excludedFromDeduction").GetBoolean());
        Assert.True(exItem.GetProperty("auditHistory").GetArrayLength() >= 2);

        var ct25AfterSingle = exJson.GetProperty("summary").GetProperty("taxLines").GetProperty("ct25").GetInt64();
        Assert.Equal(initialCt25 - abscondedVat, ct25AfterSingle);

        // 6. POST /items/batch-exclude -> atomic batch exclusion of 2 more risky MST invoices
        var batchTargets = riskyInputs
            .Where(x => x.GetProperty("id").GetString() != abscondedId)
            .Take(2)
            .Select(x => x.GetProperty("id").GetString()!)
            .ToArray();
        Assert.Equal(2, batchTargets.Length);

        var batchResp = await http.PostAsJsonAsync("/api/v1/vat-crosscheck/items/batch-exclude", new
        {
            ids = batchTargets,
            period = "2026-12",
            actor = "Kế toán trưởng",
            reason = "Loại khấu trừ hàng loạt MST rủi ro cao"
        });
        Assert.Equal(HttpStatusCode.OK, batchResp.StatusCode);
        var batchJson = await batchResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, batchJson.GetProperty("processedCount").GetInt32());
        Assert.Equal(0, batchJson.GetProperty("failedCount").GetInt32());
        Assert.True(batchJson.GetProperty("excludedVatTotal").GetDecimal() > 0);

        var finalTaxLines = batchJson.GetProperty("summary").GetProperty("taxLines");
        var expectedCt23 = finalTaxLines.GetProperty("ct23").GetInt64();
        var expectedCt24 = finalTaxLines.GetProperty("ct24").GetInt64();
        var expectedCt25 = finalTaxLines.GetProperty("ct25").GetInt64();
        var expectedCt34 = finalTaxLines.GetProperty("ct34").GetInt64();
        var expectedCt35 = finalTaxLines.GetProperty("ct35").GetInt64();
        var expectedCt40 = finalTaxLines.GetProperty("ct40").GetInt64();
        var expectedCt43 = finalTaxLines.GetProperty("ct43").GetInt64();

        Assert.True(expectedCt25 < expectedCt24, "Expected [25] deductible VAT to be strictly lower than [24] total input VAT after risk exclusions");

        // 7. GET /export-htkk-xml?period=2026-12 -> valid UTF-8 <HSoThueDTu> XML with exact tax lines
        var xmlResp = await http.GetAsync("/api/v1/vat-crosscheck/export-htkk-xml?period=2026-12");
        Assert.Equal(HttpStatusCode.OK, xmlResp.StatusCode);
        Assert.Contains("application/xml", xmlResp.Content.Headers.ContentType?.MediaType ?? "", StringComparison.OrdinalIgnoreCase);

        var xmlText = await xmlResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain("idocNet", xmlText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eCore", xmlText, StringComparison.OrdinalIgnoreCase);

        var doc = XDocument.Parse(xmlText);
        Assert.NotNull(doc.Root);
        Assert.Equal("HSoThueDTu", doc.Root!.Name.LocalName);

        static long ReadLine(XDocument d, string localName)
        {
            var el = d.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);
            Assert.NotNull(el);
            return long.Parse(el!.Value.Trim());
        }

        Assert.Equal(expectedCt23, ReadLine(doc, "ct23"));
        Assert.Equal(expectedCt24, ReadLine(doc, "ct24"));
        Assert.Equal(expectedCt25, ReadLine(doc, "ct25"));
        Assert.Equal(expectedCt34, ReadLine(doc, "ct34"));
        Assert.Equal(expectedCt35, ReadLine(doc, "ct35"));
        Assert.Equal(expectedCt40, ReadLine(doc, "ct40"));
        Assert.Equal(expectedCt43, ReadLine(doc, "ct43"));
    }

    private sealed class VatApiHost : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dbPath;
        public Uri BaseAddress { get; }

        private VatApiHost(Process process, string dbPath, Uri baseAddress)
        {
            _process = process;
            _dbPath = dbPath;
            BaseAddress = baseAddress;
        }

        public static async Task<VatApiHost> StartAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            var dbPath = Path.Combine(Path.GetTempPath(), $"miniacc_vat_crosscheck_test_{Guid.NewGuid():N}.db");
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
            var errBuf = new System.Text.StringBuilder();
            proc.OutputDataReceived += (_, _) => { };
            proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (errBuf) errBuf.AppendLine(e.Data); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            var baseUri = new Uri($"http://127.0.0.1:{port}");
            var host = new VatApiHost(proc, dbPath, baseUri);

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
