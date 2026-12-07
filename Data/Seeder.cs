using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigratePostgresAsync(db);   // DB cloud cũ: thêm Orgs + cột OrgId nếu thiếu

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org { Id = TenantContext.DefaultOrgId, Name = "Demo Accounting", ApiKey = TenantContext.DefaultApiKey });
            await db.SaveChangesAsync();
        }

        await SeedChartForOrgAsync(db, TenantContext.DefaultOrgId);   // hệ thống TK cho org mặc định

        if (!await db.JournalEntries.AnyAsync())
        {
            int n = 0;
            JournalEntry E(DateTime d, string desc, string? refNo, params (string acc, decimal debit, decimal credit)[] lines)
            {
                n++;
                return new JournalEntry
                {
                    EntryNo = $"BT{d:yyMMdd}-{n:D4}",
                    Date = d, Description = desc, RefNo = refNo, CreatedBy = "seed",
                    Lines = lines.Select(x => new JournalLine { AccountCode = x.acc, Debit = x.debit, Credit = x.credit }).ToList()
                };
            }
            var t = DateTime.Today;
            db.JournalEntries.AddRange(
                E(t.AddDays(-20), "Góp vốn thành lập công ty bằng tiền mặt", null,
                    ("111", 500_000_000, 0), ("411", 0, 500_000_000)),
                E(t.AddDays(-15), "Mua hàng hóa nhập kho (chưa trả tiền người bán)", "PN-001",
                    ("156", 200_000_000, 0), ("133", 20_000_000, 0), ("331", 0, 220_000_000)),
                E(t.AddDays(-10), "Bán hàng cho khách (chưa thu tiền)", "HD-001",
                    ("131", 330_000_000, 0), ("511", 0, 300_000_000), ("3331", 0, 30_000_000)),
                E(t.AddDays(-10), "Kết chuyển giá vốn hàng bán", "HD-001",
                    ("632", 180_000_000, 0), ("156", 0, 180_000_000)),
                E(t.AddDays(-5), "Khách hàng thanh toán qua ngân hàng", "UNC-001",
                    ("112", 200_000_000, 0), ("131", 0, 200_000_000)),
                E(t.AddDays(-3), "Chi phí quản lý (tiền mặt)", "PC-001",
                    ("642", 15_000_000, 0), ("111", 0, 15_000_000))
            );
            await db.SaveChangesAsync();
        }

        await SeedRichEnterpriseDataAsync(db);
    }

    /// <summary>Backfill idempotent hệ thống tài khoản TT133/TT200 mở rộng và 17 bút toán kép doanh nghiệp TMĐT &amp; Ô tô.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;

        // 1. Đảm bảo đủ tài khoản TT133/TT200 cho TMĐT, xuất nhập khẩu chính ngạch, showroom & bảo hành
        var requiredAccounts = new (string Code, string Name, AccountType Type, string? Parent)[]
        {
            ("111", "Tiền mặt", AccountType.Asset, null),
            ("112", "Tiền gửi ngân hàng", AccountType.Asset, null),
            ("131", "Phải thu của khách hàng", AccountType.Asset, null),
            ("133", "Thuế GTGT được khấu trừ", AccountType.Asset, null),
            ("1331", "Thuế GTGT được khấu trừ của hàng hóa, dịch vụ", AccountType.Asset, "133"),
            ("156", "Hàng hóa", AccountType.Asset, null),
            ("331", "Phải trả cho người bán", AccountType.Liability, null),
            ("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability, null),
            ("3331", "Thuế GTGT phải nộp", AccountType.Liability, "333"),
            ("33311", "Thuế GTGT đầu ra phải nộp", AccountType.Liability, "3331"),
            ("33312", "Thuế GTGT hàng nhập khẩu", AccountType.Liability, "3331"),
            ("3333", "Thuế xuất, nhập khẩu", AccountType.Liability, "333"),
            ("3334", "Thuế thu nhập doanh nghiệp", AccountType.Liability, "333"),
            ("3335", "Thuế thu nhập cá nhân", AccountType.Liability, "333"),
            ("3338", "Thuế nhà thầu nước ngoài (FCT) & thuế khác", AccountType.Liability, "333"),
            ("334", "Phải trả người lao động", AccountType.Liability, null),
            ("352", "Dự phòng phải trả (Bảo hành RO)", AccountType.Liability, null),
            ("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity, null),
            ("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity, null),
            ("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue, null),
            ("632", "Giá vốn hàng bán", AccountType.Expense, null),
            ("641", "Chi phí bán hàng (Sàn TMĐT & Ads)", AccountType.Expense, null),
            ("642", "Chi phí quản lý kinh doanh", AccountType.Expense, null),
            ("8211", "Chi phí thuế TNDN hiện hành", AccountType.Expense, null),
            ("911", "Xác định kết quả kinh doanh", AccountType.Equity, null)
        };

        var existingCodes = (await db.Accounts.IgnoreQueryFilters()
            .Where(a => a.OrgId == orgId)
            .Select(a => a.Code)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedAcc = false;
        foreach (var (code, name, type, parent) in requiredAccounts)
        {
            if (!existingCodes.Contains(code))
            {
                db.Accounts.Add(new Account { OrgId = orgId, Code = code, Name = name, Type = type, ParentCode = parent, IsActive = true });
                existingCodes.Add(code);
                addedAcc = true;
            }
        }
        if (addedAcc) await db.SaveChangesAsync();

        // 2. Backfill idempotent 17 bút toán kép cân Nợ = Có theo mã chứng từ BT-2026-DS01..17
        var existingEntries = (await db.JournalEntries.IgnoreQueryFilters()
            .Where(e => e.OrgId == orgId)
            .Select(e => e.EntryNo)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var t = DateTime.Today;
        JournalEntry MakeEntry(string entryNo, DateTime date, string desc, string? refNo, params (string acc, decimal debit, decimal credit, string note)[] lines)
            => new()
            {
                OrgId = orgId,
                EntryNo = entryNo,
                Date = date,
                Description = desc,
                RefNo = refNo,
                CreatedBy = "seed-enterprise",
                Lines = lines.Select(x => new JournalLine
                {
                    OrgId = orgId,
                    AccountCode = x.acc,
                    Debit = x.debit,
                    Credit = x.credit,
                    Note = x.note
                }).ToList()
            };

        var richEntries = new List<JournalEntry>
        {
            MakeEntry("BT-2026-DS01", t.AddDays(-24), "Nhập khẩu chính ngạch C/O Form E lô Đèn màn hình & Hub USB-C", "TK-NK-2026-01",
                ("156", 185_000_000, 0, "Trị giá CIF hàng nhập khẩu từ Thâm Quyến"),
                ("156", 3_700_000, 0, "Thuế nhập khẩu phần linh kiện phụ"),
                ("1331", 18_870_000, 0, "Thuế GTGT hàng nhập khẩu được khấu trừ (10%)"),
                ("331", 0, 185_000_000, "Phải trả nhà cung cấp Thâm Quyến"),
                ("3333", 0, 3_700_000, "Thuế nhập khẩu phải nộp"),
                ("33312", 0, 18_870_000, "Thuế GTGT hàng nhập khẩu phải nộp")),
            MakeEntry("BT-2026-DS02", t.AddDays(-23), "Nộp thuế GTGT hàng nhập khẩu & thuế NK qua VNACCS bằng TGNH", "GNT-VNACCS-01",
                ("33312", 18_870_000, 0, "Nộp thuế GTGT hàng nhập khẩu"),
                ("3333", 3_700_000, 0, "Nộp thuế nhập khẩu"),
                ("112", 0, 22_570_000, "Chuyển khoản Kho bạc Nhà nước")),
            MakeEntry("BT-2026-DS03", t.AddDays(-18), "Doanh thu bán hàng sàn TikTok Shop kỳ đối soát T11-T12", "TT-2026-1201",
                ("131", 154_000_000, 0, "Phải thu ví TikTok Shop VN"),
                ("511", 0, 140_000_000, "Doanh thu bán hàng TMĐT"),
                ("33311", 0, 14_000_000, "Thuế GTGT đầu ra 10%")),
            MakeEntry("BT-2026-DS04", t.AddDays(-16), "Doanh thu bán hàng sàn Shopee Mall — đơn hàng đã giao thành công", "SP-2026-1202",
                ("131", 110_000_000, 0, "Phải thu ví Shopee VN"),
                ("511", 0, 100_000_000, "Doanh thu bán hàng Shopee Mall"),
                ("33311", 0, 10_000_000, "Thuế GTGT đầu ra 10%")),
            MakeEntry("BT-2026-DS05", t.AddDays(-16), "Kết chuyển giá vốn hàng bán đơn hàng TikTok Shop & Shopee Mall", "XK-TM-1202",
                ("632", 138_000_000, 0, "Giá vốn hàng hóa xuất bán kênh TMĐT"),
                ("156", 0, 138_000_000, "Xuất kho Thủ Đức & Long Biên")),
            MakeEntry("BT-2026-DS06", t.AddDays(-14), "Hoàn đơn COD giao thất bại (GHTK/GHN) & nhập lại kho nguyên vẹn", "PN-HOAN-09",
                ("511", 8_000_000, 0, "Giảm trừ doanh thu hàng hoàn COD"),
                ("33311", 800_000, 0, "Giảm thuế GTGT đầu ra hàng hoàn"),
                ("156", 4_600_000, 0, "Nhập lại kho hàng hoàn nguyên vẹn"),
                ("131", 0, 8_800_000, "Giảm công nợ phải thu COD/sàn"),
                ("632", 0, 4_600_000, "Giảm giá vốn hàng hoàn")),
            MakeEntry("BT-2026-DS07", t.AddDays(-12), "Phí sàn TMĐT (hoa hồng, PiShip) & giải ngân ví sàn về TGNH", "UNC-SAN-1205",
                ("641", 19_500_000, 0, "Phí dịch vụ sàn TikTok Shop & Shopee"),
                ("1331", 1_950_000, 0, "VAT 10% hóa đơn phí sàn được khấu trừ"),
                ("112", 233_750_000, 0, "Tiền sàn giải ngân về tài khoản VCB"),
                ("131", 0, 255_200_000, "Tất toán công nợ phải thu ví sàn TMĐT")),
            MakeEntry("BT-2026-DS08", t.AddDays(-11), "Chi phí chạy Ads TikTok/Meta & khấu trừ thuế nhà thầu FCT (5% GTGT + 5% TNDN)", "FCT-ADS-1206",
                ("641", 40_000_000, 0, "Chi phí quảng cáo TikTok Ads & Meta Ads"),
                ("1331", 2_000_000, 0, "VAT nhà thầu nước ngoài 5% được khấu trừ"),
                ("112", 0, 38_000_000, "Thanh toán qua thẻ doanh nghiệp"),
                ("3338", 0, 4_000_000, "Thuế nhà thầu FCT phải nộp (5% GTGT + 5% TNDN)")),
            MakeEntry("BT-2026-DS09", t.AddDays(-9), "Thanh toán hoa hồng booking KOC & khấu trừ 10% thuế TNCN tại nguồn", "PC-KOC-1207",
                ("641", 25_000_000, 0, "Chi phí booking livestream KOC"),
                ("3335", 0, 2_500_000, "Khấu trừ 10% thuế TNCN vãng lai"),
                ("112", 0, 22_500_000, "Chuyển khoản thực nhận cho KOC")),
            MakeEntry("BT-2026-DS10", t.AddDays(-8), "Bán xe ô tô Hyundai Creta tại Showroom Giải Phóng & xuất HĐ GTGT", "HD-SR-2026-088",
                ("112", 215_000_000, 0, "Thu tiền đặt cọc và thanh toán đợt 1"),
                ("131", 500_000_000, 0, "Công nợ phải thu khách hàng/ngân hàng giải ngân"),
                ("511", 0, 650_000_000, "Doanh thu bán xe ô tô"),
                ("33311", 0, 65_000_000, "Thuế GTGT đầu ra 10%")),
            MakeEntry("BT-2026-DS11", t.AddDays(-8), "Kết chuyển giá vốn xe ô tô Hyundai Creta xuất bán tại Showroom", "XK-SR-2026-088",
                ("632", 585_000_000, 0, "Giá vốn xe ô tô xuất kho"),
                ("156", 0, 585_000_000, "Xuất kho xe Showroom")),
            MakeEntry("BT-2026-DS12", t.AddDays(-7), "Trích lập dự phòng phải trả bảo hành xe 3 năm theo doanh thu Showroom", "DP-BH-2026-12",
                ("641", 24_000_000, 0, "Chi phí trích lập dự phòng bảo hành"),
                ("352", 0, 24_000_000, "Quỹ dự phòng bảo hành xe (RO)")),
            MakeEntry("BT-2026-DS13", t.AddDays(-6), "Quyết toán chi phí sửa chữa bảo hành thực tế theo lệnh RO", "RO-2026-0142",
                ("352", 11_500_000, 0, "Sử dụng dự phòng bảo hành quyết toán RO"),
                ("156", 0, 7_500_000, "Xuất phụ tùng thay thế bảo hành"),
                ("334", 0, 4_000_000, "Tiền công KTV xưởng dịch vụ thực hiện RO")),
            MakeEntry("BT-2026-DS14", t.AddDays(-4), "Tính lương phải trả nhân viên vận hành TMĐT, bán hàng & quản lý", "BL-2026-11",
                ("641", 48_000_000, 0, "Lương bộ phận TMĐT & kinh doanh"),
                ("642", 32_000_000, 0, "Lương bộ phận kế toán & quản lý"),
                ("334", 0, 80_000_000, "Tổng quỹ lương phải trả nhân viên")),
            MakeEntry("BT-2026-DS15", t.AddDays(-3), "Chi trả lương nhân viên & KTV qua ngân hàng, khấu trừ thuế TNCN", "UNC-LUONG-11",
                ("334", 84_000_000, 0, "Chi trả lương tháng 11 & công RO"),
                ("3335", 0, 4_200_000, "Khấu trừ thuế TNCN nhân viên"),
                ("112", 0, 79_800_000, "Chuyển khoản chi lương Techcombank")),
            MakeEntry("BT-2026-DS16", t.AddDays(-2), "Tạm tính chi phí thuế TNDN hiện hành quý IV/2026", "THUE-TNDN-Q4",
                ("8211", 22_000_000, 0, "Chi phí thuế TNDN hiện hành tạm tính 20%"),
                ("3334", 0, 22_000_000, "Thuế TNDN phải nộp Nhà nước")),
            MakeEntry("BT-2026-DS17", t.AddDays(-1), "Nộp thuế GTGT, TNDN, TNCN & thuế nhà thầu FCT vào NSNN", "GNT-NSNN-2026-Q4",
                ("33311", 35_000_000, 0, "Nộp thuế GTGT đầu ra kỳ báo cáo"),
                ("3334", 22_000_000, 0, "Nộp thuế TNDN tạm tính"),
                ("3335", 6_700_000, 0, "Nộp thuế TNCN nhân viên & KOC"),
                ("3338", 4_000_000, 0, "Nộp thuế nhà thầu nước ngoài FCT"),
                ("112", 0, 67_700_000, "Chuyển khoản Kho bạc Nhà nước"))
        };

        var addedEntries = false;
        foreach (var entry in richEntries)
        {
            if (!existingEntries.Contains(entry.EntryNo))
            {
                db.JournalEntries.Add(entry);
                existingEntries.Add(entry.EntryNo);
                addedEntries = true;
            }
        }
        if (addedEntries) await db.SaveChangesAsync();
    }

    private static Account A(string code, string name, AccountType type, string? parent = null) =>
        new() { Code = code, Name = name, Type = type, ParentCode = parent };

    /// <summary>Seed hệ thống tài khoản chuẩn TT133 cho 1 tổ chức (dùng cả org mặc định lẫn org mới đăng ký).</summary>
    public static async Task SeedChartForOrgAsync(AppDbContext db, Guid orgId)
    {
        if (await db.Accounts.IgnoreQueryFilters().AnyAsync(a => a.OrgId == orgId)) return;
        Account AO(string code, string name, AccountType type, string? parent = null)
            => new() { Code = code, Name = name, Type = type, ParentCode = parent, OrgId = orgId };
        db.Accounts.AddRange(
            AO("111", "Tiền mặt", AccountType.Asset),
            AO("112", "Tiền gửi ngân hàng", AccountType.Asset),
            AO("131", "Phải thu của khách hàng", AccountType.Asset),
            AO("133", "Thuế GTGT được khấu trừ", AccountType.Asset),
            AO("152", "Nguyên liệu, vật liệu", AccountType.Asset),
            AO("156", "Hàng hóa", AccountType.Asset),
            AO("211", "Tài sản cố định hữu hình", AccountType.Asset),
            AO("331", "Phải trả cho người bán", AccountType.Liability),
            AO("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability),
            AO("3331", "Thuế GTGT phải nộp", AccountType.Liability, "333"),
            AO("334", "Phải trả người lao động", AccountType.Liability),
            AO("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity),
            AO("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity),
            AO("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue),
            AO("515", "Doanh thu hoạt động tài chính", AccountType.Revenue),
            AO("632", "Giá vốn hàng bán", AccountType.Expense),
            AO("635", "Chi phí tài chính", AccountType.Expense),
            AO("642", "Chi phí quản lý kinh doanh", AccountType.Expense),
            AO("911", "Xác định kết quả kinh doanh", AccountType.Equity)
        );
        await db.SaveChangesAsync();
    }

    /// <summary>DB Postgres cloud cũ: tạo Orgs + thêm cột OrgId nếu thiếu, backfill về org mặc định. Idempotent.</summary>
    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var def = TenantContext.DefaultOrgId;
        var sql = new[]
        {
            "CREATE TABLE IF NOT EXISTS miniaccounting.\"Orgs\" (\"Id\" uuid PRIMARY KEY, \"Name\" text NOT NULL DEFAULT '', \"ApiKey\" text NOT NULL DEFAULT '', \"CreatedAt\" timestamp NOT NULL DEFAULT now())",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Orgs_ApiKey\" ON miniaccounting.\"Orgs\" (\"ApiKey\")",
            $"ALTER TABLE miniaccounting.\"Accounts\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'",
            $"ALTER TABLE miniaccounting.\"JournalEntries\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'",
            $"ALTER TABLE miniaccounting.\"JournalLines\" ADD COLUMN IF NOT EXISTS \"OrgId\" uuid NOT NULL DEFAULT '{def}'",
            // đổi unique index mã TK từ (Code) sang (OrgId, Code)
            "DROP INDEX IF EXISTS miniaccounting.\"IX_Accounts_Code\"",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_Accounts_OrgId_Code\" ON miniaccounting.\"Accounts\" (\"OrgId\", \"Code\")",
        };
        foreach (var s in sql)
            try { await db.Database.ExecuteSqlRawAsync(s); } catch (Exception ex) { Serilog.Log.Warning("MigratePostgresAsync skipped step: {Msg}", ex.Message); }
    }
}
