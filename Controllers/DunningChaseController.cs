using System.Data.Common;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using VinaCore.Core.Data;

namespace MiniAccounting.Controllers;

/// <summary>
/// Động cơ Nhắc nợ Tự động Đa cấp &amp; VietQR Overdue Chase (AR 131 / AP 331) cho MiniAccounting.
/// Tự khởi tạo bảng ADO.NET <c>AccDunningSchedules</c> và <c>AccDunningHistory</c> trên cả SQLite và PostgreSQL.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/dunning-chase")]
[Produces("application/json")]
public sealed class DunningChaseController : ControllerBase
{
    private readonly DunningChaseStore _store;
    private readonly ITenantContext _tenant;
    private readonly AppDbContext _db;

    public DunningChaseController(DunningChaseStore store, ITenantContext tenant, AppDbContext db)
    {
        _store = store;
        _tenant = tenant;
        _db = db;
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? bucket,
        [FromQuery] string? stage,
        [FromQuery] string? accountType,
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var data = await _store.ListAsync(_tenant.OrgId, bucket, stage, accountType, status, search, ct);
        return Ok(data);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDunningChaseRequest body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.PartnerName) || string.IsNullOrWhiteSpace(body.InvoiceNo))
            return BadRequest(new { error = "Vui lòng nhập Tên đối tác và Số hóa đơn / chứng từ công nợ." });
        if (body.RemainingAmount <= 0)
            return BadRequest(new { error = "Số dư công nợ cần nhắc phải lớn hơn 0." });

        if (string.IsNullOrWhiteSpace(body.BankAccountNo))
        {
            // Khách quét mã là chuyển tiền thật: chỉ dùng tài khoản đã khai, không có thì dừng.
            var bank = await _db.BankAccounts.AsNoTracking()
                .Where(b => b.IsActive && b.AccountKind == "Bank" && b.AccountNumber != "")
                .OrderByDescending(b => b.IsDefault).ThenBy(b => b.Id).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(bank?.VietQrBin))
                return BadRequest(new { error = "Chưa khai tài khoản ngân hàng nhận tiền (kèm mã BIN VietQR) ở Sổ Quỹ & Ngân hàng, không thể tạo mã VietQR." });
            body = body with { BankBin = bank.VietQrBin, BankAccountNo = bank.AccountNumber, BankAccountName = bank.AccountHolder };
        }

        var actor = ResolveActor();
        var created = await _store.CreateAsync(_tenant.OrgId, body, actor, ct);
        return Created($"/api/v1/dunning-chase/{created.Id}", created);
    }

    [HttpPost("{id}/send-reminder")]
    public async Task<IActionResult> SendReminder(
        string id,
        [FromBody] SendDunningReminderRequest? body,
        CancellationToken ct)
    {
        var actor = string.IsNullOrWhiteSpace(body?.Actor) ? ResolveActor() : body!.Actor!.Trim();
        var result = await _store.SendReminderAsync(_tenant.OrgId, id, body, actor, ct);
        if (result is null)
            return NotFound(new { error = "Không tìm thấy hồ sơ nhắc nợ công nợ." });
        return Ok(result);
    }

    [HttpPost("batch-chase")]
    public async Task<IActionResult> BatchChase([FromBody] BatchDunningChaseRequest? body, CancellationToken ct)
    {
        var actor = string.IsNullOrWhiteSpace(body?.Actor) ? ResolveActor() : body!.Actor!.Trim();
        var ids = body?.Ids?.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        var result = await _store.BatchChaseAsync(_tenant.OrgId, ids, body?.Channel, body?.Note, actor, ct);
        return Ok(result);
    }

    private string ResolveActor()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return User.Identity?.Name
                ?? User.FindFirstValue("name")
                ?? User.FindFirstValue("email")
                ?? "Kế toán công nợ";
        }
        return "Kế toán công nợ (API)";
    }
}

public sealed record CreateDunningChaseRequest(
    string? AccountType,
    string? AccountCode,
    string? PartnerCode,
    string PartnerName,
    string? TaxCode,
    string? ContactEmail,
    string? ContactPhone,
    string InvoiceNo,
    decimal? OriginalAmount,
    decimal RemainingAmount,
    string? DueDate,
    int? DaysOverdue,
    string? EscalationStage,
    string? Channel,
    string? BankBin,
    string? BankAccountNo,
    string? BankAccountName,
    string? Notes);

public sealed record SendDunningReminderRequest(
    string? Channel = null,
    string? Note = null,
    string? Actor = null,
    string? BankBin = null,
    string? BankAccountNo = null,
    string? BankAccountName = null);

public sealed record BatchDunningChaseRequest(
    List<string>? Ids = null,
    string? Channel = null,
    string? Note = null,
    string? Actor = null);

public sealed record DunningAuditEntry(
    string Id,
    string ActionLabel,
    string Actor,
    string ActorRole,
    string Timestamp,
    string Note,
    Dictionary<string, object?> Before,
    Dictionary<string, object?> After);

public sealed record AccDunningScheduleDto(
    string Id,
    string AccountCode,
    string AccountType,
    string PartnerCode,
    string PartnerName,
    string TaxCode,
    string ContactEmail,
    string ContactPhone,
    string InvoiceNo,
    decimal OriginalAmount,
    decimal RemainingAmount,
    string DueDate,
    int DaysOverdue,
    string AgingBucket,
    int StageLevel,
    string EscalationStage,
    string Channel,
    string Status,
    int ReminderCount,
    string BankBin,
    string BankAccountNo,
    string BankAccountName,
    string VietQrUrl,
    string? LastRemindedAtUtc,
    string NextFollowUpDate,
    string Notes,
    List<DunningAuditEntry> AuditHistory,
    string CreatedAtUtc,
    string UpdatedAtUtc);

public sealed record AccDunningHistoryDto(
    string Id,
    string ScheduleId,
    string InvoiceNo,
    string PartnerName,
    string Channel,
    string StageFrom,
    string StageTo,
    string VietQrUrl,
    string ProviderRef,
    string MessageSummary,
    string DeliveryStatus,
    string Actor,
    string SentAtUtc);

public sealed class DunningChaseStore : IAsyncDisposable
{
    public const string Stage1 = "Nhắc nhẹ trước hạn";
    public const string Stage2 = "Nhắc lần 1 + VietQR";
    public const string Stage3 = "Cảnh báo quá hạn lần 2";
    public const string Stage4 = "Chuyển thu hồi công nợ";

    public const string Bucket1To7 = "Quá hạn 1–7 ngày";
    public const string Bucket8To15 = "8–15 ngày";
    public const string Bucket16To30 = "16–30 ngày";
    public const string BucketOver30 = ">30 ngày";

    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly VinaDbConnectionPool _pool;
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private readonly SemaphoreSlim _seedGate = new(1, 1);
    private bool _schemaReady;

    public DunningChaseStore(string connectionString)
    {
        _pool = new VinaDbConnectionPool(connectionString);
    }

    public static string ComputeAgingBucket(int daysOverdue) => daysOverdue switch
    {
        <= 7 => Bucket1To7,
        <= 15 => Bucket8To15,
        <= 30 => Bucket16To30,
        _ => BucketOver30
    };

    public static int StageToLevel(string? stage) => (stage ?? "").Trim() switch
    {
        Stage1 => 1,
        Stage2 => 2,
        Stage3 => 3,
        Stage4 => 4,
        _ => 1
    };

    public static string LevelToStage(int level) => level switch
    {
        <= 1 => Stage1,
        2 => Stage2,
        3 => Stage3,
        _ => Stage4
    };

    public static string BuildVietQrUrl(string bankBin, string accountNo, decimal amount, string invoiceNo, string partnerCode, string accountName)
    {
        if (string.IsNullOrWhiteSpace(bankBin) || string.IsNullOrWhiteSpace(accountNo)) return "";
        var bin = bankBin.Trim();
        var acc = accountNo.Trim();
        var amt = Math.Max(0, (long)Math.Round(amount, 0, MidpointRounding.AwayFromZero));
        var addInfo = Uri.EscapeDataString($"TT CONG NO {invoiceNo} {partnerCode}".Trim());
        var accName = Uri.EscapeDataString((accountName ?? "").Trim());
        return $"https://img.vietqr.io/image/{bin}-{acc}-compact2.png?amount={amt}&addInfo={addInfo}&accountName={accName}";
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
                      CREATE TABLE IF NOT EXISTS "AccDunningSchedules" (
                          "Id" VARCHAR(64) PRIMARY KEY,
                          "OrgId" VARCHAR(64) NOT NULL,
                          "AccountCode" VARCHAR(20) NOT NULL,
                          "AccountType" VARCHAR(16) NOT NULL,
                          "PartnerCode" VARCHAR(40) NOT NULL,
                          "PartnerName" VARCHAR(240) NOT NULL,
                          "TaxCode" VARCHAR(32) NOT NULL,
                          "ContactEmail" VARCHAR(160) NOT NULL,
                          "ContactPhone" VARCHAR(32) NOT NULL,
                          "InvoiceNo" VARCHAR(64) NOT NULL,
                          "OriginalAmount" NUMERIC(18,2) NOT NULL,
                          "RemainingAmount" NUMERIC(18,2) NOT NULL,
                          "DueDate" VARCHAR(16) NOT NULL,
                          "DaysOverdue" INTEGER NOT NULL DEFAULT 0,
                          "AgingBucket" VARCHAR(40) NOT NULL,
                          "StageLevel" INTEGER NOT NULL DEFAULT 1,
                          "EscalationStage" VARCHAR(80) NOT NULL,
                          "Channel" VARCHAR(64) NOT NULL,
                          "Status" VARCHAR(32) NOT NULL,
                          "ReminderCount" INTEGER NOT NULL DEFAULT 0,
                          "BankBin" VARCHAR(20) NOT NULL,
                          "BankAccountNo" VARCHAR(40) NOT NULL,
                          "BankAccountName" VARCHAR(160) NOT NULL,
                          "VietQrUrl" TEXT NOT NULL,
                          "LastRemindedAtUtc" VARCHAR(64) NULL,
                          "NextFollowUpDate" VARCHAR(16) NOT NULL,
                          "Notes" TEXT NOT NULL,
                          "AuditHistoryJson" TEXT NOT NULL,
                          "CreatedAtUtc" VARCHAR(64) NOT NULL,
                          "UpdatedAtUtc" VARCHAR(64) NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccDunningSchedules_Org"
                          ON "AccDunningSchedules" ("OrgId", "AgingBucket", "StageLevel");

                      CREATE TABLE IF NOT EXISTS "AccDunningHistory" (
                          "Id" VARCHAR(64) PRIMARY KEY,
                          "OrgId" VARCHAR(64) NOT NULL,
                          "ScheduleId" VARCHAR(64) NOT NULL,
                          "InvoiceNo" VARCHAR(64) NOT NULL,
                          "PartnerName" VARCHAR(240) NOT NULL,
                          "Channel" VARCHAR(64) NOT NULL,
                          "StageFrom" VARCHAR(80) NOT NULL,
                          "StageTo" VARCHAR(80) NOT NULL,
                          "VietQrUrl" TEXT NOT NULL,
                          "ProviderRef" VARCHAR(80) NOT NULL,
                          "MessageSummary" TEXT NOT NULL,
                          "DeliveryStatus" VARCHAR(32) NOT NULL,
                          "Actor" VARCHAR(120) NOT NULL,
                          "SentAtUtc" VARCHAR(64) NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccDunningHistory_Org"
                          ON "AccDunningHistory" ("OrgId", "SentAtUtc");
                      """
                    : """
                      CREATE TABLE IF NOT EXISTS "AccDunningSchedules" (
                          "Id" TEXT PRIMARY KEY,
                          "OrgId" TEXT NOT NULL,
                          "AccountCode" TEXT NOT NULL,
                          "AccountType" TEXT NOT NULL,
                          "PartnerCode" TEXT NOT NULL,
                          "PartnerName" TEXT NOT NULL,
                          "TaxCode" TEXT NOT NULL,
                          "ContactEmail" TEXT NOT NULL,
                          "ContactPhone" TEXT NOT NULL,
                          "InvoiceNo" TEXT NOT NULL,
                          "OriginalAmount" REAL NOT NULL,
                          "RemainingAmount" REAL NOT NULL,
                          "DueDate" TEXT NOT NULL,
                          "DaysOverdue" INTEGER NOT NULL DEFAULT 0,
                          "AgingBucket" TEXT NOT NULL,
                          "StageLevel" INTEGER NOT NULL DEFAULT 1,
                          "EscalationStage" TEXT NOT NULL,
                          "Channel" TEXT NOT NULL,
                          "Status" TEXT NOT NULL,
                          "ReminderCount" INTEGER NOT NULL DEFAULT 0,
                          "BankBin" TEXT NOT NULL,
                          "BankAccountNo" TEXT NOT NULL,
                          "BankAccountName" TEXT NOT NULL,
                          "VietQrUrl" TEXT NOT NULL,
                          "LastRemindedAtUtc" TEXT NULL,
                          "NextFollowUpDate" TEXT NOT NULL,
                          "Notes" TEXT NOT NULL,
                          "AuditHistoryJson" TEXT NOT NULL,
                          "CreatedAtUtc" TEXT NOT NULL,
                          "UpdatedAtUtc" TEXT NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccDunningSchedules_Org"
                          ON "AccDunningSchedules" ("OrgId", "AgingBucket", "StageLevel");

                      CREATE TABLE IF NOT EXISTS "AccDunningHistory" (
                          "Id" TEXT PRIMARY KEY,
                          "OrgId" TEXT NOT NULL,
                          "ScheduleId" TEXT NOT NULL,
                          "InvoiceNo" TEXT NOT NULL,
                          "PartnerName" TEXT NOT NULL,
                          "Channel" TEXT NOT NULL,
                          "StageFrom" TEXT NOT NULL,
                          "StageTo" TEXT NOT NULL,
                          "VietQrUrl" TEXT NOT NULL,
                          "ProviderRef" TEXT NOT NULL,
                          "MessageSummary" TEXT NOT NULL,
                          "DeliveryStatus" TEXT NOT NULL,
                          "Actor" TEXT NOT NULL,
                          "SentAtUtc" TEXT NOT NULL
                      );
                      CREATE INDEX IF NOT EXISTS "IX_AccDunningHistory_Org"
                          ON "AccDunningHistory" ("OrgId", "SentAtUtc");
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
        // Hồ sơ nợ mẫu chỉ dành cho tổ chức demo: tổ chức thật không được thấy khoản nợ bịa.
        if (orgId != TenantContext.DefaultOrgId || !Seeder.DemoSeedAllowed()) return;
        var oid = orgId.ToString("D");

        await _seedGate.WaitAsync(ct);
        try
        {
            await _pool.ExecuteAsync(async conn =>
            {
                await using var check = conn.CreateCommand();
                check.CommandText = """SELECT COUNT(1) FROM "AccDunningSchedules" WHERE "OrgId" = @oid""";
                VinaDbUtil.AddParameter(check, "@oid", oid);
                var count = Convert.ToInt64(await check.ExecuteScalarAsync(ct));
                if (count > 0) return;

                var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
                var nowIso = DateTimeOffset.UtcNow.ToString("O");
                var bankBin = "970415"; // VietinBank
                var bankAcc = "113002898989";
                var bankName = "CONG TY TNHH VINACORE ACCOUNTING";

                var seeds = new[]
                {
                    // Quá hạn 1–7 ngày
                    ("131", "AR", "KH-FPT01", "Công ty CP Hệ thống Thông tin FPT (FPT IS)", "0104128565", "ap@fis.com.vn", "02435626000", "HD-2026-0812", 88_000_000m, 48_000_000m, 3, 1, "Email Brevo", "Open", 0, "Khách đã thanh toán đợt 1 (40 triệu), nhắc nhẹ phần còn lại"),
                    ("131", "AR", "KH-CMC02", "Công ty CP Tập đoàn Công nghệ CMC", "0100244112", "finance@cmc.com.vn", "02437958668", "HD-2026-0815", 32_450_000m, 32_450_000m, 5, 1, "Zalo ZNS", "Open", 0, "Đã gửi đối chiếu công nợ kỳ tháng hiện tại"),
                    ("331", "AP", "NCC-VNP01", "Tổng Công ty Dịch vụ Viễn thông VNPT VinaPhone", "0106869738", "cskh@vnpt.vn", "18001091", "PN-2026-0411", 16_800_000m, 16_800_000m, 6, 1, "Email Brevo", "Open", 0, "Khoản phải trả cước kênh truyền — chờ duyệt lệnh chi"),

                    // 8–15 ngày
                    ("131", "AR", "KH-MWG03", "Công ty CP Đầu tư Thế Giới Di Động", "0306731335", "ketoan@mwg.vn", "02838125960", "HD-2026-0788", 125_000_000m, 75_000_000m, 10, 2, "Email Brevo + Zalo ZNS", "Reminded", 1, "Đã gửi nhắc lần 1 kèm mã VietQR NAPAS 247"),
                    ("131", "AR", "KH-PNJ04", "Công ty CP Vàng bạc Đá quý Phú Nhuận (PNJ)", "0300521758", "payable@pnj.com.vn", "02839951703", "HD-2026-0779", 54_600_000m, 54_600_000m, 12, 2, "Email Brevo + Zalo ZNS", "Reminded", 1, "Phòng kế toán đối tác hẹn thanh toán trong tuần"),
                    ("131", "AR", "KH-VNM05", "Công ty CP Sữa Việt Nam (Vinamilk)", "0300588569", "ap@vinamilk.com.vn", "02854155555", "HD-2026-0770", 68_200_000m, 68_200_000m, 14, 2, "Zalo ZNS", "Reminded", 1, "Chờ xác nhận biên bản nghiệm thu bản cứng"),

                    // 16–30 ngày
                    ("131", "AR", "KH-GMD06", "Công ty CP Gemadept Logistics", "0301116791", "accounting@gemadept.com.vn", "02838236236", "HD-2026-0731", 94_500_000m, 94_500_000m, 19, 3, "Email Brevo + Zalo ZNS", "Reminded", 2, "Quá hạn đợt 2 — gửi cảnh báo kèm bảng kê tuổi nợ 131"),
                    ("131", "AR", "KH-HPG07", "Công ty TNHH Ống thép Hòa Phát", "0100109108", "ketoan@hoaphat.com.vn", "02462848666", "HD-2026-0718", 142_000_000m, 112_000_000m, 23, 3, "Email Brevo + Zalo ZNS", "Reminded", 2, "Cần Kế toán trưởng ký công văn đối chiếu công nợ"),
                    ("331", "AP", "NCC-VTL02", "Tổng Công ty CP Công trình Viettel", "0104753865", "billing@viettelconstruction.com.vn", "1900989868", "PN-2026-0364", 41_250_000m, 41_250_000m, 27, 3, "Email Brevo", "Reminded", 2, "Khoản phải trả bảo trì hạ tầng — đang đối soát hóa đơn TT78"),

                    // >30 ngày
                    ("131", "AR", "KH-CTD08", "Công ty CP Xây dựng Coteccons", "0303443233", "acct@coteccons.vn", "02835142255", "HD-2026-0642", 215_000_000m, 165_000_000m, 38, 4, "Email + ZNS + Thu hồi", "Escalated", 3, "Đã chuyển bộ phận pháp chế & thu hồi công nợ quá hạn >30 ngày"),
                    ("131", "AR", "KH-NVL09", "Công ty CP Tập đoàn Đầu tư Địa ốc Nova", "0301444753", "ap@novaland.com.vn", "1900636666", "HD-2026-0611", 184_000_000m, 184_000_000m, 47, 4, "Email + ZNS + Thu hồi", "Escalated", 4, "Đề xuất tạm ngưng hạn mức tín dụng & trích lập dự phòng TK 2293"),
                    ("131", "AR", "KH-HBC10", "Công ty CP Tập đoàn Xây dựng Hòa Bình", "0302158498", "finance@hbcg.vn", "02839325030", "HD-2026-0595", 96_800_000m, 96_800_000m, 54, 4, "Email + ZNS + Thu hồi", "Escalated", 3, "Đang thương lượng lộ trình trả góp 3 đợt có bảo lãnh")
                };

                foreach (var s in seeds)
                {
                    var id = Guid.NewGuid().ToString("D");
                    var dueDate = today.AddDays(-s.Item11).ToString("yyyy-MM-dd");
                    var bucket = ComputeAgingBucket(s.Item11);
                    var stage = LevelToStage(s.Item12);
                    var qrUrl = BuildVietQrUrl(bankBin, bankAcc, s.Item10, s.Item8, s.Item3, bankName);
                    var lastRem = s.Item15 > 0 ? DateTimeOffset.UtcNow.AddDays(-Math.Min(s.Item11, 3)).ToString("O") : null;
                    var nextFollow = today.AddDays(s.Item12 >= 4 ? 1 : 3).ToString("yyyy-MM-dd");

                    var audit = new List<DunningAuditEntry>
                    {
                        new(
                            Id: $"daud_{Guid.NewGuid():N}"[..16],
                            ActionLabel: "Đồng bộ tuổi nợ 131/331",
                            Actor: "Hệ thống Quét Tuổi nợ",
                            ActorRole: "System",
                            Timestamp: DateTimeOffset.UtcNow.AddDays(-Math.Max(1, s.Item11 - 1)).ToString("O"),
                            Note: $"Phân nhóm {bucket} · Cấp độ {stage}",
                            Before: new Dictionary<string, object?> { ["status"] = "Current", ["stageLevel"] = 0 },
                            After: new Dictionary<string, object?>
                            {
                                ["invoiceNo"] = s.Item8,
                                ["remainingAmount"] = s.Item10,
                                ["daysOverdue"] = s.Item11,
                                ["agingBucket"] = bucket,
                                ["escalationStage"] = stage,
                                ["status"] = s.Item14,
                                ["reminderCount"] = s.Item15
                            })
                    };

                    await InsertScheduleAsync(conn, oid, id, s.Item1, s.Item2, s.Item3, s.Item4, s.Item5, s.Item6, s.Item7,
                        s.Item8, s.Item9, s.Item10, dueDate, s.Item11, bucket, s.Item12, stage, s.Item13, s.Item14,
                        s.Item15, bankBin, bankAcc, bankName, qrUrl, lastRem, nextFollow, s.Item16,
                        JsonSerializer.Serialize(audit, JsonOpts), nowIso, nowIso, ct);

                    if (s.Item15 > 0)
                    {
                        var histId = Guid.NewGuid().ToString("D");
                        var prevStage = LevelToStage(Math.Max(1, s.Item12 - 1));
                        var providerPrefix = s.Item13.Contains("ZNS", StringComparison.OrdinalIgnoreCase) ? "ZNS" : "BREVO";
                        var providerRef = $"{providerPrefix}-{today:yyyyMMdd}-{s.Item3}";
                        var summary = $"Đã gửi thông báo [{stage}] kèm mã VietQR {s.Item10:N0}đ cho {s.Item4} ({s.Item8}).";
                        await InsertHistoryAsync(conn, oid, histId, id, s.Item8, s.Item4, s.Item13, prevStage, stage,
                            qrUrl, providerRef, summary, "Delivered", "Trần Thu Hà (Kế toán công nợ)", lastRem!, ct);
                    }
                }
            }, ct);
        }
        finally
        {
            _seedGate.Release();
        }
    }

    public async Task<object> ListAsync(
        Guid orgId,
        string? bucket,
        string? stage,
        string? accountType,
        string? status,
        string? search,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var all = await LoadAllSchedulesAsync(orgId, ct);
        var history = await LoadHistoryAsync(orgId, 60, ct);

        IEnumerable<AccDunningScheduleDto> filtered = all;
        if (!string.IsNullOrWhiteSpace(bucket) && !bucket.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.AgingBucket.Equals(bucket.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(stage) && !stage.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.EscalationStage.Equals(stage.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(accountType) && !accountType.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.AccountType.Equals(accountType.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            filtered = filtered.Where(x => x.Status.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            filtered = filtered.Where(x =>
                x.PartnerName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.PartnerCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.TaxCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.InvoiceNo.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                x.EscalationStage.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        var items = filtered.ToList();
        var over30 = all.Where(x => x.AgingBucket == BucketOver30).ToList();

        return new
        {
            items,
            total = items.Count,
            history,
            kpi = new
            {
                totalAccounts = all.Count,
                totalOverdueAmount = all.Sum(x => x.RemainingAmount),
                arOverdueAmount = all.Where(x => x.AccountType == "AR").Sum(x => x.RemainingAmount),
                apOverdueAmount = all.Where(x => x.AccountType == "AP").Sum(x => x.RemainingAmount),
                over30Count = over30.Count,
                over30Amount = over30.Sum(x => x.RemainingAmount),
                escalatedCount = all.Count(x => x.StageLevel >= 4),
                totalRemindersSent = all.Sum(x => x.ReminderCount)
            },
            buckets = new[]
            {
                new { bucket = Bucket1To7, count = all.Count(x => x.AgingBucket == Bucket1To7), amount = all.Where(x => x.AgingBucket == Bucket1To7).Sum(x => x.RemainingAmount) },
                new { bucket = Bucket8To15, count = all.Count(x => x.AgingBucket == Bucket8To15), amount = all.Where(x => x.AgingBucket == Bucket8To15).Sum(x => x.RemainingAmount) },
                new { bucket = Bucket16To30, count = all.Count(x => x.AgingBucket == Bucket16To30), amount = all.Where(x => x.AgingBucket == Bucket16To30).Sum(x => x.RemainingAmount) },
                new { bucket = BucketOver30, count = all.Count(x => x.AgingBucket == BucketOver30), amount = all.Where(x => x.AgingBucket == BucketOver30).Sum(x => x.RemainingAmount) }
            },
            stages = new[]
            {
                new { level = 1, stage = Stage1, count = all.Count(x => x.StageLevel == 1) },
                new { level = 2, stage = Stage2, count = all.Count(x => x.StageLevel == 2) },
                new { level = 3, stage = Stage3, count = all.Count(x => x.StageLevel == 3) },
                new { level = 4, stage = Stage4, count = all.Count(x => x.StageLevel >= 4) }
            }
        };
    }

    public async Task<AccDunningScheduleDto> CreateAsync(
        Guid orgId,
        CreateDunningChaseRequest body,
        string actor,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var id = Guid.NewGuid().ToString("D");
        var oid = orgId.ToString("D");
        var accType = string.Equals(body.AccountType, "AP", StringComparison.OrdinalIgnoreCase) ? "AP" : "AR";
        var accCode = string.IsNullOrWhiteSpace(body.AccountCode) ? (accType == "AP" ? "331" : "131") : body.AccountCode.Trim();
        var partnerCode = string.IsNullOrWhiteSpace(body.PartnerCode)
            ? $"{(accType == "AP" ? "NCC" : "KH")}-{Random.Shared.Next(1000, 9999)}"
            : body.PartnerCode.Trim().ToUpperInvariant();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        DateOnly dueDateParsed;
        int daysOverdue;
        if (DateOnly.TryParse(body.DueDate, out var parsedDue))
        {
            dueDateParsed = parsedDue;
            daysOverdue = body.DaysOverdue ?? Math.Max(1, today.DayNumber - parsedDue.DayNumber);
        }
        else
        {
            daysOverdue = Math.Max(1, body.DaysOverdue ?? 7);
            dueDateParsed = today.AddDays(-daysOverdue);
        }

        var bucket = ComputeAgingBucket(daysOverdue);
        var level = !string.IsNullOrWhiteSpace(body.EscalationStage)
            ? StageToLevel(body.EscalationStage)
            : (daysOverdue > 30 ? 4 : daysOverdue > 15 ? 3 : daysOverdue > 7 ? 2 : 1);
        var stage = LevelToStage(level);
        var channel = string.IsNullOrWhiteSpace(body.Channel) ? "Email Brevo + Zalo ZNS" : body.Channel.Trim();
        var bankBin = (body.BankBin ?? "").Trim();
        var bankAcc = (body.BankAccountNo ?? "").Trim();
        var bankName = (body.BankAccountName ?? "").Trim();
        var origAmt = body.OriginalAmount.HasValue && body.OriginalAmount.Value >= body.RemainingAmount
            ? body.OriginalAmount.Value
            : body.RemainingAmount;
        var qrUrl = BuildVietQrUrl(bankBin, bankAcc, body.RemainingAmount, body.InvoiceNo.Trim(), partnerCode, bankName);
        var nowIso = DateTimeOffset.UtcNow.ToString("O");
        var nextFollow = today.AddDays(3).ToString("yyyy-MM-dd");

        var audit = new List<DunningAuditEntry>
        {
            new(
                Id: $"daud_{Guid.NewGuid():N}"[..16],
                ActionLabel: "Tạo mới hồ sơ nhắc nợ",
                Actor: actor,
                ActorRole: "ChiefAccountant",
                Timestamp: nowIso,
                Note: $"Đưa hóa đơn {body.InvoiceNo.Trim()} ({accType} {accCode}) vào luồng nhắc nợ tự động",
                Before: new Dictionary<string, object?>(),
                After: new Dictionary<string, object?>
                {
                    ["partnerName"] = body.PartnerName.Trim(),
                    ["invoiceNo"] = body.InvoiceNo.Trim(),
                    ["remainingAmount"] = body.RemainingAmount,
                    ["daysOverdue"] = daysOverdue,
                    ["agingBucket"] = bucket,
                    ["escalationStage"] = stage,
                    ["channel"] = channel,
                    ["status"] = "Open"
                })
        };

        await _pool.ExecuteAsync(conn => InsertScheduleAsync(
            conn, oid, id, accCode, accType, partnerCode, body.PartnerName.Trim(),
            (body.TaxCode ?? "").Trim(),
            (body.ContactEmail ?? "").Trim(),
            (body.ContactPhone ?? "").Trim(),
            body.InvoiceNo.Trim(), origAmt, body.RemainingAmount,
            dueDateParsed.ToString("yyyy-MM-dd"), daysOverdue, bucket, level, stage,
            channel, "Open", 0, bankBin, bankAcc, bankName, qrUrl, null, nextFollow,
            (body.Notes ?? "").Trim(), JsonSerializer.Serialize(audit, JsonOpts), nowIso, nowIso, ct), ct);

        return (await GetScheduleAsync(orgId, id, ct))!;
    }

    public async Task<object?> SendReminderAsync(
        Guid orgId,
        string id,
        SendDunningReminderRequest? body,
        string actor,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var current = await GetScheduleAsync(orgId, id, ct);
        if (current is null) return null;

        var channel = string.IsNullOrWhiteSpace(body?.Channel) ? "Email Brevo + Zalo ZNS" : body!.Channel!.Trim();
        var bankBin = string.IsNullOrWhiteSpace(body?.BankBin) ? current.BankBin : body!.BankBin!.Trim();
        var bankAcc = string.IsNullOrWhiteSpace(body?.BankAccountNo) ? current.BankAccountNo : body!.BankAccountNo!.Trim();
        var bankName = string.IsNullOrWhiteSpace(body?.BankAccountName) ? current.BankAccountName : body!.BankAccountName!.Trim();

        var nextLevel = Math.Min(4, current.StageLevel + 1);
        var nextStage = LevelToStage(nextLevel);
        var nextStatus = nextLevel >= 4 ? "Escalated" : "Reminded";
        var nextReminderCount = current.ReminderCount + 1;
        var qrUrl = BuildVietQrUrl(bankBin, bankAcc, current.RemainingAmount, current.InvoiceNo, current.PartnerCode, bankName);
        var nowIso = DateTimeOffset.UtcNow.ToString("O");
        var nextFollow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7).AddDays(nextLevel >= 4 ? 1 : 3)).ToString("yyyy-MM-dd");

        var providerPrefix = channel.Contains("ZNS", StringComparison.OrdinalIgnoreCase) && channel.Contains("Brevo", StringComparison.OrdinalIgnoreCase)
            ? "BREVO+ZNS"
            : channel.Contains("ZNS", StringComparison.OrdinalIgnoreCase)
                ? "ZNS"
                : "BREVO";
        var providerRef = $"{providerPrefix}-{DateTime.UtcNow:yyyyMMddHHmmss}-{current.PartnerCode}";
        var summary = string.IsNullOrWhiteSpace(body?.Note)
            ? $"[{nextStage}] Gửi nhắc công nợ TK {current.AccountCode} cho {current.PartnerName} — HĐ {current.InvoiceNo}, số tiền {current.RemainingAmount:N0} VNĐ kèm VietQR qua {channel}."
            : body!.Note!.Trim();

        var audit = new List<DunningAuditEntry>(current.AuditHistory);
        audit.Insert(0, new DunningAuditEntry(
            Id: $"daud_{Guid.NewGuid():N}"[..16],
            ActionLabel: $"Gửi nhắc nợ & Leo thang ({channel})",
            Actor: actor,
            ActorRole: "ChiefAccountant",
            Timestamp: nowIso,
            Note: $"Mã vận đơn gửi: {providerRef} · {summary}",
            Before: new Dictionary<string, object?>
            {
                ["escalationStage"] = current.EscalationStage,
                ["stageLevel"] = current.StageLevel,
                ["status"] = current.Status,
                ["reminderCount"] = current.ReminderCount,
                ["channel"] = current.Channel
            },
            After: new Dictionary<string, object?>
            {
                ["escalationStage"] = nextStage,
                ["stageLevel"] = nextLevel,
                ["status"] = nextStatus,
                ["reminderCount"] = nextReminderCount,
                ["channel"] = channel,
                ["vietQrUrl"] = qrUrl
            }));

        var histId = Guid.NewGuid().ToString("D");

        await _pool.ExecuteAsync(async conn =>
        {
            await using var upd = conn.CreateCommand();
            upd.CommandText = """
                UPDATE "AccDunningSchedules"
                SET "StageLevel" = @lvl, "EscalationStage" = @stage, "Channel" = @ch, "Status" = @st,
                    "ReminderCount" = @cnt, "BankBin" = @bin, "BankAccountNo" = @acc, "BankAccountName" = @accName,
                    "VietQrUrl" = @qr, "LastRemindedAtUtc" = @remAt, "NextFollowUpDate" = @nextFollow,
                    "AuditHistoryJson" = @aud, "UpdatedAtUtc" = @up
                WHERE "Id" = @id AND "OrgId" = @oid
                """;
            VinaDbUtil.AddParameter(upd, "@lvl", nextLevel);
            VinaDbUtil.AddParameter(upd, "@stage", nextStage);
            VinaDbUtil.AddParameter(upd, "@ch", channel);
            VinaDbUtil.AddParameter(upd, "@st", nextStatus);
            VinaDbUtil.AddParameter(upd, "@cnt", nextReminderCount);
            VinaDbUtil.AddParameter(upd, "@bin", bankBin);
            VinaDbUtil.AddParameter(upd, "@acc", bankAcc);
            VinaDbUtil.AddParameter(upd, "@accName", bankName);
            VinaDbUtil.AddParameter(upd, "@qr", qrUrl);
            VinaDbUtil.AddParameter(upd, "@remAt", nowIso);
            VinaDbUtil.AddParameter(upd, "@nextFollow", nextFollow);
            VinaDbUtil.AddParameter(upd, "@aud", JsonSerializer.Serialize(audit, JsonOpts));
            VinaDbUtil.AddParameter(upd, "@up", nowIso);
            VinaDbUtil.AddParameter(upd, "@id", id);
            VinaDbUtil.AddParameter(upd, "@oid", orgId.ToString("D"));
            await upd.ExecuteNonQueryAsync(ct);

            await InsertHistoryAsync(conn, orgId.ToString("D"), histId, id, current.InvoiceNo, current.PartnerName,
                channel, current.EscalationStage, nextStage, qrUrl, providerRef, summary, "Sent", actor, nowIso, ct);
        }, ct);

        var updated = (await GetScheduleAsync(orgId, id, ct))!;
        var histEntry = new AccDunningHistoryDto(
            histId, id, current.InvoiceNo, current.PartnerName, channel,
            current.EscalationStage, nextStage, qrUrl, providerRef, summary, "Sent", actor, nowIso);

        return new
        {
            schedule = updated,
            historyEntry = histEntry,
            vietQrUrl = qrUrl,
            providerRef,
            dispatchNote = $"Đã gửi nhắc nợ qua {channel} ({providerRef}) và nâng cấp lên [{nextStage}]."
        };
    }

    public async Task<object> BatchChaseAsync(
        Guid orgId,
        List<string> ids,
        string? channel,
        string? note,
        string actor,
        CancellationToken ct)
    {
        await EnsureSeededAsync(orgId, ct);
        var targets = ids;
        if (targets.Count == 0)
        {
            var all = await LoadAllSchedulesAsync(orgId, ct);
            targets = all.Where(x => x.Status != "Paid").Take(5).Select(x => x.Id).ToList();
        }

        var results = new List<object>();
        int ok = 0, fail = 0;
        foreach (var id in targets)
        {
            var res = await SendReminderAsync(orgId, id, new SendDunningReminderRequest(channel, note, actor), actor, ct);
            if (res is null)
            {
                fail++;
                results.Add(new { id, success = false, error = "Không tìm thấy hồ sơ nhắc nợ." });
            }
            else
            {
                ok++;
                results.Add(new { id, success = true, detail = res });
            }
        }

        return new { processedCount = ok, failedCount = fail, results };
    }

    private async Task<List<AccDunningScheduleDto>> LoadAllSchedulesAsync(Guid orgId, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<AccDunningScheduleDto>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","AccountCode","AccountType","PartnerCode","PartnerName","TaxCode","ContactEmail","ContactPhone",
                       "InvoiceNo","OriginalAmount","RemainingAmount","DueDate","DaysOverdue","AgingBucket","StageLevel",
                       "EscalationStage","Channel","Status","ReminderCount","BankBin","BankAccountNo","BankAccountName",
                       "VietQrUrl","LastRemindedAtUtc","NextFollowUpDate","Notes","AuditHistoryJson","CreatedAtUtc","UpdatedAtUtc"
                FROM "AccDunningSchedules"
                WHERE "OrgId" = @oid
                ORDER BY "DaysOverdue" DESC, "RemainingAmount" DESC
                """;
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(ReadSchedule(r));
            return list;
        }, ct);
    }

    private async Task<AccDunningScheduleDto?> GetScheduleAsync(Guid orgId, string id, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","AccountCode","AccountType","PartnerCode","PartnerName","TaxCode","ContactEmail","ContactPhone",
                       "InvoiceNo","OriginalAmount","RemainingAmount","DueDate","DaysOverdue","AgingBucket","StageLevel",
                       "EscalationStage","Channel","Status","ReminderCount","BankBin","BankAccountNo","BankAccountName",
                       "VietQrUrl","LastRemindedAtUtc","NextFollowUpDate","Notes","AuditHistoryJson","CreatedAtUtc","UpdatedAtUtc"
                FROM "AccDunningSchedules"
                WHERE "Id" = @id AND "OrgId" = @oid
                """;
            VinaDbUtil.AddParameter(cmd, "@id", id);
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            return await r.ReadAsync(ct) ? ReadSchedule(r) : null;
        }, ct);
    }

    private async Task<List<AccDunningHistoryDto>> LoadHistoryAsync(Guid orgId, int take, CancellationToken ct)
    {
        return await _pool.ExecuteAsync(async conn =>
        {
            var list = new List<AccDunningHistoryDto>();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT "Id","ScheduleId","InvoiceNo","PartnerName","Channel","StageFrom","StageTo",
                       "VietQrUrl","ProviderRef","MessageSummary","DeliveryStatus","Actor","SentAtUtc"
                FROM "AccDunningHistory"
                WHERE "OrgId" = @oid
                ORDER BY "SentAtUtc" DESC
                LIMIT @lim
                """;
            VinaDbUtil.AddParameter(cmd, "@oid", orgId.ToString("D"));
            VinaDbUtil.AddParameter(cmd, "@lim", take);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                list.Add(new AccDunningHistoryDto(
                    r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3),
                    r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
                    r.GetString(8), r.GetString(9), r.GetString(10), r.GetString(11), r.GetString(12)));
            }
            return list;
        }, ct);
    }

    private static async Task InsertScheduleAsync(
        DbConnection conn, string oid, string id, string accCode, string accType, string partnerCode, string partnerName,
        string taxCode, string email, string phone, string invoiceNo, decimal origAmt, decimal remAmt,
        string dueDate, int daysOverdue, string bucket, int stageLevel, string stage, string channel, string status,
        int reminderCount, string bankBin, string bankAcc, string bankAccName, string qrUrl, string? lastRem,
        string nextFollow, string notes, string auditJson, string createdAt, string updatedAt, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "AccDunningSchedules"
            ("Id","OrgId","AccountCode","AccountType","PartnerCode","PartnerName","TaxCode","ContactEmail","ContactPhone",
             "InvoiceNo","OriginalAmount","RemainingAmount","DueDate","DaysOverdue","AgingBucket","StageLevel",
             "EscalationStage","Channel","Status","ReminderCount","BankBin","BankAccountNo","BankAccountName",
             "VietQrUrl","LastRemindedAtUtc","NextFollowUpDate","Notes","AuditHistoryJson","CreatedAtUtc","UpdatedAtUtc")
            VALUES
            (@id,@oid,@ac,@at,@pc,@pn,@mst,@em,@ph,
             @inv,@orig,@rem,@due,@days,@bkt,@lvl,
             @stg,@ch,@st,@cnt,@bin,@acc,@accName,
             @qr,@lrem,@nf,@notes,@aud,@cr,@up)
            """;
        VinaDbUtil.AddParameter(cmd, "@id", id);
        VinaDbUtil.AddParameter(cmd, "@oid", oid);
        VinaDbUtil.AddParameter(cmd, "@ac", accCode);
        VinaDbUtil.AddParameter(cmd, "@at", accType);
        VinaDbUtil.AddParameter(cmd, "@pc", partnerCode);
        VinaDbUtil.AddParameter(cmd, "@pn", partnerName);
        VinaDbUtil.AddParameter(cmd, "@mst", taxCode);
        VinaDbUtil.AddParameter(cmd, "@em", email);
        VinaDbUtil.AddParameter(cmd, "@ph", phone);
        VinaDbUtil.AddParameter(cmd, "@inv", invoiceNo);
        VinaDbUtil.AddParameter(cmd, "@orig", origAmt);
        VinaDbUtil.AddParameter(cmd, "@rem", remAmt);
        VinaDbUtil.AddParameter(cmd, "@due", dueDate);
        VinaDbUtil.AddParameter(cmd, "@days", daysOverdue);
        VinaDbUtil.AddParameter(cmd, "@bkt", bucket);
        VinaDbUtil.AddParameter(cmd, "@lvl", stageLevel);
        VinaDbUtil.AddParameter(cmd, "@stg", stage);
        VinaDbUtil.AddParameter(cmd, "@ch", channel);
        VinaDbUtil.AddParameter(cmd, "@st", status);
        VinaDbUtil.AddParameter(cmd, "@cnt", reminderCount);
        VinaDbUtil.AddParameter(cmd, "@bin", bankBin);
        VinaDbUtil.AddParameter(cmd, "@acc", bankAcc);
        VinaDbUtil.AddParameter(cmd, "@accName", bankAccName);
        VinaDbUtil.AddParameter(cmd, "@qr", qrUrl);
        VinaDbUtil.AddParameter(cmd, "@lrem", lastRem);
        VinaDbUtil.AddParameter(cmd, "@nf", nextFollow);
        VinaDbUtil.AddParameter(cmd, "@notes", notes);
        VinaDbUtil.AddParameter(cmd, "@aud", auditJson);
        VinaDbUtil.AddParameter(cmd, "@cr", createdAt);
        VinaDbUtil.AddParameter(cmd, "@up", updatedAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task InsertHistoryAsync(
        DbConnection conn, string oid, string id, string scheduleId, string invoiceNo, string partnerName,
        string channel, string stageFrom, string stageTo, string qrUrl, string providerRef,
        string summary, string deliveryStatus, string actor, string sentAt, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "AccDunningHistory"
            ("Id","OrgId","ScheduleId","InvoiceNo","PartnerName","Channel","StageFrom","StageTo",
             "VietQrUrl","ProviderRef","MessageSummary","DeliveryStatus","Actor","SentAtUtc")
            VALUES
            (@id,@oid,@sid,@inv,@pn,@ch,@sf,@st,@qr,@pref,@msg,@ds,@act,@at)
            """;
        VinaDbUtil.AddParameter(cmd, "@id", id);
        VinaDbUtil.AddParameter(cmd, "@oid", oid);
        VinaDbUtil.AddParameter(cmd, "@sid", scheduleId);
        VinaDbUtil.AddParameter(cmd, "@inv", invoiceNo);
        VinaDbUtil.AddParameter(cmd, "@pn", partnerName);
        VinaDbUtil.AddParameter(cmd, "@ch", channel);
        VinaDbUtil.AddParameter(cmd, "@sf", stageFrom);
        VinaDbUtil.AddParameter(cmd, "@st", stageTo);
        VinaDbUtil.AddParameter(cmd, "@qr", qrUrl);
        VinaDbUtil.AddParameter(cmd, "@pref", providerRef);
        VinaDbUtil.AddParameter(cmd, "@msg", summary);
        VinaDbUtil.AddParameter(cmd, "@ds", deliveryStatus);
        VinaDbUtil.AddParameter(cmd, "@act", actor);
        VinaDbUtil.AddParameter(cmd, "@at", sentAt);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static AccDunningScheduleDto ReadSchedule(DbDataReader r)
    {
        var audJson = r.IsDBNull(26) ? "[]" : r.GetString(26);
        List<DunningAuditEntry> audit;
        try { audit = JsonSerializer.Deserialize<List<DunningAuditEntry>>(audJson, JsonOpts) ?? []; }
        catch { audit = []; }

        return new AccDunningScheduleDto(
            Id: r.GetString(0),
            AccountCode: r.GetString(1),
            AccountType: r.GetString(2),
            PartnerCode: r.GetString(3),
            PartnerName: r.GetString(4),
            TaxCode: r.GetString(5),
            ContactEmail: r.GetString(6),
            ContactPhone: r.GetString(7),
            InvoiceNo: r.GetString(8),
            OriginalAmount: Convert.ToDecimal(r.GetValue(9), CultureInfo.InvariantCulture),
            RemainingAmount: Convert.ToDecimal(r.GetValue(10), CultureInfo.InvariantCulture),
            DueDate: r.GetString(11),
            DaysOverdue: Convert.ToInt32(r.GetValue(12), CultureInfo.InvariantCulture),
            AgingBucket: r.GetString(13),
            StageLevel: Convert.ToInt32(r.GetValue(14), CultureInfo.InvariantCulture),
            EscalationStage: r.GetString(15),
            Channel: r.GetString(16),
            Status: r.GetString(17),
            ReminderCount: Convert.ToInt32(r.GetValue(18), CultureInfo.InvariantCulture),
            BankBin: r.GetString(19),
            BankAccountNo: r.GetString(20),
            BankAccountName: r.GetString(21),
            VietQrUrl: r.GetString(22),
            LastRemindedAtUtc: r.IsDBNull(23) ? null : r.GetString(23),
            NextFollowUpDate: r.GetString(24),
            Notes: r.IsDBNull(25) ? "" : r.GetString(25),
            AuditHistory: audit,
            CreatedAtUtc: r.GetString(27),
            UpdatedAtUtc: r.GetString(28));
    }

    public ValueTask DisposeAsync() => _pool.DisposeAsync();
}
