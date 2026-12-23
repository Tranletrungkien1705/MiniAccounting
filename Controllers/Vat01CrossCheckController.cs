using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using VinaCore.Core.Data;

namespace MiniAccounting.Controllers;

/// <summary>
/// Đối soát Tự động Tờ khai 01/GTGT (Sổ 133/3331 ↔ Cổng HĐĐT CQT) + Cảnh báo MST Bỏ trốn Rủi ro cao
/// + Xuất XML chuẩn HTKK/eTax cho MiniAccounting.
/// Tự khởi tạo bảng ADO.NET <c>AccTaxRiskWatchlist</c>, <c>AccVatCrossCheckItems</c> và <c>AccVatReconcileRuns</c>
/// trên cả SQLite và PostgreSQL.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/vat-crosscheck")]
[Produces("application/json")]
public sealed class Vat01CrossCheckController : ControllerBase
{
    private readonly Vat01CrossCheckStore _store;
    private readonly ITenantContext _tenant;
    private readonly AppDbContext _db;

    public Vat01CrossCheckController(Vat01CrossCheckStore store, ITenantContext tenant, AppDbContext db)
    {
        _store = store;
        _tenant = tenant;
        _db = db;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] string? period, CancellationToken ct)
    {
        var data = await _store.GetSummaryAsync(_tenant.OrgId, period, ct);
        return Ok(data);
    }

    [HttpGet("items")]
    public async Task<IActionResult> Items(
        [FromQuery] string? q,
        [FromQuery] string? direction,
        [FromQuery] bool? riskOnly,
        [FromQuery] string? period,
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var data = await _store.ListItemsAsync(_tenant.OrgId, q, direction, riskOnly == true, period, status, ct);
        return Ok(data);
    }

    [HttpPost("reconcile")]
    public async Task<IActionResult> Reconcile([FromBody] RunVatReconcileRequest? body, CancellationToken ct)
    {
        var actor = string.IsNullOrWhiteSpace(body?.Actor) ? ResolveActor() : body!.Actor!.Trim();
        var data = await _store.RunReconcileAsync(_tenant.OrgId, body?.Period, body?.Note, actor, ct);
        return Ok(data);
    }

    [HttpPost("items/{id}/exclude-risk")]
    public async Task<IActionResult> ExcludeRisk(
        string id,
        [FromBody] ExcludeRiskVatItemRequest? body,
        CancellationToken ct)
    {
        var actor = string.IsNullOrWhiteSpace(body?.Actor) ? ResolveActor() : body!.Actor!.Trim();
        var result = await _store.ExcludeRiskItemAsync(_tenant.OrgId, id, body?.Reason, actor, body?.Restore == true, ct);
        if (result is null)
            return NotFound(new { error = "Không tìm thấy hóa đơn đối soát thuế GTGT." });
        return Ok(result);
    }

    [HttpPost("items/batch-exclude")]
    public async Task<IActionResult> BatchExclude(
        [FromBody] BatchExcludeRiskVatRequest? body,
        CancellationToken ct)
    {
        var actor = string.IsNullOrWhiteSpace(body?.Actor) ? ResolveActor() : body!.Actor!.Trim();
        var ids = body?.Ids?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var result = await _store.BatchExcludeRiskAsync(_tenant.OrgId, ids, body?.Period, body?.Reason, actor, ct);
        return Ok(result);
    }

    [HttpGet("export-htkk-xml")]
    [Produces("application/xml")]
    public async Task<IActionResult> ExportHtkkXml([FromQuery] string? period, CancellationToken ct)
    {
        var org = await _db.Orgs.AsNoTracking().FirstOrDefaultAsync(o => o.Id == _tenant.OrgId, ct);
        var orgName = string.IsNullOrWhiteSpace(org?.Name) ? "CÔNG TY TNHH GIẢI PHÁP KẾ TOÁN VINACORE" : org!.Name.Trim();
        var orgTaxCode = string.IsNullOrWhiteSpace(org?.TaxCode) ? "0101234567" : org!.TaxCode.Trim();
        var orgAddress = string.IsNullOrWhiteSpace(org?.Address) ? "Tầng 6, Tòa nhà AC, Quận Cầu Giấy, Thành phố Hà Nội" : org!.Address.Trim();
        var actor = ResolveActor();

        var (xmlBytes, fileName) = await _store.BuildHtkk01GtgtXmlAsync(
            _tenant.OrgId, period, orgName, orgTaxCode, orgAddress, actor, ct);

        Response.Headers.ContentDisposition = $"attachment; filename=\"{fileName}\"";
        return File(xmlBytes, "application/xml; charset=utf-8");
    }

    private string ResolveActor()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return User.Identity?.Name
                ?? User.FindFirstValue("name")
                ?? User.FindFirstValue("email")
                ?? "Kế toán thuế";
        }
        return "Kế toán thuế (API)";
    }
}

public sealed record RunVatReconcileRequest(
    string? Period = null,
    string? Note = null,
    string? Actor = null);

public sealed record ExcludeRiskVatItemRequest(
    string? Reason = null,
    string? Actor = null,
    bool? Restore = false);

public sealed record BatchExcludeRiskVatRequest(
    List<string>? Ids = null,
    string? Period = null,
    string? Reason = null,
    string? Actor = null);

public sealed record VatAuditEntry(
    string Id,
    string ActionLabel,
    string Actor,
    string ActorRole,
    string Timestamp,
    string Note,
    Dictionary<string, object?> Before,
    Dictionary<string, object?> After);

public sealed record AccTaxRiskWatchlistDto(
    string Id,
    string TaxCode,
    string CompanyName,
    string TaxAuthority,
    string RiskStatus,
    string RiskLabel,
    int RiskScore,
    string NoticeNo,
    string NoticeDate,
    string Reason,
    string UpdatedAtUtc);

public sealed record AccVatCrossCheckItemDto(
    string Id,
    string Period,
    string Direction,
    string AccountCode,
    string InvoiceSerial,
    string InvoiceNo,
    string InvoiceDate,
    string PartnerTaxCode,
    string PartnerName,
    decimal VatRate,
    decimal LedgerNetAmount,
    decimal LedgerVatAmount,
    decimal CqtNetAmount,
    decimal CqtVatAmount,
    decimal VarianceAmount,
    string MatchStatus,
    string CqtStatus,
    string RiskStatus,
    string RiskLabel,
    string RiskNoticeRef,
    string RiskReason,
    string DeductionStatus,
    bool ExcludedFromDeduction,
    string ExcludedReason,
    string? ExcludedAtUtc,
    string? ExcludedBy,
    List<VatAuditEntry> AuditHistory,
    string UpdatedAtUtc);

public sealed record AccVatReconcileRunDto(
    string Id,
    string Period,
    int TotalInvoices,
    int MatchedCount,
    int VarianceCount,
    int RiskyInvoiceCount,
    int AbscondedCount,
    int ExcludedCount,
    decimal InputLedgerVat,
    decimal InputCqtVat,
    decimal InputDeductibleVat,
    decimal OutputLedgerVat,
    decimal OutputCqtVat,
    decimal TotalVarianceVat,
    decimal RiskyVatAtRisk,
    decimal VatPayableCt40,
    decimal VatCarryForwardCt43,
    string Sha256Hash,
    string Actor,
    string Note,
    string ExecutedAtUtc);

public sealed record Htkk01GtgtTaxLines(
    string Period,
    long Ct22,
    long Ct23,
    long Ct24,
    long Ct25,
    long Ct27,
    long Ct28,
    long Ct32,
    long Ct33,
    long Ct34,
    long Ct35,
    long Ct36,
    long Ct40,
    long Ct41,
    long Ct43);

public sealed class Vat01CrossCheckStore : IAsyncDisposable
{
    public const string DefaultPeriod = "2026-12";
    public const string RiskActive = "Active";
    public const string RiskHighRisk = "HighRisk";
    public const string RiskStopped = "Stopped";
    public const string RiskAbsconded = "Absconded";

    public const string DeductionEligible = "Eligible";
    public const string DeductionRiskWarning = "RiskWarning";
    public const string DeductionExcluded = "ExcludedFromDeduction";

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly VinaDbConnectionPool _pool;
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private readonly SemaphoreSlim _seedGate = new(1, 1);
    private bool _schemaReady;

    public Vat01CrossCheckStore(string connectionString)
    {
        _pool = new VinaDbConnectionPool(connectionString);
    }

    public static string MapRiskLabel(string status) => (status ?? "").Trim() switch
    {
        RiskAbsconded => "Bỏ địa chỉ kinh doanh (Bỏ trốn)",
        RiskStopped => "Ngừng hoạt động / Đã đóng MST",
        RiskHighRisk => "Rủi ro cao về thuế & HĐĐT",
        _ => "Đang hoạt động bình thường"
    };

    public static bool IsRiskyStatus(string? status) =>
        string.Equals(status, RiskAbsconded, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, RiskStopped, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, RiskHighRisk, StringComparison.OrdinalIgnoreCase);

    private static string ComputeMatchStatus(decimal ledgerVat, decimal cqtVat, string cqtStatus)
    {
        if (string.Equals(cqtStatus, "NotFoundOnCqt", StringComparison.OrdinalIgnoreCase) || (ledgerVat > 0 && cqtVat == 0))
            return "MissingOnCqt";
        if (ledgerVat == 0 && cqtVat > 0)
            return "MissingOnLedger";
        return Math.Abs(ledgerVat - cqtVat) > 1m ? "Variance" : "Matched";
    }

    private async Task EnsureSchemaAsync(CancellationToken ct)
    {
        if (_schemaReady) return;
        await _schemaGate.WaitAsync(ct);
        try
        {
            if (_schemaReady) return;
            await _pool.ExecuteAsync(async conn =>
            {
                var ddl = _pool.IsPostgreSql
                    ? """
                      CREATE TABLE IF NOT EXISTS "AccTaxRiskWatchlist" (
                          "Id" VARCHAR(64) PRIMARY KEY,
                          "OrgId" VARCHAR(64) NOT NULL,
                          "TaxCode" VARCHAR(32) NOT NULL,
                          "CompanyName" VARCHAR(240) NOT NULL,
                          "TaxAuthority" VARCHAR(180) NOT NULL,
                          "RiskStatus" VARCHAR(32) NOT NULL,
                          "RiskLabel" VARCHAR(120) NOT NULL,
                          "RiskScore" INTEGER NOT NULL DEFAULT 0,
                          "NoticeNo" VARCHAR(80) NOT NULL,
                          "NoticeDate" VARCHAR(16) NOT NULL,
                          "Reason" TEXT NOT NULL,
                          "UpdatedAtUtc" VARCHAR(64) NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccTaxRiskWatchlist_Org_Mst"
                          ON "AccTaxRiskWatchlist" ("OrgId", "TaxCode");

                      CREATE TABLE IF NOT EXISTS "AccVatCrossCheckItems" (
                          "Id" VARCHAR(64) PRIMARY KEY,
                          "OrgId" VARCHAR(64) NOT NULL,
                          "Period" VARCHAR(16) NOT NULL,
                          "Direction" VARCHAR(16) NOT NULL,
                          "AccountCode" VARCHAR(16) NOT NULL,
                          "InvoiceSerial" VARCHAR(32) NOT NULL,
                          "InvoiceNo" VARCHAR(32) NOT NULL,
                          "InvoiceDate" VARCHAR(16) NOT NULL,
                          "PartnerTaxCode" VARCHAR(32) NOT NULL,
                          "PartnerName" VARCHAR(240) NOT NULL,
                          "VatRate" NUMERIC(6,2) NOT NULL DEFAULT 10,
                          "LedgerNetAmount" NUMERIC(18,2) NOT NULL,
                          "LedgerVatAmount" NUMERIC(18,2) NOT NULL,
                          "CqtNetAmount" NUMERIC(18,2) NOT NULL,
                          "CqtVatAmount" NUMERIC(18,2) NOT NULL,
                          "VarianceAmount" NUMERIC(18,2) NOT NULL,
                          "MatchStatus" VARCHAR(32) NOT NULL,
                          "CqtStatus" VARCHAR(40) NOT NULL,
                          "RiskStatus" VARCHAR(32) NOT NULL,
                          "RiskLabel" VARCHAR(120) NOT NULL,
                          "RiskNoticeRef" VARCHAR(80) NOT NULL,
                          "RiskReason" TEXT NOT NULL,
                          "DeductionStatus" VARCHAR(32) NOT NULL,
                          "ExcludedFromDeduction" INTEGER NOT NULL DEFAULT 0,
                          "ExcludedReason" TEXT NOT NULL,
                          "ExcludedAtUtc" VARCHAR(64) NULL,
                          "ExcludedBy" VARCHAR(120) NULL,
                          "AuditHistoryJson" TEXT NOT NULL,
                          "UpdatedAtUtc" VARCHAR(64) NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccVatCrossCheckItems_Org_Period"
                          ON "AccVatCrossCheckItems" ("OrgId", "Period", "Direction");

                      CREATE TABLE IF NOT EXISTS "AccVatReconcileRuns" (
                          "Id" VARCHAR(64) PRIMARY KEY,
                          "OrgId" VARCHAR(64) NOT NULL,
                          "Period" VARCHAR(16) NOT NULL,
                          "TotalInvoices" INTEGER NOT NULL DEFAULT 0,
                          "MatchedCount" INTEGER NOT NULL DEFAULT 0,
                          "VarianceCount" INTEGER NOT NULL DEFAULT 0,
                          "RiskyInvoiceCount" INTEGER NOT NULL DEFAULT 0,
                          "AbscondedCount" INTEGER NOT NULL DEFAULT 0,
                          "ExcludedCount" INTEGER NOT NULL DEFAULT 0,
                          "InputLedgerVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "InputCqtVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "InputDeductibleVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "OutputLedgerVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "OutputCqtVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "TotalVarianceVat" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "RiskyVatAtRisk" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "VatPayableCt40" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "VatCarryForwardCt43" NUMERIC(18,2) NOT NULL DEFAULT 0,
                          "Sha256Hash" VARCHAR(64) NOT NULL,
                          "Actor" VARCHAR(120) NOT NULL,
                          "Note" TEXT NOT NULL,
                          "ExecutedAtUtc" VARCHAR(64) NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccVatReconcileRuns_Org_At"
                          ON "AccVatReconcileRuns" ("OrgId", "ExecutedAtUtc");
                      """
                    : """
                      CREATE TABLE IF NOT EXISTS "AccTaxRiskWatchlist" (
                          "Id" TEXT PRIMARY KEY,
                          "OrgId" TEXT NOT NULL,
                          "TaxCode" TEXT NOT NULL,
                          "CompanyName" TEXT NOT NULL,
                          "TaxAuthority" TEXT NOT NULL,
                          "RiskStatus" TEXT NOT NULL,
                          "RiskLabel" TEXT NOT NULL,
                          "RiskScore" INTEGER NOT NULL DEFAULT 0,
                          "NoticeNo" TEXT NOT NULL,
                          "NoticeDate" TEXT NOT NULL,
                          "Reason" TEXT NOT NULL,
                          "UpdatedAtUtc" TEXT NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccTaxRiskWatchlist_Org_Mst"
                          ON "AccTaxRiskWatchlist" ("OrgId", "TaxCode");

                      CREATE TABLE IF NOT EXISTS "AccVatCrossCheckItems" (
                          "Id" TEXT PRIMARY KEY,
                          "OrgId" TEXT NOT NULL,
                          "Period" TEXT NOT NULL,
                          "Direction" TEXT NOT NULL,
                          "AccountCode" TEXT NOT NULL,
                          "InvoiceSerial" TEXT NOT NULL,
                          "InvoiceNo" TEXT NOT NULL,
                          "InvoiceDate" TEXT NOT NULL,
                          "PartnerTaxCode" TEXT NOT NULL,
                          "PartnerName" TEXT NOT NULL,
                          "VatRate" REAL NOT NULL DEFAULT 10,
                          "LedgerNetAmount" REAL NOT NULL,
                          "LedgerVatAmount" REAL NOT NULL,
                          "CqtNetAmount" REAL NOT NULL,
                          "CqtVatAmount" REAL NOT NULL,
                          "VarianceAmount" REAL NOT NULL,
                          "MatchStatus" TEXT NOT NULL,
                          "CqtStatus" TEXT NOT NULL,
                          "RiskStatus" TEXT NOT NULL,
                          "RiskLabel" TEXT NOT NULL,
                          "RiskNoticeRef" TEXT NOT NULL,
                          "RiskReason" TEXT NOT NULL,
                          "DeductionStatus" TEXT NOT NULL,
                          "ExcludedFromDeduction" INTEGER NOT NULL DEFAULT 0,
                          "ExcludedReason" TEXT NOT NULL,
                          "ExcludedAtUtc" TEXT NULL,
                          "ExcludedBy" TEXT NULL,
                          "AuditHistoryJson" TEXT NOT NULL,
                          "UpdatedAtUtc" TEXT NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccVatCrossCheckItems_Org_Period"
                          ON "AccVatCrossCheckItems" ("OrgId", "Period", "Direction");

                      CREATE TABLE IF NOT EXISTS "AccVatReconcileRuns" (
                          "Id" TEXT PRIMARY KEY,
                          "OrgId" TEXT NOT NULL,
                          "Period" TEXT NOT NULL,
                          "TotalInvoices" INTEGER NOT NULL DEFAULT 0,
                          "MatchedCount" INTEGER NOT NULL DEFAULT 0,
                          "VarianceCount" INTEGER NOT NULL DEFAULT 0,
                          "RiskyInvoiceCount" INTEGER NOT NULL DEFAULT 0,
                          "AbscondedCount" INTEGER NOT NULL DEFAULT 0,
                          "ExcludedCount" INTEGER NOT NULL DEFAULT 0,
                          "InputLedgerVat" REAL NOT NULL DEFAULT 0,
                          "InputCqtVat" REAL NOT NULL DEFAULT 0,
                          "InputDeductibleVat" REAL NOT NULL DEFAULT 0,
                          "OutputLedgerVat" REAL NOT NULL DEFAULT 0,
                          "OutputCqtVat" REAL NOT NULL DEFAULT 0,
                          "TotalVarianceVat" REAL NOT NULL DEFAULT 0,
                          "RiskyVatAtRisk" REAL NOT NULL DEFAULT 0,
                          "VatPayableCt40" REAL NOT NULL DEFAULT 0,
                          "VatCarryForwardCt43" REAL NOT NULL DEFAULT 0,
                          "Sha256Hash" TEXT NOT NULL,
                          "Actor" TEXT NOT NULL,
                          "Note" TEXT NOT NULL,
                          "ExecutedAtUtc" TEXT NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccVatReconcileRuns_Org_At"
                          ON "AccVatReconcileRuns" ("OrgId", "ExecutedAtUtc");
                      """;
                await VinaSafeMigrator.ExecuteDdlAsync(conn, ddl, ct);
            }, ct);
            _schemaReady = true;
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    private async Task EnsureSeededAsync(Guid orgId, CancellationToken ct)
    {
        await EnsureSchemaAsync(ct);
        // Hóa đơn và MST rủi ro mẫu chỉ dành cho tổ chức demo, không trộn vào tờ khai của tổ chức thật.
        if (orgId != TenantContext.DefaultOrgId || !Seeder.DemoSeedAllowed()) return;
        var oid = orgId.ToString("D");

        await _seedGate.WaitAsync(ct);
        try
        {
            await _pool.ExecuteAsync(async conn =>
            {
                await using var check = conn.CreateCommand();
                check.CommandText = """SELECT COUNT(1) FROM "AccVatCrossCheckItems" WHERE "OrgId" = @oid""";
                VinaDbUtil.AddParameter(check, "@oid", oid);
                var count = Convert.ToInt64(await check.ExecuteScalarAsync(ct));
                if (count > 0) return;

                var nowIso = DateTimeOffset.UtcNow.ToString("O");

                // 10 CQT tax-risk vendor watchlist entries covering Active, HighRisk, Stopped, Absconded
                var watchlistSeeds = new[]
                {
                    ("0109988112", "Công ty TNHH Thương mại Vật tư Hưng Thịnh Phát", "Chi cục Thuế KV Hoàng Mai - Thanh Trì", RiskAbsconded, 98, "TB-CQT-2026-8812", "2026-12-03", "CQT xác minh doanh nghiệp không còn hoạt động tại địa chỉ đăng ký (Thông báo bỏ trốn theo CV 1798/TCT)."),
                    ("0317745209", "Công ty TNHH Dịch vụ Vận tải & Bao bì Hoàng Long VN", "Chi cục Thuế Quận Bình Tân - TP.HCM", RiskAbsconded, 96, "TB-CQT-2026-7452", "2026-12-06", "Bỏ địa chỉ kinh doanh kể từ 05/12/2026; hóa đơn xuất sau mốc thông báo không đủ điều kiện khấu trừ 133."),
                    ("0108432991", "Công ty CP Xây lắp & Thiết bị Phương Nam Tech", "Chi cục Thuế Quận Nam Từ Liêm - Hà Nội", RiskAbsconded, 94, "TB-CQT-2026-8432", "2026-11-28", "Thuộc danh sách 524 doanh nghiệp rủi ro bỏ địa chỉ kinh doanh của Tổng cục Thuế."),
                    ("0316620184", "Công ty TNHH Cung ứng Văn phòng phẩm Minh An", "Chi cục Thuế Quận 12 - TP.HCM", RiskStopped, 88, "TB-CQT-2026-6620", "2026-12-01", "Người nộp thuế đã nộp hồ sơ tạm ngừng / đóng MST nhưng vẫn phát sinh chứng từ trên sổ."),
                    ("0107719305", "Công ty TNHH Sản xuất Linh kiện Ánh Dương", "Chi cục Thuế Quận Hà Đông - Hà Nội", RiskStopped, 85, "TB-CQT-2026-7719", "2026-11-22", "MST bị cưỡng chế ngừng sử dụng hóa đơn điện tử theo Quyết định cưỡng chế nợ thuế."),
                    ("0315590821", "Công ty TNHH Tư vấn Truyền thông Số Đại Việt", "Cục Thuế TP.HCM", RiskHighRisk, 76, "TB-RR-2026-5590", "2026-12-08", "Hệ số K rủi ro hóa đơn > 1.8 lần ngưỡng quy định; cần kiểm tra chứng từ thanh toán không dùng tiền mặt & hợp đồng."),
                    ("0109120448", "Công ty TNHH Thương mại Tổng hợp Đông Đô Logistics", "Cục Thuế TP. Hà Nội", RiskHighRisk, 72, "TB-RR-2026-9120", "2026-12-09", "Cảnh báo chênh lệch tỷ lệ giá trị hàng hóa mua vào / bán ra bất thường trên Cổng HĐĐT CQT."),
                    ("0104128565", "Công ty CP Hệ thống Thông tin FPT (FPT IS)", "Cục Thuế TP. Hà Nội", RiskActive, 5, "CQT-OK-2026-01", "2026-12-01", "Đang hoạt động, tuân thủ tốt nghĩa vụ thuế và HĐĐT TT78."),
                    ("0106869738", "Tổng Công ty Dịch vụ Viễn thông VNPT VinaPhone", "Cục Thuế Doanh nghiệp lớn", RiskActive, 3, "CQT-OK-2026-02", "2026-12-01", "Đang hoạt động, kết nối trực tiếp Cổng HĐĐT Tổng cục Thuế."),
                    ("0300588569", "Công ty CP Sữa Việt Nam (Vinamilk)", "Cục Thuế Doanh nghiệp lớn", RiskActive, 2, "CQT-OK-2026-03", "2026-12-01", "Đang hoạt động, hồ sơ thuế minh bạch mức tín nhiệm cao.")
                };

                var watchMap = new Dictionary<string, (string Status, string Label, string Notice, string Reason)>(StringComparer.OrdinalIgnoreCase);
                foreach (var w in watchlistSeeds)
                {
                    var wid = Guid.NewGuid().ToString("D");
                    var label = MapRiskLabel(w.Item4);
                    watchMap[w.Item1] = (w.Item4, label, w.Item6, w.Item8);
                    await InsertWatchlistAsync(conn, oid, wid, w.Item1, w.Item2, w.Item3, w.Item4, label, w.Item5, w.Item6, w.Item7, w.Item8, nowIso, ct);
                }

                // 16 VAT reconciliation rows (10 input TK 133 + 6 output TK 3331; 14 in 2026-12, 2 in 2026-11)
                var invoiceSeeds = new[]
                {
                    // --- MUA VÀO (TK 133) - Kỳ 2026-12 ---
                    (DefaultPeriod, "input", "1331", "1C26THT", "00004182", "2026-12-04", "0109988112", "Công ty TNHH Thương mại Vật tư Hưng Thịnh Phát", 10m, 185_000_000m, 18_500_000m, 185_000_000m, 18_500_000m, "CqtApproved"),
                    (DefaultPeriod, "input", "1331", "1C26THL", "00001927", "2026-12-07", "0317745209", "Công ty TNHH Dịch vụ Vận tải & Bao bì Hoàng Long VN", 10m, 142_000_000m, 14_200_000m, 142_000_000m, 14_200_000m, "CqtRevoked"),
                    (DefaultPeriod, "input", "1331", "1C26TPN", "00000834", "2026-12-02", "0108432991", "Công ty CP Xây lắp & Thiết bị Phương Nam Tech", 8m, 95_000_000m, 7_600_000m, 0m, 0m, "NotFoundOnCqt"),
                    (DefaultPeriod, "input", "1331", "1C26TMA", "00003110", "2026-12-05", "0316620184", "Công ty TNHH Cung ứng Văn phòng phẩm Minh An", 10m, 48_000_000m, 4_800_000m, 48_000_000m, 4_800_000m, "CqtStoppedTaxCode"),
                    (DefaultPeriod, "input", "1331", "1C26TDV", "00005509", "2026-12-09", "0315590821", "Công ty TNHH Tư vấn Truyền thông Số Đại Việt", 10m, 120_000_000m, 12_000_000m, 110_000_000m, 11_000_000m, "CqtAdjusted"),
                    (DefaultPeriod, "input", "1331", "1C26TDD", "00002491", "2026-12-10", "0109120448", "Công ty TNHH Thương mại Tổng hợp Đông Đô Logistics", 8m, 75_000_000m, 6_000_000m, 75_000_000m, 6_000_000m, "CqtApproved"),
                    (DefaultPeriod, "input", "1331", "1C26TFP", "00018290", "2026-12-06", "0104128565", "Công ty CP Hệ thống Thông tin FPT (FPT IS)", 10m, 260_000_000m, 26_000_000m, 260_000_000m, 26_000_000m, "CqtApproved"),
                    (DefaultPeriod, "input", "1331", "1C26TVN", "00094120", "2026-12-08", "0106869738", "Tổng Công ty Dịch vụ Viễn thông VNPT VinaPhone", 10m, 64_000_000m, 6_400_000m, 64_000_000m, 6_400_000m, "CqtApproved"),
                    (DefaultPeriod, "input", "1332", "1C26TAD", "00000612", "2026-12-11", "0107719305", "Công ty TNHH Sản xuất Linh kiện Ánh Dương", 10m, 82_000_000m, 8_200_000m, 82_000_000m, 8_200_000m, "CqtEnforced"),

                    // --- BÁN RA (TK 3331) - Kỳ 2026-12 ---
                    (DefaultPeriod, "output", "33311", "1C26TVA", "00001201", "2026-12-03", "0104128565", "Công ty CP Hệ thống Thông tin FPT (FPT IS)", 10m, 450_000_000m, 45_000_000m, 450_000_000m, 45_000_000m, "CqtApproved"),
                    (DefaultPeriod, "output", "33311", "1C26TVA", "00001202", "2026-12-06", "0300588569", "Công ty CP Sữa Việt Nam (Vinamilk)", 10m, 380_000_000m, 38_000_000m, 380_000_000m, 38_000_000m, "CqtApproved"),
                    (DefaultPeriod, "output", "33311", "1C26TVA", "00001203", "2026-12-09", "0306731335", "Công ty CP Đầu tư Thế Giới Di Động", 10m, 290_000_000m, 29_000_000m, 295_000_000m, 29_500_000m, "CqtAdjusted"),
                    (DefaultPeriod, "output", "33311", "1C26TVA", "00001204", "2026-12-11", "0100109108", "Công ty TNHH Ống thép Hòa Phát", 10m, 320_000_000m, 32_000_000m, 320_000_000m, 32_000_000m, "CqtApproved"),
                    (DefaultPeriod, "output", "33311", "1C26TVA", "00001205", "2026-12-13", "0300521758", "Công ty CP Vàng bạc Đá quý Phú Nhuận (PNJ)", 8m, 175_000_000m, 14_000_000m, 175_000_000m, 14_000_000m, "CqtApproved"),

                    // --- Kỳ trước 2026-11 (để kiểm tra bộ lọc kỳ) ---
                    ("2026-11", "input", "1331", "1C26TFP", "00017102", "2026-11-18", "0104128565", "Công ty CP Hệ thống Thông tin FPT (FPT IS)", 10m, 150_000_000m, 15_000_000m, 150_000_000m, 15_000_000m, "CqtApproved"),
                    ("2026-11", "output", "33311", "1C26TVA", "00001145", "2026-11-21", "0300588569", "Công ty CP Sữa Việt Nam (Vinamilk)", 10m, 240_000_000m, 24_000_000m, 240_000_000m, 24_000_000m, "CqtApproved")
                };

                foreach (var inv in invoiceSeeds)
                {
                    var id = Guid.NewGuid().ToString("D");
                    var variance = inv.Item11 - inv.Item13;
                    var matchStatus = ComputeMatchStatus(inv.Item11, inv.Item13, inv.Item14);

                    var risk = watchMap.TryGetValue(inv.Item7, out var w)
                        ? w
                        : (RiskActive, MapRiskLabel(RiskActive), "CQT-OK", "MST đang hoạt động trên Cổng thông tin Tổng cục Thuế.");

                    var deductionStatus = inv.Item2 == "input" && IsRiskyStatus(risk.Item1)
                        ? DeductionRiskWarning
                        : DeductionEligible;

                    var audit = new List<VatAuditEntry>
                    {
                        new(
                            Id: $"vaud_{Guid.NewGuid():N}"[..16],
                            ActionLabel: "Đồng bộ sổ 133/3331 ↔ Cổng HĐĐT CQT",
                            Actor: "Động cơ Đối soát 01/GTGT",
                            ActorRole: "System",
                            Timestamp: nowIso,
                            Note: $"Khởi tạo đối chiếu HĐ {inv.Item4}-{inv.Item5} · Chênh lệch {variance:N0}đ · MST: {risk.Item2}",
                            Before: new Dictionary<string, object?> { ["deductionStatus"] = "PendingCheck" },
                            After: new Dictionary<string, object?>
                            {
                                ["invoiceNo"] = $"{inv.Item4}-{inv.Item5}",
                                ["partnerTaxCode"] = inv.Item7,
                                ["ledgerVatAmount"] = inv.Item11,
                                ["cqtVatAmount"] = inv.Item13,
                                ["varianceAmount"] = variance,
                                ["matchStatus"] = matchStatus,
                                ["riskStatus"] = risk.Item1,
                                ["deductionStatus"] = deductionStatus,
                                ["excludedFromDeduction"] = false
                            })
                    };

                    await InsertItemAsync(conn, oid, id, inv.Item1, inv.Item2, inv.Item3, inv.Item4, inv.Item5,
                        inv.Item6, inv.Item7, inv.Item8, inv.Item9, inv.Item10, inv.Item11, inv.Item12, inv.Item13,
                        variance, matchStatus, inv.Item14, risk.Item1, risk.Item2, risk.Item3, risk.Item4,
                        deductionStatus, false, "", null, null, JsonSerializer.Serialize(audit, JsonOpts), nowIso, ct);
                }
            }, ct);
        }
        finally
        {
            _seedGate.Release();
        }
    }

    public async Task<object> GetSummaryAsync(Guid orgId, string? period, CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var activePeriod = NormalizePeriod(period);
        var allItems = await LoadItemsAsync(orgId, ct);
        var watchlist = await LoadWatchlistAsync(orgId, ct);
        var runs = await LoadRunsAsync(orgId, 15, ct);

        var periods = allItems.Select(x => x.Period).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        if (!periods.Contains(DefaultPeriod)) periods.Insert(0, DefaultPeriod);

        var scoped = string.Equals(activePeriod, "all", StringComparison.OrdinalIgnoreCase)
            ? allItems
            : allItems.Where(x => x.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase)).ToList();

        var summaryPayload = ComputeSummaryMetrics(activePeriod, scoped, watchlist, runs, periods);
        return summaryPayload;
    }

    public async Task<object> ListItemsAsync(
        Guid orgId,
        string? q,
        string? direction,
        bool riskOnly,
        string? period,
        string? status,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var activePeriod = string.IsNullOrWhiteSpace(period) ? DefaultPeriod : period.Trim();
        var allItems = await LoadItemsAsync(orgId, ct);
        var watchlist = await LoadWatchlistAsync(orgId, ct);

        IEnumerable<AccVatCrossCheckItemDto> filtered = allItems;
        if (!string.Equals(activePeriod, "all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(direction) && !direction.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.Direction.Equals(direction.Trim(), StringComparison.OrdinalIgnoreCase));

        if (riskOnly)
            filtered = filtered.Where(x => IsRiskyStatus(x.RiskStatus));

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            var st = status.Trim();
            if (st.Equals("Excluded", StringComparison.OrdinalIgnoreCase) || st.Equals(DeductionExcluded, StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => x.ExcludedFromDeduction);
            else if (st.Equals("Variance", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => !x.MatchStatus.Equals("Matched", StringComparison.OrdinalIgnoreCase));
            else if (st.Equals("Absconded", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(x => x.RiskStatus.Equals(RiskAbsconded, StringComparison.OrdinalIgnoreCase));
            else
                filtered = filtered.Where(x =>
                    x.MatchStatus.Equals(st, StringComparison.OrdinalIgnoreCase) ||
                    x.RiskStatus.Equals(st, StringComparison.OrdinalIgnoreCase) ||
                    x.DeductionStatus.Equals(st, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var needle = q.Trim();
            filtered = filtered.Where(x =>
                x.PartnerName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.PartnerTaxCode.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.InvoiceNo.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.InvoiceSerial.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.AccountCode.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.RiskLabel.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                x.RiskNoticeRef.Contains(needle, StringComparison.OrdinalIgnoreCase));
        }

        var items = filtered.ToList();
        return new
        {
            items,
            total = items.Count,
            period = activePeriod,
            watchlistCount = watchlist.Count
        };
    }

    public async Task<object> RunReconcileAsync(
        Guid orgId,
        string? period,
        string? note,
        string actor,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var activePeriod = string.IsNullOrWhiteSpace(period) || period.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? DefaultPeriod
            : period.Trim();

        var watchlist = await LoadWatchlistAsync(orgId, ct);
        var watchByMst = watchlist.ToDictionary(w => w.TaxCode, StringComparer.OrdinalIgnoreCase);
        var allItems = await LoadItemsAsync(orgId, ct);
        var scoped = allItems.Where(x => x.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase)).ToList();

        var nowIso = DateTimeOffset.UtcNow.ToString("O");
        var refreshedItems = new List<AccVatCrossCheckItemDto>(scoped.Count);

        await _pool.ExecuteAsync(async conn =>
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                foreach (var it in scoped)
                {
                    var variance = it.LedgerVatAmount - it.CqtVatAmount;
                    var matchStatus = ComputeMatchStatus(it.LedgerVatAmount, it.CqtVatAmount, it.CqtStatus);

                    string riskStatus = RiskActive;
                    string riskLabel = MapRiskLabel(RiskActive);
                    string riskRef = "CQT-OK";
                    string riskReason = "MST đang hoạt động bình thường trên Cổng Tổng cục Thuế.";

                    if (watchByMst.TryGetValue(it.PartnerTaxCode, out var w))
                    {
                        riskStatus = w.RiskStatus;
                        riskLabel = w.RiskLabel;
                        riskRef = w.NoticeNo;
                        riskReason = w.Reason;
                    }

                    var deductionStatus = it.ExcludedFromDeduction
                        ? DeductionExcluded
                        : (it.Direction == "input" && IsRiskyStatus(riskStatus) ? DeductionRiskWarning : DeductionEligible);

                    var changed = variance != it.VarianceAmount
                        || !string.Equals(matchStatus, it.MatchStatus, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(riskStatus, it.RiskStatus, StringComparison.OrdinalIgnoreCase)
                        || !string.Equals(deductionStatus, it.DeductionStatus, StringComparison.OrdinalIgnoreCase);

                    var audit = new List<VatAuditEntry>(it.AuditHistory);
                    if (changed || audit.Count == 0)
                    {
                        audit.Insert(0, new VatAuditEntry(
                            Id: $"vaud_{Guid.NewGuid():N}"[..16],
                            ActionLabel: "Chạy Đối soát 3 chiều (Sổ ↔ CQT ↔ MST)",
                            Actor: actor,
                            ActorRole: "TaxAccountant",
                            Timestamp: nowIso,
                            Note: $"Đối chiếu kỳ {activePeriod} · Khớp: {matchStatus} · MST: {riskLabel}",
                            Before: new Dictionary<string, object?>
                            {
                                ["matchStatus"] = it.MatchStatus,
                                ["riskStatus"] = it.RiskStatus,
                                ["deductionStatus"] = it.DeductionStatus,
                                ["varianceAmount"] = it.VarianceAmount
                            },
                            After: new Dictionary<string, object?>
                            {
                                ["matchStatus"] = matchStatus,
                                ["riskStatus"] = riskStatus,
                                ["deductionStatus"] = deductionStatus,
                                ["varianceAmount"] = variance
                            }));
                    }

                    await using var upd = conn.CreateCommand();
                    upd.Transaction = tx;
                    upd.CommandText = """
                        UPDATE "AccVatCrossCheckItems"
                        SET "VarianceAmount" = @var, "MatchStatus" = @ms, "RiskStatus" = @rs,
                            "RiskLabel" = @rl, "RiskNoticeRef" = @rn, "RiskReason" = @rr,
                            "DeductionStatus" = @ds, "AuditHistoryJson" = @aud, "UpdatedAtUtc" = @up
                        WHERE "Id" = @id AND "OrgId" = @oid
                        """;
                    VinaDbUtil.AddParameter(upd, "@var", variance);
                    VinaDbUtil.AddParameter(upd, "@ms", matchStatus);
                    VinaDbUtil.AddParameter(upd, "@rs", riskStatus);
                    VinaDbUtil.AddParameter(upd, "@rl", riskLabel);
                    VinaDbUtil.AddParameter(upd, "@rn", riskRef);
                    VinaDbUtil.AddParameter(upd, "@rr", riskReason);
                    VinaDbUtil.AddParameter(upd, "@ds", deductionStatus);
                    VinaDbUtil.AddParameter(upd, "@aud", JsonSerializer.Serialize(audit, JsonOpts));
                    VinaDbUtil.AddParameter(upd, "@up", nowIso);
                    VinaDbUtil.AddParameter(upd, "@id", it.Id);
                    VinaDbUtil.AddParameter(upd, "@oid", orgId.ToString("D"));
                    await upd.ExecuteNonQueryAsync(ct);

                    refreshedItems.Add(it with
                    {
                        VarianceAmount = variance,
                        MatchStatus = matchStatus,
                        RiskStatus = riskStatus,
                        RiskLabel = riskLabel,
                        RiskNoticeRef = riskRef,
                        RiskReason = riskReason,
                        DeductionStatus = deductionStatus,
                        AuditHistory = audit,
                        UpdatedAtUtc = nowIso
                    });
                }

                var taxLines = ComputeTaxLines(activePeriod, refreshedItems);
                var inputs = refreshedItems.Where(x => x.Direction == "input").ToList();
                var outputs = refreshedItems.Where(x => x.Direction == "output").ToList();

                var inputLedgerVat = inputs.Sum(x => x.LedgerVatAmount);
                var inputCqtVat = inputs.Sum(x => x.CqtVatAmount);
                var inputDeductibleVat = inputs.Where(x => !x.ExcludedFromDeduction).Sum(x => x.LedgerVatAmount);
                var outputLedgerVat = outputs.Sum(x => x.LedgerVatAmount);
                var outputCqtVat = outputs.Sum(x => x.CqtVatAmount);
                var totalVarianceVat = refreshedItems.Sum(x => Math.Abs(x.VarianceAmount));
                var riskyInputs = inputs.Where(x => IsRiskyStatus(x.RiskStatus)).ToList();
                var riskyVatAtRisk = riskyInputs.Where(x => !x.ExcludedFromDeduction).Sum(x => x.LedgerVatAmount);
                var matchedCount = refreshedItems.Count(x => x.MatchStatus == "Matched");
                var varianceCount = refreshedItems.Count(x => x.MatchStatus != "Matched");
                var riskyCount = refreshedItems.Count(x => IsRiskyStatus(x.RiskStatus));
                var abscondedCount = refreshedItems.Count(x => x.RiskStatus == RiskAbsconded);
                var excludedCount = refreshedItems.Count(x => x.ExcludedFromDeduction);

                var hashInput = new StringBuilder();
                hashInput.Append("ORG=").Append(orgId.ToString("D"))
                    .Append("|PERIOD=").Append(activePeriod)
                    .Append("|AT=").Append(nowIso)
                    .Append("|CT23=").Append(taxLines.Ct23)
                    .Append("|CT24=").Append(taxLines.Ct24)
                    .Append("|CT25=").Append(taxLines.Ct25)
                    .Append("|CT34=").Append(taxLines.Ct34)
                    .Append("|CT35=").Append(taxLines.Ct35)
                    .Append("|CT40=").Append(taxLines.Ct40)
                    .Append("|CT43=").Append(taxLines.Ct43);
                foreach (var item in refreshedItems.OrderBy(x => x.Id, StringComparer.Ordinal))
                {
                    hashInput.Append('|').Append(item.InvoiceSerial).Append('-').Append(item.InvoiceNo)
                        .Append(':').Append(item.PartnerTaxCode)
                        .Append(':').Append(item.LedgerVatAmount.ToString(CultureInfo.InvariantCulture))
                        .Append(':').Append(item.CqtVatAmount.ToString(CultureInfo.InvariantCulture))
                        .Append(':').Append(item.RiskStatus)
                        .Append(':').Append(item.ExcludedFromDeduction ? "EX" : "OK");
                }
                var sha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashInput.ToString()))).ToLowerInvariant();

                var runId = Guid.NewGuid().ToString("D");
                var runNote = string.IsNullOrWhiteSpace(note)
                    ? $"Đối soát 3 chiều kỳ {activePeriod}: {refreshedItems.Count} HĐ ({matchedCount} khớp, {varianceCount} lệch, {riskyCount} MST rủi ro, {excludedCount} đã loại khấu trừ)."
                    : note.Trim();

                await using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO "AccVatReconcileRuns"
                    ("Id","OrgId","Period","TotalInvoices","MatchedCount","VarianceCount","RiskyInvoiceCount",
                     "AbscondedCount","ExcludedCount","InputLedgerVat","InputCqtVat","InputDeductibleVat",
                     "OutputLedgerVat","OutputCqtVat","TotalVarianceVat","RiskyVatAtRisk",
                     "VatPayableCt40","VatCarryForwardCt43","Sha256Hash","Actor","Note","ExecutedAtUtc")
                    VALUES
                    (@id,@oid,@per,@tot,@mat,@varc,@riskc,@absc,@exc,@ilv,@icv,@idv,@olv,@ocv,@tvar,@rvat,@c40,@c43,@sha,@act,@note,@at)
                    """;
                VinaDbUtil.AddParameter(ins, "@id", runId);
                VinaDbUtil.AddParameter(ins, "@oid", orgId.ToString("D"));
                VinaDbUtil.AddParameter(ins, "@per", activePeriod);
                VinaDbUtil.AddParameter(ins, "@tot", refreshedItems.Count);
                VinaDbUtil.AddParameter(ins, "@mat", matchedCount);
                VinaDbUtil.AddParameter(ins, "@varc", varianceCount);
                VinaDbUtil.AddParameter(ins, "@riskc", riskyCount);
                VinaDbUtil.AddParameter(ins, "@absc", abscondedCount);
                VinaDbUtil.AddParameter(ins, "@exc", excludedCount);
                VinaDbUtil.AddParameter(ins, "@ilv", inputLedgerVat);
                VinaDbUtil.AddParameter(ins, "@icv", inputCqtVat);
                VinaDbUtil.AddParameter(ins, "@idv", inputDeductibleVat);
                VinaDbUtil.AddParameter(ins, "@olv", outputLedgerVat);
                VinaDbUtil.AddParameter(ins, "@ocv", outputCqtVat);
                VinaDbUtil.AddParameter(ins, "@tvar", totalVarianceVat);
                VinaDbUtil.AddParameter(ins, "@rvat", riskyVatAtRisk);
                VinaDbUtil.AddParameter(ins, "@c40", (decimal)taxLines.Ct40);
                VinaDbUtil.AddParameter(ins, "@c43", (decimal)taxLines.Ct43);
                VinaDbUtil.AddParameter(ins, "@sha", sha256);
                VinaDbUtil.AddParameter(ins, "@act", actor);
                VinaDbUtil.AddParameter(ins, "@note", runNote);
                VinaDbUtil.AddParameter(ins, "@at", nowIso);
                await ins.ExecuteNonQueryAsync(ct);

                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }, ct);

        var runs = await LoadRunsAsync(orgId, 15, ct);
        var latestRun = runs.FirstOrDefault();
        var summary = await GetSummaryAsync(orgId, activePeriod, ct);
        return new
        {
            run = latestRun,
            summary,
            message = latestRun is null
                ? "Đã hoàn tất đối soát 3 chiều."
                : $"Đã hoàn tất đối soát 3 chiều kỳ {activePeriod} · Mã băm SHA-256: {latestRun.Sha256Hash[..16]}..."
        };
    }

    public async Task<object?> ExcludeRiskItemAsync(
        Guid orgId,
        string id,
        string? reason,
        string actor,
        bool restore,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var current = await GetItemAsync(orgId, id, ct);
        if (current is null) return null;

        var nowIso = DateTimeOffset.UtcNow.ToString("O");
        var nextExcluded = !restore;
        var nextStatus = nextExcluded
            ? DeductionExcluded
            : (current.Direction == "input" && IsRiskyStatus(current.RiskStatus) ? DeductionRiskWarning : DeductionEligible);
        var finalReason = nextExcluded
            ? (string.IsNullOrWhiteSpace(reason)
                ? $"Loại khấu trừ thuế GTGT đầu vào TK {current.AccountCode} do MST {current.PartnerTaxCode} thuộc diện [{current.RiskLabel}] ({current.RiskNoticeRef})."
                : reason.Trim())
            : "";

        var auditEntry = new VatAuditEntry(
            Id: $"vaud_{Guid.NewGuid():N}"[..16],
            ActionLabel: nextExcluded ? "Loại khỏi khấu trừ 01/GTGT (MST Rủi ro)" : "Khôi phục quyền khấu trừ 01/GTGT",
            Actor: actor,
            ActorRole: "ChiefAccountant",
            Timestamp: nowIso,
            Note: nextExcluded
                ? $"Loại {current.LedgerVatAmount:N0}đ thuế GTGT HĐ {current.InvoiceSerial}-{current.InvoiceNo} khỏi chỉ tiêu [25]. Lý do: {finalReason}"
                : $"Khôi phục HĐ {current.InvoiceSerial}-{current.InvoiceNo} vào bảng kê khấu trừ kỳ {current.Period}.",
            Before: new Dictionary<string, object?>
            {
                ["deductionStatus"] = current.DeductionStatus,
                ["excludedFromDeduction"] = current.ExcludedFromDeduction,
                ["excludedReason"] = current.ExcludedReason,
                ["deductibleVat"] = current.ExcludedFromDeduction ? 0m : current.LedgerVatAmount
            },
            After: new Dictionary<string, object?>
            {
                ["deductionStatus"] = nextStatus,
                ["excludedFromDeduction"] = nextExcluded,
                ["excludedReason"] = finalReason,
                ["deductibleVat"] = nextExcluded ? 0m : current.LedgerVatAmount
            });

        var audit = new List<VatAuditEntry>(current.AuditHistory);
        audit.Insert(0, auditEntry);

        await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                UPDATE "AccVatCrossCheckItems"
                SET "DeductionStatus" = @ds, "ExcludedFromDeduction" = @ex, "ExcludedReason" = @er,
                    "ExcludedAtUtc" = @eat, "ExcludedBy" = @eby, "AuditHistoryJson" = @aud, "UpdatedAtUtc" = @up
                WHERE "Id" = @id AND "OrgId" = @oid
                """;
            VinaDbUtil.AddParameter(cmd, "@ds", nextStatus);
            VinaDbUtil.AddParameter(cmd, "@ex", nextExcluded ? 1 : 0);
            VinaDbUtil.AddParameter(cmd, "@er", finalReason);
            VinaDbUtil.AddParameter(cmd, "@eat", nextExcluded ? nowIso : null);
            VinaDbUtil.AddParameter(cmd, "@eby", nextExcluded ? actor : null);
            VinaDbUtil.AddParameter(cmd, "@aud", JsonSerializer.Serialize(audit, JsonOpts));
            VinaDbUtil.AddParameter(cmd, "@up", nowIso);
            VinaDbUtil.AddParameter(cmd, "@id", id);
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await cmd.ExecuteNonQueryAsync(ct);
        }, ct);

        var updated = (await GetItemAsync(orgId, id, ct))!;
        var summary = await GetSummaryAsync(orgId, updated.Period, ct);
        return new
        {
            item = updated,
            auditEntry,
            summary,
            message = nextExcluded
                ? $"Đã loại HĐ {updated.InvoiceSerial}-{updated.InvoiceNo} ({updated.LedgerVatAmount:N0}đ VAT) khỏi chỉ tiêu [25] Tờ khai 01/GTGT."
                : $"Đã khôi phục HĐ {updated.InvoiceSerial}-{updated.InvoiceNo} vào chỉ tiêu khấu trừ."
        };
    }

    public async Task<object> BatchExcludeRiskAsync(
        Guid orgId,
        List<string> ids,
        string? period,
        string? reason,
        string actor,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var activePeriod = string.IsNullOrWhiteSpace(period) ? DefaultPeriod : period.Trim();
        var allItems = await LoadItemsAsync(orgId, ct);
        var itemMap = allItems.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);

        List<string> targetIds;
        if (ids.Count > 0)
        {
            targetIds = ids;
        }
        else
        {
            targetIds = allItems
                .Where(x => (activePeriod.Equals("all", StringComparison.OrdinalIgnoreCase) || x.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase))
                    && x.Direction == "input"
                    && IsRiskyStatus(x.RiskStatus)
                    && !x.ExcludedFromDeduction)
                .Select(x => x.Id)
                .ToList();
        }

        var nowIso = DateTimeOffset.UtcNow.ToString("O");
        int processed = 0, skipped = 0, failed = 0;
        decimal excludedVatTotal = 0m;
        var updatedIds = new List<string>();

        await _pool.ExecuteAsync(async conn =>
        {
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                foreach (var id in targetIds)
                {
                    if (!itemMap.TryGetValue(id, out var current))
                    {
                        failed++;
                        continue;
                    }
                    if (current.ExcludedFromDeduction)
                    {
                        skipped++;
                        continue;
                    }

                    var finalReason = string.IsNullOrWhiteSpace(reason)
                        ? $"Loại hàng loạt hóa đơn MST rủi ro [{current.RiskLabel}] ({current.RiskNoticeRef}) khỏi khấu trừ 01/GTGT."
                        : reason.Trim();

                    var auditEntry = new VatAuditEntry(
                        Id: $"vaud_{Guid.NewGuid():N}"[..16],
                        ActionLabel: "Loại khấu trừ hàng loạt (MST Rủi ro)",
                        Actor: actor,
                        ActorRole: "ChiefAccountant",
                        Timestamp: nowIso,
                        Note: $"Loại {current.LedgerVatAmount:N0}đ thuế GTGT HĐ {current.InvoiceSerial}-{current.InvoiceNo} khỏi chỉ tiêu [25].",
                        Before: new Dictionary<string, object?>
                        {
                            ["deductionStatus"] = current.DeductionStatus,
                            ["excludedFromDeduction"] = false,
                            ["deductibleVat"] = current.LedgerVatAmount
                        },
                        After: new Dictionary<string, object?>
                        {
                            ["deductionStatus"] = DeductionExcluded,
                            ["excludedFromDeduction"] = true,
                            ["excludedReason"] = finalReason,
                            ["deductibleVat"] = 0m
                        });

                    var audit = new List<VatAuditEntry>(current.AuditHistory);
                    audit.Insert(0, auditEntry);

                    await using var cmd = conn.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = """
                        UPDATE "AccVatCrossCheckItems"
                        SET "DeductionStatus" = @ds, "ExcludedFromDeduction" = 1, "ExcludedReason" = @er,
                            "ExcludedAtUtc" = @eat, "ExcludedBy" = @eby, "AuditHistoryJson" = @aud, "UpdatedAtUtc" = @up
                        WHERE "Id" = @id AND "OrgId" = @oid
                        """;
                    VinaDbUtil.AddParameter(cmd, "@ds", DeductionExcluded);
                    VinaDbUtil.AddParameter(cmd, "@er", finalReason);
                    VinaDbUtil.AddParameter(cmd, "@eat", nowIso);
                    VinaDbUtil.AddParameter(cmd, "@eby", actor);
                    VinaDbUtil.AddParameter(cmd, "@aud", JsonSerializer.Serialize(audit, JsonOpts));
                    VinaDbUtil.AddParameter(cmd, "@up", nowIso);
                    VinaDbUtil.AddParameter(cmd, "@id", id);
                    VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
                    await cmd.ExecuteNonQueryAsync(ct);

                    processed++;
                    excludedVatTotal += current.LedgerVatAmount;
                    updatedIds.Add(id);
                }
                await tx.CommitAsync(ct);
            }
            catch
            {
                await tx.RollbackAsync(ct);
                throw;
            }
        }, ct);

        var summary = await GetSummaryAsync(orgId, activePeriod, ct);
        return new
        {
            processedCount = processed,
            skippedCount = skipped,
            failedCount = failed,
            excludedVatTotal,
            updatedIds,
            summary,
            message = $"Đã loại khỏi khấu trừ 01/GTGT thành công {processed} hóa đơn rủi ro (tổng {excludedVatTotal:N0}đ thuế GTGT)."
        };
    }

    public async Task<(byte[] Bytes, string FileName)> BuildHtkk01GtgtXmlAsync(
        Guid orgId,
        string? period,
        string orgName,
        string orgTaxCode,
        string orgAddress,
        string signerName,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var activePeriod = string.IsNullOrWhiteSpace(period) || period.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? DefaultPeriod
            : period.Trim();

        var allItems = await LoadItemsAsync(orgId, ct);
        var scoped = allItems.Where(x => x.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase)).ToList();
        var lines = ComputeTaxLines(activePeriod, scoped);

        var (kyKKhai, tuNgay, denNgay) = FormatHtkkPeriod(activePeriod);
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).ToString("yyyy-MM-dd");
        XNamespace ns = "http://kekhaithue.gdt.gov.vn/TKhaiThue";
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";

        var excludedItems = scoped.Where(x => x.ExcludedFromDeduction).ToList();
        var riskyCount = scoped.Count(x => IsRiskyStatus(x.RiskStatus));

        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XComment($"Tờ khai 01/GTGT chuẩn HTKK/eTax (TT80/2021/TT-BTC) - Kỳ {activePeriod} - Loại khấu trừ {excludedItems.Count} HĐ rủi ro ({riskyCount} HĐ MST cảnh báo)"),
            new XElement(ns + "HSoThueDTu",
                new XAttribute(XNamespace.Xmlns + "xsi", xsi),
                new XElement(ns + "HSoKhaiThue",
                    new XAttribute("id", "ID_1"),
                    new XElement(ns + "TTinChung",
                        new XElement(ns + "TTinDVu",
                            new XElement(ns + "maDVu", "HTKK"),
                            new XElement(ns + "tenDVu", "HỖ TRỢ KÊ KHAI THUẾ - MINIACCOUNTING"),
                            new XElement(ns + "pbanDVu", "5.2.6"),
                            new XElement(ns + "ttinNhaCCapDVu", "VinaCore Accounting")
                        ),
                        new XElement(ns + "TTinTKhaiThue",
                            new XElement(ns + "TKhaiThue",
                                new XElement(ns + "maTKhai", "842"),
                                new XElement(ns + "tenTKhai", "TỜ KHAI THUẾ GIÁ TRỊ GIA TĂNG (Mẫu số 01/GTGT)"),
                                new XElement(ns + "moTaBMau", "(Ban hành kèm theo Thông tư số 80/2021/TT-BTC ngày 29/09/2021 của Bộ Tài chính)"),
                                new XElement(ns + "pbanTKhaiXML", "2.6.0"),
                                new XElement(ns + "loaiTKhai", "C"),
                                new XElement(ns + "soLan", "0"),
                                new XElement(ns + "KyKKhaiThue",
                                    new XElement(ns + "kieuKy", "M"),
                                    new XElement(ns + "kyKKhai", kyKKhai),
                                    new XElement(ns + "kyKKhaiTuNgay", tuNgay),
                                    new XElement(ns + "kyKKhaiDenNgay", denNgay),
                                    new XElement(ns + "kyKKhaiTuThang", ""),
                                    new XElement(ns + "kyKKhaiDenThang", "")
                                ),
                                new XElement(ns + "maCQTNoiNop", "10100"),
                                new XElement(ns + "tenCQTNoiNop", "Cục Thuế Thành phố Hà Nội"),
                                new XElement(ns + "ngayLapTKhai", todayVn),
                                new XElement(ns + "GiaHan",
                                    new XElement(ns + "maLyDoGiaHan", ""),
                                    new XElement(ns + "lyDoGiaHan", "")
                                ),
                                new XElement(ns + "nguoiKy", signerName),
                                new XElement(ns + "ngayKy", todayVn),
                                new XElement(ns + "nganhNgheKD", "Kinh doanh phần mềm, dịch vụ kỹ thuật và thương mại")
                            ),
                            new XElement(ns + "NNT",
                                new XElement(ns + "mst", orgTaxCode),
                                new XElement(ns + "tenNNT", orgName),
                                new XElement(ns + "dchiNNT", orgAddress),
                                new XElement(ns + "phuongXa", "Phường Dịch Vọng Hậu"),
                                new XElement(ns + "maHuyenNNT", "10105"),
                                new XElement(ns + "tenHuyenNNT", "Quận Cầu Giấy"),
                                new XElement(ns + "maTinhNNT", "101"),
                                new XElement(ns + "tenTinhNNT", "Thành phố Hà Nội"),
                                new XElement(ns + "dthoaiNNT", "02437958888"),
                                new XElement(ns + "faxNNT", ""),
                                new XElement(ns + "emailNNT", "ketoan@vinacore.vn")
                            )
                        )
                    ),
                    new XElement(ns + "CTieuTKhaiChinh",
                        new XElement(ns + "tinhTrangKhai", "ChinhThuc"),
                        new XElement(ns + "ct21", scoped.Count == 0 ? "true" : "false"),
                        new XElement(ns + "ct22", lines.Ct22),
                        new XElement(ns + "GiaTriVaThueGTGTHHDVMuaVao",
                            new XElement(ns + "ct23", lines.Ct23),
                            new XElement(ns + "ct24", lines.Ct24)
                        ),
                        new XElement(ns + "ct25", lines.Ct25),
                        new XElement(ns + "HHDVBRaKhongChiuThue",
                            new XElement(ns + "ct26", 0)
                        ),
                        new XElement(ns + "HHDVBRaChiuThueGTGT",
                            new XElement(ns + "ct27", lines.Ct27),
                            new XElement(ns + "ct28", lines.Ct28),
                            new XElement(ns + "HHDVBRaChiuTSuat0",
                                new XElement(ns + "ct29", 0)
                            ),
                            new XElement(ns + "HHDVBRaChiuTSuat5",
                                new XElement(ns + "ct30", 0),
                                new XElement(ns + "ct31", 0)
                            ),
                            new XElement(ns + "HHDVBRaChiuTSuat10",
                                new XElement(ns + "ct32", lines.Ct32),
                                new XElement(ns + "ct33", lines.Ct33)
                            ),
                            new XElement(ns + "HHDVBRaKhongTinhThue",
                                new XElement(ns + "ct32a", 0)
                            )
                        ),
                        new XElement(ns + "TongDThuVaThueGTGTHHDVBRa",
                            new XElement(ns + "ct34", lines.Ct34),
                            new XElement(ns + "ct35", lines.Ct35)
                        ),
                        new XElement(ns + "ct36", lines.Ct36),
                        new XElement(ns + "DieuChinhThueGTGT",
                            new XElement(ns + "ct37", 0),
                            new XElement(ns + "ct38", 0)
                        ),
                        new XElement(ns + "ct39a", 0),
                        new XElement(ns + "ct40a", lines.Ct40),
                        new XElement(ns + "ct40b", 0),
                        new XElement(ns + "ct40", lines.Ct40),
                        new XElement(ns + "ct41", lines.Ct41),
                        new XElement(ns + "ct42", 0),
                        new XElement(ns + "ct43", lines.Ct43)
                    )
                )
            )
        );

        using var ms = new MemoryStream();
        using (var writer = new StreamWriter(ms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: true))
        {
            doc.Save(writer, SaveOptions.None);
        }
        var safePeriod = activePeriod.Replace("/", "-").Replace(" ", "");
        return (ms.ToArray(), $"ToKhai_01GTGT_HTKK_{safePeriod}.xml");
    }

    public static Htkk01GtgtTaxLines ComputeTaxLines(string period, List<AccVatCrossCheckItemDto> scoped)
    {
        var inputs = scoped.Where(x => x.Direction == "input").ToList();
        var outputs = scoped.Where(x => x.Direction == "output").ToList();

        long ct22 = 0; // Thuế GTGT còn được khấu trừ kỳ trước chuyển sang
        long ct23 = RoundVnd(inputs.Sum(x => x.LedgerNetAmount));
        long ct24 = RoundVnd(inputs.Sum(x => x.LedgerVatAmount));
        long ct25 = RoundVnd(inputs.Where(x => !x.ExcludedFromDeduction).Sum(x => x.LedgerVatAmount));

        long ct34 = RoundVnd(outputs.Sum(x => x.LedgerNetAmount));
        long ct35 = RoundVnd(outputs.Sum(x => x.LedgerVatAmount));
        long ct27 = ct34;
        long ct28 = ct35;
        long ct32 = ct34;
        long ct33 = ct35;

        long ct36 = ct35 - ct25;
        long ct40 = Math.Max(0, ct36 - ct22);
        long ct41 = Math.Max(0, (ct25 + ct22) - ct35);
        long ct43 = ct41;

        return new Htkk01GtgtTaxLines(period, ct22, ct23, ct24, ct25, ct27, ct28, ct32, ct33, ct34, ct35, ct36, ct40, ct41, ct43);
    }

    private static object ComputeSummaryMetrics(
        string activePeriod,
        List<AccVatCrossCheckItemDto> scoped,
        List<AccTaxRiskWatchlistDto> watchlist,
        List<AccVatReconcileRunDto> runs,
        List<string> periods)
    {
        var inputs = scoped.Where(x => x.Direction == "input").ToList();
        var outputs = scoped.Where(x => x.Direction == "output").ToList();
        var taxLines = ComputeTaxLines(activePeriod, scoped);

        var inputLedgerVat = inputs.Sum(x => x.LedgerVatAmount);
        var inputCqtVat = inputs.Sum(x => x.CqtVatAmount);
        var inputDeductibleVat = inputs.Where(x => !x.ExcludedFromDeduction).Sum(x => x.LedgerVatAmount);
        var outputLedgerVat = outputs.Sum(x => x.LedgerVatAmount);
        var outputCqtVat = outputs.Sum(x => x.CqtVatAmount);

        var inputVarianceVat = inputs.Sum(x => Math.Abs(x.VarianceAmount));
        var outputVarianceVat = outputs.Sum(x => Math.Abs(x.VarianceAmount));
        var totalVarianceVat = inputVarianceVat + outputVarianceVat;
        var varianceCount = scoped.Count(x => !string.Equals(x.MatchStatus, "Matched", StringComparison.OrdinalIgnoreCase));

        var riskyAll = scoped.Where(x => IsRiskyStatus(x.RiskStatus)).ToList();
        var abscondedAll = scoped.Where(x => string.Equals(x.RiskStatus, RiskAbsconded, StringComparison.OrdinalIgnoreCase)).ToList();
        var riskyInputsUnexcluded = inputs.Where(x => IsRiskyStatus(x.RiskStatus) && !x.ExcludedFromDeduction).ToList();
        var excludedInputs = inputs.Where(x => x.ExcludedFromDeduction).ToList();

        return new
        {
            activePeriod,
            periods,
            kpi = new
            {
                inputCount = inputs.Count,
                inputNetAmount = inputs.Sum(x => x.LedgerNetAmount),
                inputLedgerVat,
                inputCqtVat,
                inputDeductibleVat,
                outputCount = outputs.Count,
                outputNetAmount = outputs.Sum(x => x.LedgerNetAmount),
                outputLedgerVat,
                outputCqtVat,
                inputVarianceVat,
                outputVarianceVat,
                totalVarianceVat,
                varianceCount,
                matchedCount = scoped.Count - varianceCount,
                totalInvoices = scoped.Count,
                riskyInvoiceCount = riskyAll.Count,
                abscondedInvoiceCount = abscondedAll.Count,
                riskyUnexcludedCount = riskyInputsUnexcluded.Count,
                riskyDeductionVatAtRisk = riskyInputsUnexcluded.Sum(x => x.LedgerVatAmount),
                excludedCount = excludedInputs.Count,
                excludedVatAmount = excludedInputs.Sum(x => x.LedgerVatAmount),
                vatPayableCt40 = taxLines.Ct40,
                vatCarryForwardCt43 = taxLines.Ct43,
                watchlistTotal = watchlist.Count,
                watchlistAbsconded = watchlist.Count(w => w.RiskStatus == RiskAbsconded),
                watchlistHighRisk = watchlist.Count(w => w.RiskStatus == RiskHighRisk),
                watchlistStopped = watchlist.Count(w => w.RiskStatus == RiskStopped)
            },
            taxLines,
            watchlist,
            latestRun = runs.FirstOrDefault(r => activePeriod == "all" || r.Period.Equals(activePeriod, StringComparison.OrdinalIgnoreCase)) ?? runs.FirstOrDefault(),
            recentRuns = runs
        };
    }

    private static (string KyKKhai, string TuNgay, string DenNgay) FormatHtkkPeriod(string period)
    {
        var parts = period.Split('-');
        if (parts.Length == 2 && int.TryParse(parts[0], out var y) && int.TryParse(parts[1], out var m) && m >= 1 && m <= 12)
        {
            var lastDay = DateTime.DaysInMonth(y, m);
            return ($"{m:D2}/{y}", $"01/{m:D2}/{y}", $"{lastDay:D2}/{m:D2}/{y}");
        }
        return ("12/2026", "01/12/2026", "31/12/2026");
    }

    private static string NormalizePeriod(string? period) =>
        string.IsNullOrWhiteSpace(period) ? DefaultPeriod : period.Trim();

    private static long RoundVnd(decimal amount) =>
        (long)Math.Round(amount, 0, MidpointRounding.AwayFromZero);

    private async Task<List<AccTaxRiskWatchlistDto>> LoadWatchlistAsync(Guid orgId, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<AccTaxRiskWatchlistDto>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","TaxCode","CompanyName","TaxAuthority","RiskStatus","RiskLabel",
                       "RiskScore","NoticeNo","NoticeDate","Reason","UpdatedAtUtc"
                FROM "AccTaxRiskWatchlist"
                WHERE "OrgId" = @oid
                ORDER BY "RiskScore" DESC, "TaxCode" ASC
                """;
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new AccTaxRiskWatchlistDto(
                    r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                    r.GetString(4), r.GetString(5),
                    Convert.ToInt32(r.GetValue(6), CultureInfo.InvariantCulture),
                    r.GetString(7), r.GetString(8), r.GetString(9), r.GetString(10)));
            }
            return list;
        }, ct);
    }

    private async Task<List<AccVatCrossCheckItemDto>> LoadItemsAsync(Guid orgId, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<AccVatCrossCheckItemDto>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","Period","Direction","AccountCode","InvoiceSerial","InvoiceNo","InvoiceDate",
                       "PartnerTaxCode","PartnerName","VatRate","LedgerNetAmount","LedgerVatAmount",
                       "CqtNetAmount","CqtVatAmount","VarianceAmount","MatchStatus","CqtStatus",
                       "RiskStatus","RiskLabel","RiskNoticeRef","RiskReason","DeductionStatus",
                       "ExcludedFromDeduction","ExcludedReason","ExcludedAtUtc","ExcludedBy",
                       "AuditHistoryJson","UpdatedAtUtc"
                FROM "AccVatCrossCheckItems"
                WHERE "OrgId" = @oid
                ORDER BY "Period" DESC, "Direction" ASC, "InvoiceDate" DESC, "InvoiceNo" DESC
                """;
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(ReadItem(r));
            return list;
        }, ct);
    }

    private async Task<AccVatCrossCheckItemDto?> GetItemAsync(Guid orgId, string id, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","Period","Direction","AccountCode","InvoiceSerial","InvoiceNo","InvoiceDate",
                       "PartnerTaxCode","PartnerName","VatRate","LedgerNetAmount","LedgerVatAmount",
                       "CqtNetAmount","CqtVatAmount","VarianceAmount","MatchStatus","CqtStatus",
                       "RiskStatus","RiskLabel","RiskNoticeRef","RiskReason","DeductionStatus",
                       "ExcludedFromDeduction","ExcludedReason","ExcludedAtUtc","ExcludedBy",
                       "AuditHistoryJson","UpdatedAtUtc"
                FROM "AccVatCrossCheckItems"
                WHERE "Id" = @id AND "OrgId" = @oid
                """;
            VinaDbUtil.AddParameter(cmd, "@id", id);
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? ReadItem(r) : null;
        }, ct);
    }

    private async Task<List<AccVatReconcileRunDto>> LoadRunsAsync(Guid orgId, int take, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<AccVatReconcileRunDto>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","Period","TotalInvoices","MatchedCount","VarianceCount","RiskyInvoiceCount",
                       "AbscondedCount","ExcludedCount","InputLedgerVat","InputCqtVat","InputDeductibleVat",
                       "OutputLedgerVat","OutputCqtVat","TotalVarianceVat","RiskyVatAtRisk",
                       "VatPayableCt40","VatCarryForwardCt43","Sha256Hash","Actor","Note","ExecutedAtUtc"
                FROM "AccVatReconcileRuns"
                WHERE "OrgId" = @oid
                ORDER BY "ExecutedAtUtc" DESC
                LIMIT @lim
                """;
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            VinaDbUtil.AddParameter(cmd, "@lim", take);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new AccVatReconcileRunDto(
                    Id: r.GetString(0),
                    Period: r.GetString(1),
                    TotalInvoices: Convert.ToInt32(r.GetValue(2), CultureInfo.InvariantCulture),
                    MatchedCount: Convert.ToInt32(r.GetValue(3), CultureInfo.InvariantCulture),
                    VarianceCount: Convert.ToInt32(r.GetValue(4), CultureInfo.InvariantCulture),
                    RiskyInvoiceCount: Convert.ToInt32(r.GetValue(5), CultureInfo.InvariantCulture),
                    AbscondedCount: Convert.ToInt32(r.GetValue(6), CultureInfo.InvariantCulture),
                    ExcludedCount: Convert.ToInt32(r.GetValue(7), CultureInfo.InvariantCulture),
                    InputLedgerVat: Convert.ToDecimal(r.GetValue(8), CultureInfo.InvariantCulture),
                    InputCqtVat: Convert.ToDecimal(r.GetValue(9), CultureInfo.InvariantCulture),
                    InputDeductibleVat: Convert.ToDecimal(r.GetValue(10), CultureInfo.InvariantCulture),
                    OutputLedgerVat: Convert.ToDecimal(r.GetValue(11), CultureInfo.InvariantCulture),
                    OutputCqtVat: Convert.ToDecimal(r.GetValue(12), CultureInfo.InvariantCulture),
                    TotalVarianceVat: Convert.ToDecimal(r.GetValue(13), CultureInfo.InvariantCulture),
                    RiskyVatAtRisk: Convert.ToDecimal(r.GetValue(14), CultureInfo.InvariantCulture),
                    VatPayableCt40: Convert.ToDecimal(r.GetValue(15), CultureInfo.InvariantCulture),
                    VatCarryForwardCt43: Convert.ToDecimal(r.GetValue(16), CultureInfo.InvariantCulture),
                    Sha256Hash: r.GetString(17),
                    Actor: r.GetString(18),
                    Note: r.GetString(19),
                    ExecutedAtUtc: r.GetString(20)));
            }
            return list;
        }, ct);
    }

    private static async Task InsertWatchlistAsync(
        DbConnection conn, string oid, string id, string taxCode, string companyName, string taxAuthority,
        string riskStatus, string riskLabel, int riskScore, string noticeNo, string noticeDate, string reason,
        string updatedAt, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "AccTaxRiskWatchlist"
            ("Id","OrgId","TaxCode","CompanyName","TaxAuthority","RiskStatus","RiskLabel",
             "RiskScore","NoticeNo","NoticeDate","Reason","UpdatedAtUtc")
            VALUES (@id,@oid,@mst,@cn,@ta,@rs,@rl,@sc,@nn,@nd,@re,@up)
            """;
        VinaDbUtil.AddParameter(cmd, "@id", id);
        VinaDbUtil.AddParameter(cmd, "@oid", oid);
        VinaDbUtil.AddParameter(cmd, "@mst", taxCode);
        VinaDbUtil.AddParameter(cmd, "@cn", companyName);
        VinaDbUtil.AddParameter(cmd, "@ta", taxAuthority);
        VinaDbUtil.AddParameter(cmd, "@rs", riskStatus);
        VinaDbUtil.AddParameter(cmd, "@rl", riskLabel);
        VinaDbUtil.AddParameter(cmd, "@sc", riskScore);
        VinaDbUtil.AddParameter(cmd, "@nn", noticeNo);
        VinaDbUtil.AddParameter(cmd, "@nd", noticeDate);
        VinaDbUtil.AddParameter(cmd, "@re", reason);
        VinaDbUtil.AddParameter(cmd, "@up", updatedAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertItemAsync(
        DbConnection conn, string oid, string id, string period, string direction, string accountCode,
        string invoiceSerial, string invoiceNo, string invoiceDate, string partnerTaxCode, string partnerName,
        decimal vatRate, decimal ledgerNet, decimal ledgerVat, decimal cqtNet, decimal cqtVat, decimal variance,
        string matchStatus, string cqtStatus, string riskStatus, string riskLabel, string riskRef, string riskReason,
        string deductionStatus, bool excluded, string excludedReason, string? excludedAt, string? excludedBy,
        string auditJson, string updatedAt, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "AccVatCrossCheckItems"
            ("Id","OrgId","Period","Direction","AccountCode","InvoiceSerial","InvoiceNo","InvoiceDate",
             "PartnerTaxCode","PartnerName","VatRate","LedgerNetAmount","LedgerVatAmount",
             "CqtNetAmount","CqtVatAmount","VarianceAmount","MatchStatus","CqtStatus",
             "RiskStatus","RiskLabel","RiskNoticeRef","RiskReason","DeductionStatus",
             "ExcludedFromDeduction","ExcludedReason","ExcludedAtUtc","ExcludedBy",
             "AuditHistoryJson","UpdatedAtUtc")
            VALUES
            (@id,@oid,@per,@dir,@ac,@ser,@no,@dt,
             @mst,@pn,@vr,@ln,@lv,
             @cn,@cv,@var,@ms,@cs,
             @rs,@rl,@rn,@rr,@ds,
             @ex,@er,@eat,@eby,
             @aud,@up)
            """;
        VinaDbUtil.AddParameter(cmd, "@id", id);
        VinaDbUtil.AddParameter(cmd, "@oid", oid);
        VinaDbUtil.AddParameter(cmd, "@per", period);
        VinaDbUtil.AddParameter(cmd, "@dir", direction);
        VinaDbUtil.AddParameter(cmd, "@ac", accountCode);
        VinaDbUtil.AddParameter(cmd, "@ser", invoiceSerial);
        VinaDbUtil.AddParameter(cmd, "@no", invoiceNo);
        VinaDbUtil.AddParameter(cmd, "@dt", invoiceDate);
        VinaDbUtil.AddParameter(cmd, "@mst", partnerTaxCode);
        VinaDbUtil.AddParameter(cmd, "@pn", partnerName);
        VinaDbUtil.AddParameter(cmd, "@vr", vatRate);
        VinaDbUtil.AddParameter(cmd, "@ln", ledgerNet);
        VinaDbUtil.AddParameter(cmd, "@lv", ledgerVat);
        VinaDbUtil.AddParameter(cmd, "@cn", cqtNet);
        VinaDbUtil.AddParameter(cmd, "@cv", cqtVat);
        VinaDbUtil.AddParameter(cmd, "@var", variance);
        VinaDbUtil.AddParameter(cmd, "@ms", matchStatus);
        VinaDbUtil.AddParameter(cmd, "@cs", cqtStatus);
        VinaDbUtil.AddParameter(cmd, "@rs", riskStatus);
        VinaDbUtil.AddParameter(cmd, "@rl", riskLabel);
        VinaDbUtil.AddParameter(cmd, "@rn", riskRef);
        VinaDbUtil.AddParameter(cmd, "@rr", riskReason);
        VinaDbUtil.AddParameter(cmd, "@ds", deductionStatus);
        VinaDbUtil.AddParameter(cmd, "@ex", excluded ? 1 : 0);
        VinaDbUtil.AddParameter(cmd, "@er", excludedReason);
        VinaDbUtil.AddParameter(cmd, "@eat", excludedAt);
        VinaDbUtil.AddParameter(cmd, "@eby", excludedBy);
        VinaDbUtil.AddParameter(cmd, "@aud", auditJson);
        VinaDbUtil.AddParameter(cmd, "@up", updatedAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static AccVatCrossCheckItemDto ReadItem(DbDataReader r)
    {
        var audJson = r.IsDBNull(26) ? "[]" : r.GetString(26);
        List<VatAuditEntry> audit;
        try { audit = JsonSerializer.Deserialize<List<VatAuditEntry>>(audJson, JsonOpts) ?? []; }
        catch { audit = []; }

        return new AccVatCrossCheckItemDto(
            Id: r.GetString(0),
            Period: r.GetString(1),
            Direction: r.GetString(2),
            AccountCode: r.GetString(3),
            InvoiceSerial: r.GetString(4),
            InvoiceNo: r.GetString(5),
            InvoiceDate: r.GetString(6),
            PartnerTaxCode: r.GetString(7),
            PartnerName: r.GetString(8),
            VatRate: Convert.ToDecimal(r.GetValue(9), CultureInfo.InvariantCulture),
            LedgerNetAmount: Convert.ToDecimal(r.GetValue(10), CultureInfo.InvariantCulture),
            LedgerVatAmount: Convert.ToDecimal(r.GetValue(11), CultureInfo.InvariantCulture),
            CqtNetAmount: Convert.ToDecimal(r.GetValue(12), CultureInfo.InvariantCulture),
            CqtVatAmount: Convert.ToDecimal(r.GetValue(13), CultureInfo.InvariantCulture),
            VarianceAmount: Convert.ToDecimal(r.GetValue(14), CultureInfo.InvariantCulture),
            MatchStatus: r.GetString(15),
            CqtStatus: r.GetString(16),
            RiskStatus: r.GetString(17),
            RiskLabel: r.GetString(18),
            RiskNoticeRef: r.GetString(19),
            RiskReason: r.GetString(20),
            DeductionStatus: r.GetString(21),
            ExcludedFromDeduction: Convert.ToInt32(r.GetValue(22), CultureInfo.InvariantCulture) != 0,
            ExcludedReason: r.IsDBNull(23) ? "" : r.GetString(23),
            ExcludedAtUtc: r.IsDBNull(24) ? null : r.GetString(24),
            ExcludedBy: r.IsDBNull(25) ? null : r.GetString(25),
            AuditHistory: audit,
            UpdatedAtUtc: r.GetString(27));
    }

    public ValueTask DisposeAsync() => _pool.DisposeAsync();
}
