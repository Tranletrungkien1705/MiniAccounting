using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MiniAccounting.Data;
using MiniAccounting.Models;
using VinaCore.Core.Copilot;

namespace MiniAccounting.Services;

public static class AccountingCopilotHelper
{
    public static CopilotActorContext ResolveActor(HttpContext http)
    {
        var tid = http.RequestServices.GetService<ITenantContext>()?.OrgId;
        var tenantStr = tid.HasValue && tid.Value != Guid.Empty ? tid.Value.ToString() : null;

        if (http.User.Identity?.IsAuthenticated == true)
        {
            var uid = http.User.FindFirstValue("sub")
                ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? http.User.FindFirstValue("email")
                ?? http.User.Identity.Name
                ?? "acc-user";

            var roles = http.User.FindAll(ClaimTypes.Role)
                .Concat(http.User.FindAll("role"))
                .Concat(http.User.FindAll("roles"))
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (roles.Count == 0)
                roles.Add("GeneralAccountant");

            return new CopilotActorContext(
                uid,
                http.User.FindFirstValue("email") ?? http.User.FindFirstValue(ClaimTypes.Email),
                http.User.FindFirstValue("name") ?? http.User.FindFirstValue(ClaimTypes.Name) ?? uid,
                roles,
                tenantStr,
                http.Connection.RemoteIpAddress?.ToString());
        }

        if (http.Request.Headers.TryGetValue("X-Copilot-Role", out var roleHdr) && !string.IsNullOrWhiteSpace(roleHdr))
        {
            var requestedRoles = roleHdr.ToString()
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
            return new CopilotActorContext(
                UserId: http.Request.Headers["X-Copilot-User"].FirstOrDefault() ?? "header-actor",
                Email: null,
                FullName: "Người dùng Kế toán",
                Roles: requestedRoles.Count > 0 ? requestedRoles : ["Guest"],
                TenantId: tenantStr,
                IpAddress: http.Connection.RemoteIpAddress?.ToString());
        }

        return new CopilotActorContext(
            UserId: "chief_accountant",
            Email: null,
            FullName: "Kế toán Tổng hợp / Kế toán trưởng",
            Roles: ["GeneralAccountant", "ChiefAccountant"],
            TenantId: tenantStr,
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    }

    public static IServiceScope CreateTenantScope(IServiceScopeFactory scopeFactory, CopilotActorContext actor)
    {
        var scope = scopeFactory.CreateScope();
        if (!string.IsNullOrWhiteSpace(actor.TenantId) && Guid.TryParse(actor.TenantId, out var oid) && oid != Guid.Empty)
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().OrgId = oid;
        }
        return scope;
    }
}

public sealed class CheckAccountBalanceTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    private static readonly string[] KeyAccounts = ["111", "112", "131", "331", "511"];

    public string Name => "check_account_balance";
    public string DisplayName => "Kiểm tra Số dư Tài khoản Kế toán";
    public string Description => "Đọc số dư Nợ/Có của các tài khoản trọng yếu (111, 112, 131, 331, 511 hoặc mã TK cụ thể) từ Bảng cân đối phát sinh.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["GeneralAccountant", "ChiefAccountant", "Accountant", "Manager", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("accountCode", "string", "Mã tài khoản cần tra (VD: 111, 112, 131, 331, 511)", false),
        new("query", "string", "Yêu cầu kiểm tra số dư tài khoản", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "so du tai khoan", "tai khoan", "can doi phat sinh", "tk 111", "tk 112", "tk 131", "tk 331", "tk 511", "kiem tra so du", "so du tk"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = AccountingCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var accSvc = scope.ServiceProvider.GetRequiredService<IAccountingService>();

        var trial = await accSvc.TrialBalanceAsync();
        var explicitCode = arguments.TryGetValue("accountCode", out var ac) ? ac?.ToString()?.Trim() : null;
        var rawQuery = arguments.TryGetValue("query", out var qv) ? qv?.ToString() ?? "" : "";

        var requestedCodes = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitCode)) requestedCodes.Add(explicitCode);
        foreach (Match m in Regex.Matches(rawQuery, @"\b(\d{3,4})\b"))
        {
            requestedCodes.Add(m.Groups[1].Value);
        }

        List<TrialRow> selected;
        if (requestedCodes.Count > 0)
        {
            selected = trial
                .Where(r => requestedCodes.Any(code => r.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }
        else
        {
            selected = trial
                .Where(r => KeyAccounts.Any(prefix => r.Code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        if (selected.Count == 0)
            selected = trial.Take(8).ToList();

        var rows = selected.Take(10).Select(r => (IReadOnlyList<string>)
        [
            r.Code,
            r.Name,
            $"{r.OpeningDebit - r.OpeningCredit:N0} đ",
            $"{r.Debit:N0} đ",
            $"{r.Credit:N0} đ",
            $"{r.Balance:N0} đ"
        ]).ToList();

        var summaryText = string.Join("; ", selected.Take(5).Select(r => $"TK {r.Code}: {r.Balance:N0} đ"));
        return new CopilotToolResult(
            Summary: $"Số dư tài khoản hiện hành ({selected.Count} TK khớp): {summaryText}.",
            Table: new CopilotTableData("Số dư Tài khoản Trọng yếu", ["Mã TK", "Tên tài khoản", "Đầu kỳ (ròng)", "Phát sinh Nợ", "Phát sinh Có", "Số dư cuối kỳ"], rows),
            ExportLinks:
            [
                new("Xuất Excel Sổ Kế toán", "xlsx", "/api/v1/export/ledger.xlsx"),
                new("In / Tải PDF BCTC", "pdf", "/api/v1/export/reports.pdf")
            ],
            EntityCode: selected.FirstOrDefault()?.Code);
    }
}

public sealed class GetFinancialKpiSummaryTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "get_financial_kpi_summary";
    public string DisplayName => "Tổng hợp KPI Tài chính (B02-DN / VAT / Tiền)";
    public string Description => "Đọc các chỉ tiêu tài chính tổng hợp: Doanh thu, Chi phí, Lợi nhuận B02-DN, Tiền mặt/Ngân hàng, Công nợ 131 và Nghĩa vụ thuế GTGT.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["GeneralAccountant", "ChiefAccountant", "Accountant", "Manager", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Câu hỏi tổng hợp chỉ số tài chính", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "kpi tai chinh", "doanh thu", "loi nhuan", "b02", "dong tien", "tong hop tai chinh", "bao cao tai chinh", "chi so tai chinh", "thue gtgt phai nop"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = AccountingCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var accSvc = scope.ServiceProvider.GetRequiredService<IAccountingService>();

        var dash = await accSvc.DashboardAsync();
        var b02 = await accSvc.IncomeStatementAsync();
        var vat = await accSvc.GetVatWorksheetAsync();

        IReadOnlyList<IReadOnlyList<string>> rows =
        [
            ["Doanh thu thuần (B02-DN)", $"{b02.NetRevenue:N0} đ", $"Doanh thu gộp: {b02.Revenue:N0} đ"],
            ["Lợi nhuận gộp", $"{b02.GrossProfit:N0} đ", $"Giá vốn: {b02.Cogs:N0} đ"],
            ["Lợi nhuận sau thuế (B02-DN)", $"{b02.NetProfit:N0} đ", $"LN trước thuế: {b02.ProfitBeforeTax:N0} đ"],
            ["Tiền mặt & Ngân hàng (111/112)", $"{dash.cash:N0} đ", $"{dash.entries} chứng từ hạch toán"],
            ["Phải thu khách hàng (131)", $"{dash.receivable:N0} đ", "Theo dõi công nợ bán hàng"],
            ["VAT 01/GTGT (Phải nộp / Khấu trừ)", $"{vat.VatPayable:N0} đ", $"Đầu ra: {vat.OutputVatGl:N0} đ · Đầu vào: {vat.InputVatGl:N0} đ"]
        ];

        return new CopilotToolResult(
            Summary: $"KPI Tài chính: Doanh thu thuần {b02.NetRevenue:N0} đ, LN sau thuế {b02.NetProfit:N0} đ, Tiền mặt & TGNH {dash.cash:N0} đ, Công nợ 131 {dash.receivable:N0} đ, Thuế VAT phải nộp {vat.VatPayable:N0} đ.",
            Table: new CopilotTableData("Bảng tổng hợp KPI Tài chính · B02-DN & VAT", ["Chỉ tiêu", "Giá trị", "Ghi chú đối chiếu"], rows),
            ExportLinks:
            [
                new("In / Tải PDF BCTC TT133", "pdf", "/api/v1/export/reports.pdf"),
                new("Xuất Excel Tờ khai 01/GTGT", "xlsx", "/api/v1/export/tax-01gtgt.xlsx"),
                new("Xuất Excel Sổ Kế toán", "xlsx", "/api/v1/export/ledger.xlsx")
            ]);
    }
}

public sealed class CreateJournalEntryDraftTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "create_journal_entry_draft";
    public string DisplayName => "Lập Bút toán Nháp Nợ/Có Cân đối";
    public string Description => "Tạo chứng từ định khoản nháp cân đối Nợ/Có vào Sổ Nhật ký (yêu cầu xác nhận trên Thẻ Xác Nhận trước khi lưu DB).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["GeneralAccountant", "ChiefAccountant", "Accountant", "Manager", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("debitAccount", "string", "Tài khoản Nợ (VD: 642, 111, 131)", false),
        new("creditAccount", "string", "Tài khoản Có (VD: 111, 112, 331, 511)", false),
        new("amount", "number", "Số tiền hạch toán (VNĐ)", false),
        new("description", "string", "Diễn giải chứng từ", false),
        new("query", "string", "Mô tả bút toán bằng tiếng Việt", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "lap but toan", "tao but toan", "ghi but toan", "dinh khoan", "but toan nhap", "chung tu nhap", "create journal"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = AccountingCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var accSvc = scope.ServiceProvider.GetRequiredService<IAccountingService>();

        var query = arguments.TryGetValue("query", out var qv) ? qv?.ToString() ?? "" : "";
        var (debitAcc, creditAcc) = ResolveAccounts(arguments, query);
        var amount = ParseAmount(arguments, query, 1_500_000m);
        var description = arguments.TryGetValue("description", out var desc) && !string.IsNullOrWhiteSpace(desc?.ToString())
            ? desc.ToString()!.Trim()
            : (!string.IsNullOrWhiteSpace(query)
                ? (query.Length > 100 ? query[..100] : query)
                : $"Bút toán nháp Nợ {debitAcc} / Có {creditAcc}");

        var entry = new JournalEntry
        {
            Date = DateTime.Today,
            Description = description,
            EntryType = "Standard",
            CreatedBy = actor.UserId,
            Lines =
            [
                new JournalLine { AccountCode = debitAcc, Debit = amount, Credit = 0m, Note = description },
                new JournalLine { AccountCode = creditAcc, Debit = 0m, Credit = amount, Note = description }
            ]
        };

        var saved = await accSvc.CreateDraftAsync(entry, submitForApproval: false);
        return new CopilotToolResult(
            Summary: $"Đã lập chứng từ nháp {saved.EntryNo} (Nợ TK {debitAcc} / Có TK {creditAcc}, số tiền {amount:N0} đ, trạng thái {saved.Status}).",
            Table: new CopilotTableData(
                "Chứng từ Kế toán Nháp Vừa Lập",
                ["Số CT", "Ngày CT", "TK Nợ", "TK Có", "Số tiền", "Trạng thái", "Diễn giải"],
                [[saved.EntryNo, saved.Date.ToString("dd/MM/yyyy"), debitAcc, creditAcc, $"{amount:N0} đ", saved.Status, saved.Description]]),
            ExportLinks:
            [
                new("In Phiếu Kế toán PDF", "pdf", $"/api/v1/export/entries/{saved.Id}/voucher.pdf"),
                new("Xuất Excel Sổ Kế toán", "xlsx", "/api/v1/export/ledger.xlsx")
            ],
            EntityCode: saved.EntryNo);
    }

    private static (string Debit, string Credit) ResolveAccounts(IReadOnlyDictionary<string, object?> args, string query)
    {
        var dArg = args.TryGetValue("debitAccount", out var dVal) ? dVal?.ToString()?.Trim() : null;
        var cArg = args.TryGetValue("creditAccount", out var cVal) ? cVal?.ToString()?.Trim() : null;
        if (!string.IsNullOrWhiteSpace(dArg) && !string.IsNullOrWhiteSpace(cArg))
            return (dArg, cArg);

        var pair = Regex.Match(query, @"(?:nợ|no)\s*(?:tk)?\s*(\d{3,4}).*?(?:có|co)\s*(?:tk)?\s*(\d{3,4})", RegexOptions.IgnoreCase);
        if (pair.Success)
            return (pair.Groups[1].Value, pair.Groups[2].Value);

        return ("642", "111");
    }

    private static decimal ParseAmount(IReadOnlyDictionary<string, object?> args, string query, decimal fallback)
    {
        if (args.TryGetValue("amount", out var a) && a is not null && decimal.TryParse(a.ToString(), out var d) && d > 0)
            return d;

        var mil = Regex.Match(query, @"(\d+(?:[.,]\d+)?)\s*(?:triệu|trieu|tr)\b", RegexOptions.IgnoreCase);
        if (mil.Success && decimal.TryParse(mil.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture, out var mv))
            return Math.Round(mv * 1_000_000m, 0);

        var raw = Regex.Match(query, @"\b(\d{5,12})\b");
        if (raw.Success && decimal.TryParse(raw.Groups[1].Value, out var rv) && rv >= 10_000m)
            return rv;

        return fallback;
    }
}

public sealed class CheckPeriodCloseStatusTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "check_period_close_status";
    public string DisplayName => "Kiểm tra Checklist Khóa sổ Kỳ Kế toán (9 Bước)";
    public string Description => "Đọc trạng thái các kỳ kế toán và checklist kiểm tra 9 bước trước khi khóa sổ mềm/cứng kỳ hiện hành.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["GeneralAccountant", "ChiefAccountant", "Accountant", "Manager", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("periodCode", "string", "Mã kỳ kế toán (VD: 2026-12)", false),
        new("query", "string", "Câu hỏi kiểm tra khóa sổ kỳ", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "khoa so", "ky ke toan", "checklist", "9 buoc", "chot so", "dong ky", "period close"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = AccountingCopilotHelper.CreateTenantScope(scopeFactory, actor);
        var accSvc = scope.ServiceProvider.GetRequiredService<IAccountingService>();

        var periodsPage = await accSvc.QueryFiscalPeriodsAsync(null, null, 1, 20);
        if (periodsPage.Items.Count == 0)
        {
            return new CopilotToolResult("Chưa có kỳ kế toán nào được khởi tạo trong hệ thống.");
        }

        var codeArg = arguments.TryGetValue("periodCode", out var pc) ? pc?.ToString()?.Trim() : null;
        var rawQuery = arguments.TryGetValue("query", out var qv) ? qv?.ToString() ?? "" : "";
        var target = (!string.IsNullOrWhiteSpace(codeArg)
            ? periodsPage.Items.FirstOrDefault(p => p.PeriodCode.Contains(codeArg, StringComparison.OrdinalIgnoreCase))
            : null)
            ?? periodsPage.Items.FirstOrDefault(p => string.Equals(p.Status, "Open", StringComparison.OrdinalIgnoreCase))
            ?? periodsPage.Items.First();

        var checklist = await accSvc.GetPeriodChecklistAsync(target.Id);
        var rows = checklist.Checks.Select(c => (IReadOnlyList<string>)
        [
            c.Code,
            c.Title,
            c.Passed ? "ĐẠT" : "CHƯA ĐẠT",
            c.Detail
        ]).ToList();

        return new CopilotToolResult(
            Summary: $"Kỳ kế toán {checklist.PeriodCode} (Trạng thái: {checklist.Status}): đạt {checklist.PassedCount}/{checklist.TotalCount} tiêu chí khóa sổ 9 bước.",
            Table: new CopilotTableData($"Checklist Khóa sổ Kỳ {checklist.PeriodCode}", ["Mã bước", "Hạng mục kiểm tra", "Kết quả", "Chi tiết"], rows),
            ExportLinks:
            [
                new("In / Tải PDF BCTC", "pdf", "/api/v1/export/reports.pdf"),
                new("Xuất Excel Sổ Kế toán", "xlsx", "/api/v1/export/ledger.xlsx")
            ],
            EntityCode: checklist.PeriodCode);
    }
}
