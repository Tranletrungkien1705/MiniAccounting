using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public static class Seeder
{
    private static bool IsProduction() =>
        string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Production", StringComparison.OrdinalIgnoreCase);

    internal static bool DemoSeedAllowed() =>
        !IsProduction() || Environment.GetEnvironmentVariable("SEED_DEMO_DATA") == "1";

    /// <summary>Khóa API org mặc định: lấy từ DEFAULT_ORG_API_KEY; khóa mẫu chỉ dùng ở Development, nơi khác sinh ngẫu nhiên.</summary>
    private static string ResolveDefaultApiKey()
    {
        var fromEnv = Environment.GetEnvironmentVariable("DEFAULT_ORG_API_KEY");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv.Trim();
        return !string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase)
            ? Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()
            : TenantContext.DefaultApiKey;
    }

    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org
            {
                Id = TenantContext.DefaultOrgId,
                Name = "VinaCore Enterprise Accounting",
                ApiKey = ResolveDefaultApiKey(),
                TaxCode = "0101234567",
                Address = "Tầng 6, Tòa nhà AC, Duy Tân, Cầu Giấy, Hà Nội",
                AccountingRegime = "TT133",
                NonCashVatThreshold = 5_000_000m
            });
            await db.SaveChangesAsync();
        }

        await SeedChartForOrgAsync(db, TenantContext.DefaultOrgId);

        // Không seed dữ liệu mẫu ở production (trừ khi bật SEED_DEMO_DATA=1).
        if (!DemoSeedAllowed()) return;

        if (!await db.JournalEntries.IgnoreQueryFilters().AnyAsync(e => e.OrgId == TenantContext.DefaultOrgId))
        {
            int n = 0;
            JournalEntry E(DateTime d, string desc, string? refNo, params (string acc, decimal debit, decimal credit)[] lines)
            {
                n++;
                return new JournalEntry
                {
                    OrgId = TenantContext.DefaultOrgId,
                    EntryNo = $"BT{d:yyMMdd}-{n:D4}",
                    Date = d,
                    Description = desc,
                    RefNo = refNo,
                    CreatedBy = "seed",
                    ApprovedBy = "chief_acc",
                    ApprovedAt = d,
                    PostedAt = d,
                    EntryType = "Standard",
                    Status = "Posted",
                    Lines = lines.Select(x => new JournalLine
                    {
                        OrgId = TenantContext.DefaultOrgId,
                        AccountCode = x.acc,
                        Debit = x.debit,
                        Credit = x.credit
                    }).ToList()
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

    /// <summary>Backfill idempotent hệ thống tài khoản TT133/TT200/TT88 mở rộng, 17 bút toán kép và dữ liệu Master/AR/AP.</summary>
    public static async Task SeedRichEnterpriseDataAsync(AppDbContext db)
    {
        var orgId = TenantContext.DefaultOrgId;

        var requiredAccounts = new (string Code, string Name, AccountType Type, string? Parent, bool ReqPartner, bool ReqCc, string Regime)[]
        {
            ("111", "Tiền mặt", AccountType.Asset, null, false, false, "TT133"),
            ("1111", "Tiền Việt Nam tại quỹ", AccountType.Asset, "111", false, false, "TT133"),
            ("112", "Tiền gửi ngân hàng", AccountType.Asset, null, false, false, "TT133"),
            ("11211", "Tiền gửi Vietcombank VND", AccountType.Asset, "112", false, false, "TT133"),
            ("11212", "Tiền gửi Techcombank VND", AccountType.Asset, "112", false, false, "TT133"),
            ("1122", "Tiền gửi ngân hàng Ngoại tệ (USD)", AccountType.Asset, "112", false, false, "TT133"),
            ("131", "Phải thu của khách hàng", AccountType.Asset, null, true, false, "TT133"),
            ("133", "Thuế GTGT được khấu trừ", AccountType.Asset, null, false, false, "TT133"),
            ("1331", "Thuế GTGT được khấu trừ của hàng hóa, dịch vụ", AccountType.Asset, "133", false, false, "TT133"),
            ("152", "Nguyên liệu, vật liệu", AccountType.Asset, null, false, false, "TT133"),
            ("156", "Hàng hóa", AccountType.Asset, null, false, false, "TT133"),
            ("211", "Tài sản cố định hữu hình", AccountType.Asset, null, false, false, "TT133"),
            ("213", "Tài sản cố định vô hình", AccountType.Asset, null, false, false, "TT133"),
            ("214", "Hao mòn tài sản cố định", AccountType.Asset, null, false, false, "TT133"),
            ("242", "Chi phí trả trước (CCDC)", AccountType.Asset, null, false, true, "TT133"),
            ("331", "Phải trả cho người bán", AccountType.Liability, null, true, false, "TT133"),
            ("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability, null, false, false, "TT133"),
            ("3331", "Thuế GTGT phải nộp", AccountType.Liability, "333", false, false, "TT133"),
            ("33311", "Thuế GTGT đầu ra phải nộp", AccountType.Liability, "3331", false, false, "TT133"),
            ("33312", "Thuế GTGT hàng nhập khẩu", AccountType.Liability, "3331", false, false, "TT133"),
            ("3333", "Thuế xuất, nhập khẩu", AccountType.Liability, "333", false, false, "TT133"),
            ("3334", "Thuế thu nhập doanh nghiệp", AccountType.Liability, "333", false, false, "TT133"),
            ("3335", "Thuế thu nhập cá nhân", AccountType.Liability, "333", false, false, "TT133"),
            ("3338", "Thuế nhà thầu nước ngoài (FCT) & thuế khác", AccountType.Liability, "333", false, false, "TT133"),
            ("334", "Phải trả người lao động", AccountType.Liability, null, false, false, "TT133"),
            ("341", "Vay và nợ thuê tài chính", AccountType.Liability, null, false, false, "TT133"),
            ("352", "Dự phòng phải trả (Bảo hành RO)", AccountType.Liability, null, false, false, "TT133"),
            ("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity, null, false, false, "TT133"),
            ("413", "Chênh lệch tỷ giá hối đoái", AccountType.Equity, null, false, false, "TT133"),
            ("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity, null, false, false, "TT133"),
            ("4211", "LNST chưa phân phối năm trước", AccountType.Equity, "421", false, false, "TT133"),
            ("4212", "LNST chưa phân phối năm nay", AccountType.Equity, "421", false, false, "TT133"),
            ("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue, null, false, true, "TT133"),
            ("515", "Doanh thu hoạt động tài chính", AccountType.Revenue, null, false, false, "TT133"),
            ("521", "Các khoản giảm trừ doanh thu", AccountType.Revenue, null, false, true, "TT200"),
            ("632", "Giá vốn hàng bán", AccountType.Expense, null, false, true, "TT133"),
            ("635", "Chi phí tài chính", AccountType.Expense, null, false, false, "TT133"),
            ("641", "Chi phí bán hàng (Sàn TMĐT & Ads)", AccountType.Expense, null, false, true, "TT200"),
            ("642", "Chi phí quản lý kinh doanh", AccountType.Expense, null, false, true, "TT133"),
            ("711", "Thu nhập khác", AccountType.Revenue, null, false, false, "TT133"),
            ("811", "Chi phí khác", AccountType.Expense, null, false, false, "TT133"),
            ("8211", "Chi phí thuế TNDN hiện hành", AccountType.Expense, null, false, false, "TT200"),
            ("911", "Xác định kết quả kinh doanh", AccountType.Equity, null, false, false, "TT133")
        };

        var existingCodes = (await db.Accounts.IgnoreQueryFilters()
            .Where(a => a.OrgId == orgId)
            .Select(a => a.Code)
            .ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedAcc = false;
        foreach (var (code, name, type, parent, reqP, reqC, regime) in requiredAccounts)
        {
            if (!existingCodes.Contains(code))
            {
                db.Accounts.Add(new Account
                {
                    OrgId = orgId,
                    Code = code,
                    Name = name,
                    Type = type,
                    Nature = code is "131" or "331" or "333" ? "Both" : (type is AccountType.Asset or AccountType.Expense ? "Debit" : "Credit"),
                    Level = code.Length <= 3 ? 1 : (code.Length == 4 ? 2 : 3),
                    ParentCode = parent,
                    AllowDirectPosting = true,
                    RequirePartner = reqP,
                    RequireCostCenter = reqC,
                    Regime = regime,
                    IsActive = true
                });
                existingCodes.Add(code);
                addedAcc = true;
            }
        }
        if (addedAcc) await db.SaveChangesAsync();

        // 2. Backfill idempotent 17 bút toán kép cân Nợ = Có (tổng = 23 bút toán seed chuẩn)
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
                ApprovedBy = "chief_acc",
                ApprovedAt = date,
                PostedAt = date,
                EntryType = "Standard",
                Status = "Posted",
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

        // 3. Seed Partners, CostCenters, FiscalPeriods & AR/AP Invoices idempotently
        await SeedMasterAndSubledgerAsync(db, orgId);
    }

    private static async Task SeedMasterAndSubledgerAsync(AppDbContext db, Guid orgId)
    {
        var t = DateTime.Today;

        if (!await db.CostCenters.IgnoreQueryFilters().AnyAsync(c => c.OrgId == orgId))
        {
            db.CostCenters.AddRange(
                new CostCenter { OrgId = orgId, Code = "TTS", Name = "Kênh TikTok Shop VN", Category = "Channel", ManagerName = "Nguyễn Minh Anh", MonthlyBudget = 120_000_000m },
                new CostCenter { OrgId = orgId, Code = "SHOPEE", Name = "Kênh Shopee Mall VN", Category = "Channel", ManagerName = "Trần Thu Hà", MonthlyBudget = 95_000_000m },
                new CostCenter { OrgId = orgId, Code = "SHOWROOM", Name = "Showroom Ô tô Giải Phóng", Category = "Branch", ManagerName = "Lê Hoàng Nam", MonthlyBudget = 250_000_000m },
                new CostCenter { OrgId = orgId, Code = "RO", Name = "Xưởng Dịch vụ & Bảo hành RO", Category = "Department", ManagerName = "Phạm Quốc Tuấn", MonthlyBudget = 80_000_000m },
                new CostCenter { OrgId = orgId, Code = "HQ", Name = "Trụ sở Văn phòng & Kế toán", Category = "Department", ManagerName = "Vũ Thị Lan", MonthlyBudget = 65_000_000m }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Partners.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            db.Partners.AddRange(
                new Partner { OrgId = orgId, PartnerCode = "KH-TIKTOK", PartnerName = "Công ty TNHH TikTok Shop Việt Nam", TaxCode = "0316549876", PartnerGroup = "Customer", ChannelTag = "TikTok", Phone = "028-3822-9999", Email = "settlement@tiktokshop.vn", Address = "Quận 1, TP. Hồ Chí Minh", CreditLimit = 500_000_000m, PaymentTermDays = 15, DefaultAccountCode = "131", TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "KH-SHOPEE", PartnerName = "Công ty TNHH Shopee Việt Nam", TaxCode = "0313456789", PartnerGroup = "Customer", ChannelTag = "Shopee", Phone = "1900-1221", Email = "billing@shopee.vn", Address = "Tầng 17 Saigon Centre, TP.HCM", CreditLimit = 500_000_000m, PaymentTermDays = 15, DefaultAccountCode = "131", TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "KH-AUTO-CRETA", PartnerName = "Công ty TNHH Thương mại Minh Phát", TaxCode = "0108765432", PartnerGroup = "Customer", ChannelTag = "Showroom", Phone = "0912345678", Email = "keToan@minhphatauto.vn", Address = "Giải Phóng, Hoàng Mai, Hà Nội", CreditLimit = 1_000_000_000m, PaymentTermDays = 30, DefaultAccountCode = "131", TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "KH-LE-HN", PartnerName = "Công ty CP Vận tải Thành Đạt", TaxCode = "0105554443", PartnerGroup = "Customer", ChannelTag = "Local", Phone = "0988776655", Email = "acc@thanhdat.vn", Address = "Cầu Giấy, Hà Nội", CreditLimit = 350_000_000m, PaymentTermDays = 30, DefaultAccountCode = "131", TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "NCC-SZ-HUB", PartnerName = "Shenzhen TechLink Electronics Co., Ltd", TaxCode = "FC-SZ-8891", PartnerGroup = "Supplier", ChannelTag = "Import", Phone = "+86-755-8899", Email = "export@techlink.cn", Address = "BaoAn District, Shenzhen, China", CreditLimit = 400_000_000m, PaymentTermDays = 45, DefaultAccountCode = "331", IsForeignContractor = true, TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "NCC-HOANGHA", PartnerName = "Công ty CP Phân phối Thiết bị Hoàng Hà", TaxCode = "0102223334", PartnerGroup = "Supplier", ChannelTag = "Local", Phone = "024-3555-8888", Email = "ar@hoangha.vn", Address = "Thanh Xuân, Hà Nội", CreditLimit = 300_000_000m, PaymentTermDays = 30, DefaultAccountCode = "331", TaxRiskStatus = "Safe" },
                new Partner { OrgId = orgId, PartnerCode = "NCC-META-FCT", PartnerName = "Meta Platforms Ireland Limited (Ads)", TaxCode = "FCT-IE-001", PartnerGroup = "Supplier", ChannelTag = "TikTok", Phone = "+353-1-653", Email = "ads-billing@meta.com", Address = "Dublin 4, Ireland", CreditLimit = 200_000_000m, PaymentTermDays = 15, DefaultAccountCode = "331", IsForeignContractor = true, TaxRiskStatus = "Safe" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.FiscalPeriods.IgnoreQueryFilters().AnyAsync(f => f.OrgId == orgId))
        {
            var curMonthStart = new DateTime(t.Year, t.Month, 1);
            var curMonthEnd = curMonthStart.AddMonths(1).AddDays(-1);
            var prevMonthStart = curMonthStart.AddMonths(-1);
            var prevMonthEnd = curMonthStart.AddDays(-1);
            var prev2Start = curMonthStart.AddMonths(-2);
            var prev2End = prevMonthStart.AddDays(-1);

            db.FiscalPeriods.AddRange(
                new FiscalPeriod
                {
                    OrgId = orgId, FiscalYear = prev2Start.Year,
                    PeriodCode = prev2Start.ToString("yyyy-MM"),
                    PeriodName = $"Tháng {prev2Start:MM/yyyy}",
                    PeriodType = "Month", StartDate = prev2Start, EndDate = prev2End,
                    Status = "HardLocked", GlLocked = true, TaxLocked = true,
                    ClosedBy = "chief_acc", ClosedAt = prev2End.AddDays(5)
                },
                new FiscalPeriod
                {
                    OrgId = orgId, FiscalYear = prevMonthStart.Year,
                    PeriodCode = prevMonthStart.ToString("yyyy-MM"),
                    PeriodName = $"Tháng {prevMonthStart:MM/yyyy}",
                    PeriodType = "Month", StartDate = prevMonthStart, EndDate = prevMonthEnd,
                    Status = "Open", GlLocked = false, TaxLocked = false
                },
                new FiscalPeriod
                {
                    OrgId = orgId, FiscalYear = curMonthStart.Year,
                    PeriodCode = curMonthStart.ToString("yyyy-MM"),
                    PeriodName = $"Tháng {curMonthStart:MM/yyyy}",
                    PeriodType = "Month", StartDate = curMonthStart, EndDate = curMonthEnd,
                    Status = "Open", GlLocked = false, TaxLocked = false
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.ArApInvoices.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var partners = await db.Partners.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync();
            var pTiktok = partners.FirstOrDefault(p => p.PartnerCode == "KH-TIKTOK");
            var pShopee = partners.FirstOrDefault(p => p.PartnerCode == "KH-SHOPEE");
            var pCreta = partners.FirstOrDefault(p => p.PartnerCode == "KH-AUTO-CRETA");
            var pThanhDat = partners.FirstOrDefault(p => p.PartnerCode == "KH-LE-HN");
            var pSz = partners.FirstOrDefault(p => p.PartnerCode == "NCC-SZ-HUB");
            var pHoangHa = partners.FirstOrDefault(p => p.PartnerCode == "NCC-HOANGHA");

            var invs = new List<ArApInvoice>
            {
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-TT-2026-001", InvoiceKind = "AR",
                    PartnerId = pTiktok?.Id ?? 0, PartnerCode = pTiktok?.PartnerCode ?? "KH-TIKTOK",
                    PartnerName = pTiktok?.PartnerName ?? "TikTok Shop VN", PartnerTaxCode = pTiktok?.TaxCode,
                    InvoiceDate = t.AddDays(-18), DueDate = t.AddDays(-3),
                    Subtotal = 140_000_000m, VatRate = 10m, VatAmount = 14_000_000m, TotalAmount = 154_000_000m,
                    PaidAmount = 154_000_000m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "TTS", Status = "Paid", CqtCode = "CQT-2026-001881", HiloSyncStatus = "CQT_ACCEPTED",
                    HiloSyncedAt = t.AddDays(-17), Notes = "HĐĐT đối soát ví TikTok Shop"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-SP-2026-002", InvoiceKind = "AR",
                    PartnerId = pShopee?.Id ?? 0, PartnerCode = pShopee?.PartnerCode ?? "KH-SHOPEE",
                    PartnerName = pShopee?.PartnerName ?? "Shopee Mall VN", PartnerTaxCode = pShopee?.TaxCode,
                    InvoiceDate = t.AddDays(-45), DueDate = t.AddDays(-15),
                    Subtotal = 100_000_000m, VatRate = 10m, VatAmount = 10_000_000m, TotalAmount = 110_000_000m,
                    PaidAmount = 92_400_000m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "SHOPEE", Status = "PartiallyPaid", CqtCode = "CQT-2026-001892", HiloSyncStatus = "CQT_ACCEPTED",
                    HiloSyncedAt = t.AddDays(-44), Notes = "Còn phải thu cấn trừ hoàn COD 17.6tr"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-SR-2026-088", InvoiceKind = "AR",
                    PartnerId = pCreta?.Id ?? 0, PartnerCode = pCreta?.PartnerCode ?? "KH-AUTO-CRETA",
                    PartnerName = pCreta?.PartnerName ?? "Minh Phát Auto", PartnerTaxCode = pCreta?.TaxCode,
                    InvoiceDate = t.AddDays(-8), DueDate = t.AddDays(22),
                    Subtotal = 650_000_000m, VatRate = 10m, VatAmount = 65_000_000m, TotalAmount = 715_000_000m,
                    PaidAmount = 215_000_000m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "SHOWROOM", Status = "PartiallyPaid", CqtCode = "CQT-2026-002088", HiloSyncStatus = "CQT_ACCEPTED",
                    HiloSyncedAt = t.AddDays(-8), Notes = "Xe Hyundai Creta — đã đặt cọc 215tr, chờ giải ngân NH 500tr"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-TD-2026-099", InvoiceKind = "AR",
                    PartnerId = pThanhDat?.Id ?? 0, PartnerCode = pThanhDat?.PartnerCode ?? "KH-LE-HN",
                    PartnerName = pThanhDat?.PartnerName ?? "Vận tải Thành Đạt", PartnerTaxCode = pThanhDat?.TaxCode,
                    InvoiceDate = t.AddDays(-105), DueDate = t.AddDays(-75),
                    Subtotal = 300_000_000m, VatRate = 10m, VatAmount = 30_000_000m, TotalAmount = 330_000_000m,
                    PaidAmount = 200_000_000m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "HQ", Status = "PartiallyPaid", HiloSyncStatus = "NOT_SENT",
                    Notes = "Công nợ quá hạn >60 ngày cần đôn đốc thu hồi"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "PN-NK-2026-01", InvoiceKind = "AP",
                    PartnerId = pSz?.Id ?? 0, PartnerCode = pSz?.PartnerCode ?? "NCC-SZ-HUB",
                    PartnerName = pSz?.PartnerName ?? "Shenzhen TechLink", PartnerTaxCode = pSz?.TaxCode,
                    InvoiceDate = t.AddDays(-24), DueDate = t.AddDays(21),
                    Subtotal = 188_700_000m, VatRate = 10m, VatAmount = 18_870_000m, TotalAmount = 207_570_000m,
                    PaidAmount = 22_570_000m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "TTS", Status = "PartiallyPaid",
                    Notes = "Tờ khai nhập khẩu VNACCS — đã nộp thuế NK/VAT 22.57tr, còn nợ NCC 185tr"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-AP-2026-012", InvoiceKind = "AP",
                    PartnerId = pHoangHa?.Id ?? 0, PartnerCode = pHoangHa?.PartnerCode ?? "NCC-HOANGHA",
                    PartnerName = pHoangHa?.PartnerName ?? "Hoàng Hà Logistics", PartnerTaxCode = pHoangHa?.TaxCode,
                    InvoiceDate = t.AddDays(-65), DueDate = t.AddDays(-35),
                    Subtotal = 200_000_000m, VatRate = 10m, VatAmount = 20_000_000m, TotalAmount = 220_000_000m,
                    PaidAmount = 0m, PaymentMethod = "BankTransfer", VatEligible = true,
                    CostCenterCode = "HQ", Status = "Issued",
                    Notes = "Hóa đơn nhập kho PN-001 quá hạn 31-60 ngày"
                },
                new()
                {
                    OrgId = orgId, InvoiceNo = "HD-AP-CASH-019", InvoiceKind = "AP",
                    PartnerId = pHoangHa?.Id ?? 0, PartnerCode = pHoangHa?.PartnerCode ?? "NCC-HOANGHA",
                    PartnerName = pHoangHa?.PartnerName ?? "Hoàng Hà Logistics", PartnerTaxCode = pHoangHa?.TaxCode,
                    InvoiceDate = t.AddDays(-5), DueDate = t.AddDays(10),
                    Subtotal = 6_000_000m, VatRate = 10m, VatAmount = 600_000m, TotalAmount = 6_600_000m,
                    PaidAmount = 6_600_000m, PaymentMethod = "Cash", VatEligible = false,
                    CostCenterCode = "HQ", Status = "Paid",
                    Notes = "Chi tiền mặt >= 5tr — không đủ ĐK khấu trừ VAT 1331 theo Luật 48/2024/QH15"
                }
            };
            db.ArApInvoices.AddRange(invs);
            await db.SaveChangesAsync();

            var invCreta = invs.First(x => x.InvoiceNo == "HD-SR-2026-088");
            var invTd = invs.First(x => x.InvoiceNo == "HD-TD-2026-099");
            db.PaymentAllocations.AddRange(
                new PaymentAllocation
                {
                    OrgId = orgId, AllocationNo = "PT-2026-001", PaymentDate = t.AddDays(-8),
                    InvoiceId = invCreta.Id, InvoiceNo = invCreta.InvoiceNo, PartnerId = invCreta.PartnerId,
                    PaymentKind = "Receipt", Amount = 215_000_000m, PaymentMethod = "BankTransfer", BankRef = "VCB-998811",
                    Notes = "Đặt cọc Hyundai Creta"
                },
                new PaymentAllocation
                {
                    OrgId = orgId, AllocationNo = "PT-2026-002", PaymentDate = t.AddDays(-5),
                    InvoiceId = invTd.Id, InvoiceNo = invTd.InvoiceNo, PartnerId = invTd.PartnerId,
                    PaymentKind = "Receipt", Amount = 200_000_000m, PaymentMethod = "BankTransfer", BankRef = "UNC-001",
                    Notes = "Thu đợt 1 công nợ Thành Đạt"
                }
            );
            await db.SaveChangesAsync();
        }

        await SeedWave2And3DataAsync(db, orgId);
    }

    private static async Task SeedWave2And3DataAsync(AppDbContext db, Guid orgId)
    {
        var t = DateTime.Today;
        var partners = await db.Partners.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync();
        var costCenters = await db.CostCenters.IgnoreQueryFilters().Where(c => c.OrgId == orgId).ToListAsync();

        if (!await db.BankAccounts.IgnoreQueryFilters().AnyAsync(b => b.OrgId == orgId))
        {
            db.BankAccounts.AddRange(
                new BankAccount { OrgId = orgId, Code = "TM-VND", AccountKind = "Cash", BankCode = "CASH", BankName = "Quỹ Tiền mặt tại công ty", BranchName = "Trụ sở Cầu Giấy", AccountNumber = "QUY-TM-01", AccountHolder = "VinaCore Enterprise", CurrencyCode = "VND", GlAccountCode = "111", OpeningBalance = 120_000_000m, IsDefault = true },
                new BankAccount { OrgId = orgId, Code = "VCB-VND", AccountKind = "Bank", BankCode = "VCB", BankName = "Vietcombank — CN Thăng Long", BranchName = "Hà Nội", AccountNumber = "0011008899123", AccountHolder = "CTY CP VINACORE ENTERPRISE", CurrencyCode = "VND", GlAccountCode = "112", OpeningBalance = 450_000_000m, VietQrBin = "970436", IsDefault = true },
                new BankAccount { OrgId = orgId, Code = "TCB-VND", AccountKind = "Bank", BankCode = "TCB", BankName = "Techcombank — CN Hoàng Quốc Việt", BranchName = "Hà Nội", AccountNumber = "1903668899001", AccountHolder = "CTY CP VINACORE ENTERPRISE", CurrencyCode = "VND", GlAccountCode = "112", OpeningBalance = 280_000_000m, VietQrBin = "970407" },
                new BankAccount { OrgId = orgId, Code = "VCB-USD", AccountKind = "Bank", BankCode = "VCB", BankName = "Vietcombank Ngoại tệ USD", BranchName = "Sở Giao dịch", AccountNumber = "0011378899456", AccountHolder = "VINACORE ENTERPRISE JSC", CurrencyCode = "USD", GlAccountCode = "1122", OpeningBalance = 365_250_000m, VietQrBin = "970436" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.BankStatementLines.IgnoreQueryFilters().AnyAsync(b => b.OrgId == orgId))
        {
            var vcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "VCB-VND");
            var tcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "TCB-VND");
            var pShopee = partners.FirstOrDefault(p => p.PartnerCode == "KH-SHOPEE");
            var pCreta = partners.FirstOrDefault(p => p.PartnerCode == "KH-AUTO-CRETA");
            var pThanhDat = partners.FirstOrDefault(p => p.PartnerCode == "KH-LE-HN");
            db.BankStatementLines.AddRange(
                new BankStatementLine { OrgId = orgId, BankAccountId = vcb?.Id ?? 0, BankAccountCode = "VCB-VND", TxnDate = t.AddDays(-12), RefNo = "VCB-SAN-1205", PartnerId = pShopee?.Id, CounterpartyName = "SHOPEE PAYOUT", Description = "Giải ngân ví TikTok Shop & Shopee Mall UNC-SAN-1205", Inflow = 233_750_000m, Outflow = 0m, MatchStatus = "AutoMatched" },
                new BankStatementLine { OrgId = orgId, BankAccountId = vcb?.Id ?? 0, BankAccountCode = "VCB-VND", TxnDate = t.AddDays(-8), RefNo = "VCB-998811", PartnerId = pCreta?.Id, CounterpartyName = "MINH PHAT AUTO", Description = "Đặt cọc Hyundai Creta HD-SR-2026-088", Inflow = 215_000_000m, Outflow = 0m, MatchStatus = "AutoMatched" },
                new BankStatementLine { OrgId = orgId, BankAccountId = vcb?.Id ?? 0, BankAccountCode = "VCB-VND", TxnDate = t.AddDays(-2), RefNo = "VCB-SP-2602", PartnerId = pShopee?.Id, CounterpartyName = "SHOPEE VIETNAM", Description = "Thanh toán công nợ còn lại HD-SP-2026-002", Inflow = 17_600_000m, Outflow = 0m, MatchStatus = "Unmatched" },
                new BankStatementLine { OrgId = orgId, BankAccountId = tcb?.Id ?? 0, BankAccountCode = "TCB-VND", TxnDate = t.AddDays(-3), RefNo = "UNC-LUONG-11", CounterpartyName = "CHI LUONG T11", Description = "Chi lương nhân viên & KTV xưởng RO tháng 11", Inflow = 0m, Outflow = 79_800_000m, MatchStatus = "AutoMatched" },
                new BankStatementLine { OrgId = orgId, BankAccountId = tcb?.Id ?? 0, BankAccountCode = "TCB-VND", TxnDate = t.AddDays(-1), RefNo = "TCB-TD-2609", PartnerId = pThanhDat?.Id, CounterpartyName = "VAN TAI THANH DAT", Description = "Thu nợ đợt 2 HD-TD-2026-099", Inflow = 65_000_000m, Outflow = 0m, MatchStatus = "Unmatched" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.FixedAssets.IgnoreQueryFilters().AnyAsync(f => f.OrgId == orgId))
        {
            var ccShow = costCenters.FirstOrDefault(c => c.Code == "SHOWROOM");
            var ccHq = costCenters.FirstOrDefault(c => c.Code == "HQ");
            var ccRo = costCenters.FirstOrDefault(c => c.Code == "RO");
            var ccTts = costCenters.FirstOrDefault(c => c.Code == "TTS");

            db.FixedAssets.AddRange(
                new FixedAsset
                {
                    OrgId = orgId, AssetCode = "TSCD-211-01", AssetName = "Xe nâng kho điện Toyota 2.5T",
                    AssetGroup = "Tangible_211", AcquireDate = t.AddMonths(-6), StartDepDate = t.AddMonths(-6),
                    OriginalCost = 420_000_000m, ResidualValue = 0m, UsefulLifeMonths = 60,
                    MonthlyDepreciation = 7_000_000m, AccumulatedDep = 42_000_000m, NetBookValue = 378_000_000m,
                    AssetAccount = "211", DepAccount = "214", ExpenseAccount = "641",
                    CostCenterId = ccTts?.Id, CostCenterCode = "TTS", Status = "InUse"
                },
                new FixedAsset
                {
                    OrgId = orgId, AssetCode = "TSCD-211-02", AssetName = "Hệ thống Cầu nâng 2 trụ & Thiết bị chẩn đoán RO",
                    AssetGroup = "Tangible_211", AcquireDate = t.AddMonths(-10), StartDepDate = t.AddMonths(-10),
                    OriginalCost = 360_000_000m, ResidualValue = 0m, UsefulLifeMonths = 60,
                    MonthlyDepreciation = 6_000_000m, AccumulatedDep = 60_000_000m, NetBookValue = 300_000_000m,
                    AssetAccount = "211", DepAccount = "214", ExpenseAccount = "642",
                    CostCenterId = ccRo?.Id, CostCenterCode = "RO", Status = "InUse"
                },
                new FixedAsset
                {
                    OrgId = orgId, AssetCode = "TSCD-213-01", AssetName = "Bản quyền Phần mềm Kế toán & Hóa đơn ĐT Enterprise",
                    AssetGroup = "Intangible_213", AcquireDate = t.AddMonths(-4), StartDepDate = t.AddMonths(-4),
                    OriginalCost = 144_000_000m, ResidualValue = 0m, UsefulLifeMonths = 36,
                    MonthlyDepreciation = 4_000_000m, AccumulatedDep = 16_000_000m, NetBookValue = 128_000_000m,
                    AssetAccount = "213", DepAccount = "214", ExpenseAccount = "642",
                    CostCenterId = ccHq?.Id, CostCenterCode = "HQ", Status = "InUse"
                },
                new FixedAsset
                {
                    OrgId = orgId, AssetCode = "CCDC-242-01", AssetName = "Chi phí cải tạo nội thất & Bảng hiệu Showroom Giải Phóng",
                    AssetGroup = "Prepaid_242", AcquireDate = t.AddMonths(-3), StartDepDate = t.AddMonths(-3),
                    OriginalCost = 96_000_000m, ResidualValue = 0m, UsefulLifeMonths = 24,
                    MonthlyDepreciation = 4_000_000m, AccumulatedDep = 12_000_000m, NetBookValue = 84_000_000m,
                    AssetAccount = "242", DepAccount = "242", ExpenseAccount = "641",
                    CostCenterId = ccShow?.Id, CostCenterCode = "SHOWROOM", Status = "InUse"
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.DepreciationRuns.IgnoreQueryFilters().AnyAsync(r => r.OrgId == orgId))
        {
            var prevPeriod = t.AddMonths(-2).ToString("yyyy-MM");
            var assets = await db.FixedAssets.IgnoreQueryFilters().Where(a => a.OrgId == orgId).ToListAsync();
            var run = new DepreciationRun
            {
                OrgId = orgId, PeriodCode = prevPeriod, RunDate = new DateTime(t.Year, t.Month, 1).AddMonths(-1).AddDays(-1),
                AssetCount = assets.Count, TotalDepreciation = assets.Sum(a => a.MonthlyDepreciation),
                EntryNo = "KH-" + prevPeriod, RunBy = "chief_acc", Status = "Posted",
                Notes = $"Khấu hao TSCĐ & phân bổ CCDC TT45 kỳ {prevPeriod}",
                Lines = assets.Select(a => new DepreciationRunLine
                {
                    OrgId = orgId, FixedAssetId = a.Id, AssetCode = a.AssetCode, AssetName = a.AssetName,
                    CostCenterCode = a.CostCenterCode ?? "HQ", ExpenseAccount = a.ExpenseAccount,
                    DepAccount = a.DepAccount, DepAmount = a.MonthlyDepreciation, ClosingNbv = a.NetBookValue
                }).ToList()
            };
            db.DepreciationRuns.Add(run);
            await db.SaveChangesAsync();
        }

        if (!await db.CurrencyRates.IgnoreQueryFilters().AnyAsync(c => c.OrgId == orgId))
        {
            db.CurrencyRates.AddRange(
                new CurrencyRate { OrgId = orgId, CurrencyCode = "VND", CurrencyName = "Việt Nam Đồng", DecimalPlaces = 0, EffectiveDate = t, BuyRate = 1m, SellRate = 1m, BookRate = 1m, ClosingRate = 1m, Source = "SBV", IsBaseCurrency = true },
                new CurrencyRate { OrgId = orgId, CurrencyCode = "USD", CurrencyName = "Đô la Mỹ (USD)", DecimalPlaces = 2, EffectiveDate = t, BuyRate = 25_280m, SellRate = 25_450m, BookRate = 25_100m, ClosingRate = 25_420m, Source = "VCB" },
                new CurrencyRate { OrgId = orgId, CurrencyCode = "CNY", CurrencyName = "Nhân dân tệ (CNY)", DecimalPlaces = 2, EffectiveDate = t, BuyRate = 3_480m, SellRate = 3_560m, BookRate = 3_460m, ClosingRate = 3_525m, Source = "VCB" },
                new CurrencyRate { OrgId = orgId, CurrencyCode = "EUR", CurrencyName = "Đồng Euro (EUR)", DecimalPlaces = 2, EffectiveDate = t, BuyRate = 26_750m, SellRate = 27_400m, BookRate = 26_900m, ClosingRate = 27_120m, Source = "VCB" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.FxMonetaryBalances.IgnoreQueryFilters().AnyAsync(f => f.OrgId == orgId))
        {
            db.FxMonetaryBalances.AddRange(
                new FxMonetaryBalance { OrgId = orgId, AccountCode = "1122", AccountName = "Tiền gửi ngoại tệ VCB USD", PartnerCode = "VCB-USD", PartnerName = "Vietcombank Ngoại tệ", CurrencyCode = "USD", IsAssetSide = true, ForeignAmount = 14_550m, BookRate = 25_100m },
                new FxMonetaryBalance { OrgId = orgId, AccountCode = "331", AccountName = "Phải trả nhà cung cấp nhập khẩu USD", PartnerCode = "NCC-SZ-HUB", PartnerName = "Shenzhen TechLink Electronics", CurrencyCode = "USD", IsAssetSide = false, ForeignAmount = 7_370m, BookRate = 25_100m },
                new FxMonetaryBalance { OrgId = orgId, AccountCode = "331", AccountName = "Phải trả quảng cáo Meta Ireland (FCT)", PartnerCode = "NCC-META-FCT", PartnerName = "Meta Platforms Ireland", CurrencyCode = "USD", IsAssetSide = false, ForeignAmount = 1_600m, BookRate = 25_150m }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.TaxCodeConfigs.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            db.TaxCodeConfigs.AddRange(
                new TaxCodeConfig { OrgId = orgId, TaxCode = "VAT10", TaxName = "Thuế GTGT 10% (Chuẩn)", TaxType = "VAT", RatePercent = 10m, InputAccountCode = "1331", OutputAccountCode = "33311", RequireNonCashOverAmount = 5_000_000m },
                new TaxCodeConfig { OrgId = orgId, TaxCode = "VAT8", TaxName = "Thuế GTGT 8% (Nghị quyết giảm thuế)", TaxType = "VAT", RatePercent = 8m, InputAccountCode = "1331", OutputAccountCode = "33311", RequireNonCashOverAmount = 5_000_000m },
                new TaxCodeConfig { OrgId = orgId, TaxCode = "VAT5", TaxName = "Thuế GTGT 5%", TaxType = "VAT", RatePercent = 5m, InputAccountCode = "1331", OutputAccountCode = "33311", RequireNonCashOverAmount = 5_000_000m },
                new TaxCodeConfig { OrgId = orgId, TaxCode = "VAT0", TaxName = "Thuế GTGT 0% (Xuất khẩu)", TaxType = "VAT", RatePercent = 0m, InputAccountCode = "1331", OutputAccountCode = "33311", RequireNonCashOverAmount = 5_000_000m },
                new TaxCodeConfig { OrgId = orgId, TaxCode = "FCT55", TaxName = "Thuế Nhà thầu nước ngoài (5% GTGT + 5% TNDN)", TaxType = "FCT", RatePercent = 5m, FctCitPercent = 5m, InputAccountCode = "1331", OutputAccountCode = "3338", RequireNonCashOverAmount = 0m },
                new TaxCodeConfig { OrgId = orgId, TaxCode = "TNCN10", TaxName = "Khấu trừ TNCN KOC vãng lai 10% (>= 2tr)", TaxType = "PIT", RatePercent = 10m, InputAccountCode = "3335", OutputAccountCode = "3335", RequireNonCashOverAmount = 2_000_000m }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.TaxDeclarations.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var prevP = t.AddMonths(-1);
            var prevStart = new DateTime(prevP.Year, prevP.Month, 1);
            var prevEnd = prevStart.AddMonths(1).AddDays(-1);
            db.TaxDeclarations.Add(new TaxDeclaration
            {
                OrgId = orgId, DeclarationNo = $"TK-01GTGT-{prevP:yyyyMM}", FormCode = "01/GTGT",
                PeriodCode = prevP.ToString("yyyy-MM"), FromDate = prevStart, ToDate = prevEnd,
                CarryForwardPrev22 = 0m, InputTaxable23 = 188_700_000m, InputVat24 = 18_870_000m,
                EligibleInputVat25 = 18_870_000m, OutputTaxable34 = 240_000_000m, OutputVat35 = 24_000_000m,
                TaxPayable40 = 5_130_000m, CarryForwardNext43 = 0m, Tt78AcceptedCount = 2,
                Status = "Submitted", SubmittedAt = prevEnd.AddDays(12),
                Notes = "Tờ khai 01/GTGT kỳ trước đã đối chiếu TT78 & nộp NSNN"
            });
            await db.SaveChangesAsync();
        }

        if (!await db.OpeningBalances.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var yr = t.Year;
            db.OpeningBalances.AddRange(
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "111", AccountName = "Tiền mặt tại quỹ", DebitVnd = 120_000_000m, IsLocked = true },
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "112", AccountName = "Tiền gửi ngân hàng VCB/TCB", DebitVnd = 730_000_000m, IsLocked = true },
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "156", AccountName = "Hàng hóa tồn kho đầu năm", DebitVnd = 150_000_000m, IsLocked = true },
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "211", AccountName = "TSCĐ hữu hình đầu kỳ", DebitVnd = 780_000_000m, IsLocked = true },
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "214", AccountName = "Hao mòn lũy kế đầu kỳ", CreditVnd = 102_000_000m, IsLocked = true },
                new OpeningBalance { OrgId = orgId, FiscalYear = yr, AccountCode = "411", AccountName = "Vốn góp chủ sở hữu đầu năm", CreditVnd = 1_678_000_000m, IsLocked = true }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.AccountingItems.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            db.AccountingItems.AddRange(
                new AccountingItem { OrgId = orgId, Sku = "SKU-DEN-26", ItemName = "Đèn màn hình LED Pro USB-C", ItemType = "Goods", Unit = "Bộ", CostingMethod = "WeightedAvg", InventoryAccount = "156", RevenueAccount = "511", CogsAccount = "632", StandardCost = 850_000m, StockQty = 240m },
                new AccountingItem { OrgId = orgId, Sku = "SKU-HUB-08", ItemName = "Hub USB-C 8-in-1 Aluminum", ItemType = "Goods", Unit = "Cái", CostingMethod = "WeightedAvg", InventoryAccount = "156", RevenueAccount = "511", CogsAccount = "632", StandardCost = 420_000m, StockQty = 380m },
                new AccountingItem { OrgId = orgId, Sku = "CAR-CRETA-26", ItemName = "Xe ô tô Hyundai Creta 1.5 Đặc biệt", ItemType = "Vehicle", Unit = "Xe", CostingMethod = "FIFO", InventoryAccount = "156", RevenueAccount = "511", CogsAccount = "632", StandardCost = 585_000_000m, StockQty = 3m },
                new AccountingItem { OrgId = orgId, Sku = "PT-LOC-40K", ItemName = "Bộ phụ tùng bảo dưỡng định kỳ 40.000km", ItemType = "Material", Unit = "Bộ", CostingMethod = "WeightedAvg", InventoryAccount = "152", RevenueAccount = "511", CogsAccount = "632", StandardCost = 1_850_000m, StockQty = 65m },
                new AccountingItem { OrgId = orgId, Sku = "DV-RO-BH", ItemName = "Dịch vụ sửa chữa & bảo hành RO", ItemType = "Service", Unit = "Lệnh", CostingMethod = "WeightedAvg", InventoryAccount = "156", RevenueAccount = "511", CogsAccount = "632", StandardCost = 1_200_000m, StockQty = 0m }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.PostingTemplates.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            db.PostingTemplates.AddRange(
                new PostingTemplate { OrgId = orgId, TemplateCode = "TPL-SALES-AR", TemplateName = "Bán hàng ghi nhận công nợ & VAT đầu ra", SourceApp = "MiniSales", DebitAccount = "131", CreditAccount = "511", TaxAccount = "33311", AutoPostMode = "AutoPost" },
                new PostingTemplate { OrgId = orgId, TemplateCode = "TPL-ECOM-FEE", TemplateName = "Giải ngân ví TikTok/Shopee & cấn trừ phí sàn", SourceApp = "DropshipOpsVN", DebitAccount = "112", CreditAccount = "131", TaxAccount = "1331", AutoPostMode = "AutoPost" },
                new PostingTemplate { OrgId = orgId, TemplateCode = "TPL-WMS-COGS", TemplateName = "Xuất kho bán hàng ghi nhận giá vốn BQGQ", SourceApp = "MiniWMS", DebitAccount = "632", CreditAccount = "156", AutoPostMode = "AutoPost" },
                new PostingTemplate { OrgId = orgId, TemplateCode = "TPL-HRM-PAY", TemplateName = "Hạch toán bảng lương & khấu trừ TNCN", SourceApp = "MiniHRM", DebitAccount = "642", CreditAccount = "334", TaxAccount = "3335", AutoPostMode = "Draft" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.IntegrationInboxEvents.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            db.IntegrationInboxEvents.AddRange(
                new IntegrationInboxEvent { OrgId = orgId, EventId = "EVT-DS-2026-1201", SourceApp = "DropshipOpsVN", EventType = "ORDER_DELIVERED", RefNo = "TT-2026-1201", Description = "Đồng bộ phiên đối soát TikTok Shop kỳ T12", Amount = 154_000_000m, Status = "Processed", ReceivedAt = t.AddDays(-18), ProcessedAt = t.AddDays(-18) },
                new IntegrationInboxEvent { OrgId = orgId, EventId = "EVT-SR-2026-088", SourceApp = "MiniShowroom", EventType = "VEHICLE_SOLD", RefNo = "HD-SR-2026-088", Description = "Bàn giao xe Hyundai Creta — xuất HĐĐT", Amount = 715_000_000m, Status = "Processed", ReceivedAt = t.AddDays(-8), ProcessedAt = t.AddDays(-8) },
                new IntegrationInboxEvent { OrgId = orgId, EventId = "EVT-WMS-2026-09", SourceApp = "MiniWMS", EventType = "COGS_ISSUE", RefNo = "XK-TM-1202", Description = "Xuất kho giá vốn đơn hàng TMĐT", Amount = 138_000_000m, Status = "Processed", ReceivedAt = t.AddDays(-16), ProcessedAt = t.AddDays(-16) },
                new IntegrationInboxEvent { OrgId = orgId, EventId = "EVT-TVAN-2026-88", SourceApp = "QinvoiceLite", EventType = "TT78_CQT_SIGNED", RefNo = "HD-SR-2026-088", Description = "Cấp mã CQT XML TT78 2.1.0 thành công", Amount = 715_000_000m, Status = "Processed", ReceivedAt = t.AddDays(-8), ProcessedAt = t.AddDays(-8) }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.BankAutoClearingRules.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var vcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "VCB-VND");
            var tcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "TCB-VND");
            db.BankAutoClearingRules.AddRange(
                new BankAutoClearingRule
                {
                    OrgId = orgId, RuleCode = "ACR-VIETQR-AR",
                    RuleName = "Gạch nợ tự động VietQR theo mã hóa đơn AR (HD-...)",
                    BankAccountId = null, BankCode = "ALL",
                    RegexPattern = @"(HD-[A-Z0-9]+-\d{4}-\d{2,5}|HD-\d{4}-\d{2,5})",
                    MatchField = "Description", DebitAccountCode = "112", CreditAccountCode = "131",
                    AmountToleranceVnd = 2000m, Priority = 1, AutoPost = true, IsActive = true,
                    Notes = "Trích xuất mã hóa đơn từ nội dung chuyển khoản VietQR NAPAS 247 và lập Phiếu thu Nợ 112 / Có 131"
                },
                new BankAutoClearingRule
                {
                    OrgId = orgId, RuleCode = "ACR-ECOM-SP-TT",
                    RuleName = "Đối soát tiền sàn TMĐT Shopee / TikTok (HD-SP / HD-TT)",
                    BankAccountId = null, BankCode = "VCB",
                    RegexPattern = @"(HD-(?:SP|TT)-\d{4}-\d{3,5})",
                    MatchField = "Both", DebitAccountCode = "112", CreditAccountCode = "131",
                    AmountToleranceVnd = 5000m, Priority = 2, AutoPost = true, IsActive = true,
                    Notes = "Khớp khoản giải ngân ví sàn TMĐT vào tài khoản Vietcombank"
                },
                new BankAutoClearingRule
                {
                    OrgId = orgId, RuleCode = "ACR-TCB-DEBT",
                    RuleName = "Thu nợ quá hạn qua Techcombank (HD-TD / HD-SR)",
                    BankAccountId = null, BankCode = "TCB",
                    RegexPattern = @"(HD-(?:TD|SR)-\d{4}-\d{3,5})",
                    MatchField = "Description", DebitAccountCode = "112", CreditAccountCode = "131",
                    AmountToleranceVnd = 1000m, Priority = 3, AutoPost = true, IsActive = true,
                    Notes = "Gạch nợ công nợ B2B / Showroom chuyển khoản qua Techcombank"
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.ArDunningSchedules.IgnoreQueryFilters().AnyAsync(x => x.OrgId == orgId))
        {
            var openAr = (await db.ArApInvoices.IgnoreQueryFilters()
                .Where(i => i.OrgId == orgId && i.InvoiceKind == "AR" && i.Status != "Draft" && i.Status != "Cancelled")
                .ToListAsync())
                .Where(i => i.RemainingAmount > 0)
                .ToList();
            var vcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "VCB-VND");
            var bin = vcb?.VietQrBin ?? "970436";
            var accNo = vcb?.AccountNumber ?? "0011008899123";
            var accName = vcb?.AccountHolder ?? "CTY CP VINACORE ENTERPRISE";
            var allPartners = await db.Partners.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync();

            var idx = 1;
            foreach (var inv in openAr)
            {
                var remain = inv.RemainingAmount;
                var days = Math.Max(0, (t - inv.DueDate.Date).Days);
                var bucket = days <= 0 ? "Trong hạn" : days <= 30 ? "1-30 ngày" : days <= 60 ? "31-60 ngày" : days <= 90 ? "61-90 ngày" : ">90 ngày";
                var level = days > 60 ? 4 : days > 30 ? 3 : days > 0 ? 2 : 1;
                var stage = level switch { 1 => "Nhắc nhẹ trước hạn", 2 => "Nhắc lần 1 + VietQR", 3 => "Cảnh báo quá hạn lần 2", _ => "Chuyển thu hồi công nợ" };
                var p = allPartners.FirstOrDefault(x => x.Id == inv.PartnerId);
                var addInfo = $"TT {inv.InvoiceNo} {inv.PartnerCode}".Trim();
                db.ArDunningSchedules.Add(new ArDunningSchedule
                {
                    OrgId = orgId,
                    ScheduleCode = $"DUN-{t:yyMM}-{idx:D4}",
                    InvoiceId = inv.Id,
                    InvoiceNo = inv.InvoiceNo,
                    PartnerId = inv.PartnerId,
                    PartnerCode = inv.PartnerCode,
                    PartnerName = inv.PartnerName,
                    ContactEmail = p?.Email ?? "ketoan@doitac.vn",
                    ContactPhone = p?.Phone ?? "0909112233",
                    DueDate = inv.DueDate,
                    DaysOverdue = days,
                    AgingBucket = bucket,
                    StageLevel = level,
                    EscalationStage = stage,
                    Channel = "Email Brevo + Zalo ZNS",
                    RemainingAmount = remain,
                    BankBin = bin,
                    BankAccountNo = accNo,
                    BankAccountName = accName,
                    VietQrUrl = Services.VietQrPayloadHelper.BuildVietQrImageUrl(bin, accNo, remain, addInfo, accName),
                    VietQrPayload = Services.VietQrPayloadHelper.BuildEmvCoPayload(bin, accNo, (long)Math.Round(remain, 0), inv.InvoiceNo, accName),
                    Status = days > 60 ? "Escalated" : "Pending",
                    SentCount = days > 0 ? 1 : 0,
                    LastSentAt = days > 0 ? t.AddDays(-1) : null,
                    NextRunDate = t.AddDays(days > 30 ? 1 : 3),
                    Notes = inv.Notes
                });
                idx++;
            }
            if (idx > 1) await db.SaveChangesAsync();
        }

        await SeedDunningAndRecurringAsync(db, orgId, t);
    }

    private static async Task SeedDunningAndRecurringAsync(AppDbContext db, Guid orgId, DateTime t)
    {
        var vcb = await db.BankAccounts.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.OrgId == orgId && b.Code == "VCB-VND");
        var bin = vcb?.VietQrBin ?? "970436";
        var accNo = vcb?.AccountNumber ?? "0011008899123";
        var accName = vcb?.AccountHolder ?? "CTY CP VINACORE ENTERPRISE";

        if (!await db.DunningPolicies.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            var pStd = new DunningPolicy
            {
                OrgId = orgId,
                PolicyCode = "DUN-STD-01",
                PolicyName = "Chính sách Nhắc nợ B2B Chuẩn (T-3 → T+30)",
                Description = "Lịch nhắc nợ tự động 4 mốc trước & sau hạn kèm mã VietQR NAPAS 247 và lãi chậm trả 0.05%/ngày sau 3 ngày ân hạn.",
                IsDefault = true,
                IsActive = true,
                AutoRunEnabled = true,
                GracePeriodDays = 3,
                DailyLateFeeRatePct = 0.05m,
                MaxLateFeeRatePct = 10.0m,
                LateFeeFlatVnd = 0m,
                IncludeVietQr = true,
                BankBin = bin,
                BankAccountNo = accNo,
                BankAccountName = accName,
                Stages =
                [
                    new DunningStage
                    {
                        OrgId = orgId, StageOrder = 1, StageCode = "T_MINUS_3",
                        StageName = "Nhắc nhẹ trước hạn (T-3)", OffsetDays = -3,
                        Channel = "Email Brevo",
                        SubjectTemplate = "[Nhắc trước hạn] Hóa đơn {InvoiceNo} sắp đến hạn thanh toán",
                        BodyTemplate = "Kính gửi {PartnerName}, hóa đơn {InvoiceNo} trị giá {TotalPayable}đ sẽ đến hạn thanh toán sau 3 ngày.",
                        ApplyLateFee = false, LateFeeRatePct = 0m, EscalateToLegal = false, IsActive = true
                    },
                    new DunningStage
                    {
                        OrgId = orgId, StageOrder = 2, StageCode = "T_PLUS_3",
                        StageName = "Nhắc lần 1 quá hạn + VietQR (T+3)", OffsetDays = 3,
                        Channel = "Email Brevo + Zalo ZNS",
                        SubjectTemplate = "[Quá hạn 3 ngày] Đề nghị thanh toán HĐ {InvoiceNo}",
                        BodyTemplate = "Kính gửi {PartnerName}, hóa đơn {InvoiceNo} đã quá hạn {DaysOverdue} ngày. Vui lòng quét mã VietQR để tất toán {TotalPayable}đ.",
                        ApplyLateFee = false, LateFeeRatePct = 0m, EscalateToLegal = false, IsActive = true
                    },
                    new DunningStage
                    {
                        OrgId = orgId, StageOrder = 3, StageCode = "T_PLUS_10",
                        StageName = "Cảnh báo quá hạn + Phí chậm trả (T+10)", OffsetDays = 10,
                        Channel = "Email Brevo + Zalo ZNS",
                        SubjectTemplate = "[Cảnh báo quá hạn] HĐ {InvoiceNo} phát sinh lãi chậm trả",
                        BodyTemplate = "Hóa đơn {InvoiceNo} đã quá hạn {DaysOverdue} ngày. Phí chậm trả tạm tính {LateFee}đ, tổng cần thanh toán {TotalPayable}đ.",
                        ApplyLateFee = true, LateFeeRatePct = 0.05m, EscalateToLegal = false, IsActive = true
                    },
                    new DunningStage
                    {
                        OrgId = orgId, StageOrder = 4, StageCode = "T_PLUS_30",
                        StageName = "Thông báo thu hồi công nợ & Pháp chế (T+30)", OffsetDays = 30,
                        Channel = "Email + ZNS + Pháp chế",
                        SubjectTemplate = "[Khẩn - Quá hạn >30 ngày] Chuyển hồ sơ thu hồi HĐ {InvoiceNo}",
                        BodyTemplate = "Hóa đơn {InvoiceNo} của {PartnerName} đã quá hạn {DaysOverdue} ngày. Đề nghị thanh toán ngay {TotalPayable}đ trước khi chuyển pháp chế.",
                        ApplyLateFee = true, LateFeeRatePct = 0.08m, EscalateToLegal = true, IsActive = true
                    }
                ]
            };
            var pVip = new DunningPolicy
            {
                OrgId = orgId,
                PolicyCode = "DUN-ECOM-02",
                PolicyName = "Chính sách Đối soát Sàn TMĐT & Đại lý VIP",
                Description = "Gia hạn ân hạn 7 ngày cho đối tác sàn thương mại điện tử, áp dụng lãi chậm trả 0.03%/ngày.",
                IsDefault = false,
                IsActive = true,
                AutoRunEnabled = false,
                GracePeriodDays = 7,
                DailyLateFeeRatePct = 0.03m,
                MaxLateFeeRatePct = 5.0m,
                LateFeeFlatVnd = 0m,
                IncludeVietQr = true,
                BankBin = bin,
                BankAccountNo = accNo,
                BankAccountName = accName,
                Stages =
                [
                    new DunningStage { OrgId = orgId, StageOrder = 1, StageCode = "T_MINUS_3", StageName = "Đối chiếu số liệu trước hạn (T-3)", OffsetDays = -3, Channel = "Email Brevo", ApplyLateFee = false, IsActive = true },
                    new DunningStage { OrgId = orgId, StageOrder = 2, StageCode = "T_PLUS_3", StageName = "Nhắc đối soát ví sàn (T+3)", OffsetDays = 3, Channel = "Email Brevo + Zalo ZNS", ApplyLateFee = false, IsActive = true },
                    new DunningStage { OrgId = orgId, StageOrder = 3, StageCode = "T_PLUS_10", StageName = "Cảnh báo lệch đối soát + Phí (T+10)", OffsetDays = 10, Channel = "Email Brevo + Zalo ZNS", ApplyLateFee = true, LateFeeRatePct = 0.03m, IsActive = true },
                    new DunningStage { OrgId = orgId, StageOrder = 4, StageCode = "T_PLUS_30", StageName = "Tạm khóa chiết khấu & Thu hồi (T+30)", OffsetDays = 30, Channel = "Email + ZNS + Pháp chế", ApplyLateFee = true, LateFeeRatePct = 0.05m, EscalateToLegal = true, IsActive = true }
                ]
            };
            db.DunningPolicies.AddRange(pStd, pVip);
            await db.SaveChangesAsync();

            var invTd = await db.ArApInvoices.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.OrgId == orgId && i.InvoiceNo == "HD-TD-2026-099");
            var invSp = await db.ArApInvoices.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.OrgId == orgId && i.InvoiceNo == "HD-SP-2026-002");
            if (invTd != null || invSp != null)
            {
                var run = new DunningRun
                {
                    OrgId = orgId,
                    RunNo = $"DRUN-{t:yyMMdd}-0001",
                    DunningPolicyId = pStd.Id,
                    PolicyName = pStd.PolicyName,
                    IsDryRun = false,
                    TriggeredBy = "OverdueReminderWorker",
                    TotalEvaluated = (invTd != null ? 1 : 0) + (invSp != null ? 1 : 0),
                    EligibleCount = (invTd != null ? 1 : 0) + (invSp != null ? 1 : 0),
                    SkippedPausedCount = 0,
                    SentCount = (invTd != null ? 1 : 0) + (invSp != null ? 1 : 0),
                    TotalOverdueAmount = (invTd?.RemainingAmount ?? 0m) + (invSp?.RemainingAmount ?? 0m),
                    TotalLateFeeAmount = 0m,
                    Status = "Completed",
                    ExecutedAt = t.AddDays(-1)
                };
                db.DunningRuns.Add(run);
                await db.SaveChangesAsync();

                if (invTd != null)
                {
                    var feeTd = Services.LateFeeCalculator.Calculate(invTd.RemainingAmount, 75, 3, 0.08m, 10m).FinalLateFee;
                    run.TotalLateFeeAmount += feeTd;
                    db.DunningExecutionLogs.Add(new DunningExecutionLog
                    {
                        OrgId = orgId, DunningRunId = run.Id, RunNo = run.RunNo,
                        InvoiceId = invTd.Id, InvoiceNo = invTd.InvoiceNo,
                        PartnerId = invTd.PartnerId, PartnerCode = invTd.PartnerCode, PartnerName = invTd.PartnerName,
                        StageCode = "T_PLUS_30", StageName = "Thông báo thu hồi công nợ & Pháp chế (T+30)",
                        OffsetDays = 30, DaysOverdue = 75, Channel = "Email + ZNS + Pháp chế",
                        PrincipalAmount = invTd.RemainingAmount, LateFeeAmount = feeTd, TotalPayableAmount = invTd.RemainingAmount + feeTd,
                        VietQrUrl = Services.VietQrPayloadHelper.BuildVietQrImageUrl(bin, accNo, invTd.RemainingAmount + feeTd, $"TT {invTd.InvoiceNo}", accName),
                        ProviderRef = $"BREVO+ZNS-{t.AddDays(-1):yyMMdd}-{invTd.PartnerCode}",
                        Status = "Sent",
                        Message = $"Đã gửi thông báo cấp T+30 kèm VietQR và phí chậm trả {feeTd:N0}đ.",
                        ExecutedBy = "OverdueReminderWorker",
                        ExecutedAt = t.AddDays(-1)
                    });
                }
                if (invSp != null)
                {
                    var feeSp = Services.LateFeeCalculator.Calculate(invSp.RemainingAmount, 15, 3, 0.05m, 10m).FinalLateFee;
                    run.TotalLateFeeAmount += feeSp;
                    db.DunningExecutionLogs.Add(new DunningExecutionLog
                    {
                        OrgId = orgId, DunningRunId = run.Id, RunNo = run.RunNo,
                        InvoiceId = invSp.Id, InvoiceNo = invSp.InvoiceNo,
                        PartnerId = invSp.PartnerId, PartnerCode = invSp.PartnerCode, PartnerName = invSp.PartnerName,
                        StageCode = "T_PLUS_10", StageName = "Cảnh báo quá hạn + Phí chậm trả (T+10)",
                        OffsetDays = 10, DaysOverdue = 15, Channel = "Email Brevo + Zalo ZNS",
                        PrincipalAmount = invSp.RemainingAmount, LateFeeAmount = feeSp, TotalPayableAmount = invSp.RemainingAmount + feeSp,
                        VietQrUrl = Services.VietQrPayloadHelper.BuildVietQrImageUrl(bin, accNo, invSp.RemainingAmount + feeSp, $"TT {invSp.InvoiceNo}", accName),
                        ProviderRef = $"BREVO+ZNS-{t.AddDays(-1):yyMMdd}-{invSp.PartnerCode}",
                        Status = "Sent",
                        Message = $"Đã gửi cảnh báo T+10 kèm VietQR và phí chậm trả {feeSp:N0}đ.",
                        ExecutedBy = "OverdueReminderWorker",
                        ExecutedAt = t.AddDays(-1)
                    });
                }
                await db.SaveChangesAsync();
            }
        }

        if (!await db.SubscriptionPlans.IgnoreQueryFilters().AnyAsync(p => p.OrgId == orgId))
        {
            var plans = new List<SubscriptionPlan>
            {
                new()
                {
                    OrgId = orgId, PlanCode = "PLAN-ERP-STD", PlanName = "Gói ERP Kế toán & Hóa đơn Điện tử Chuẩn",
                    BillingCycle = "Monthly", UnitPrice = 12_000_000m, VatRate = 8m, RevenueAccountCode = "511",
                    Description = "Vận hành phần mềm kế toán TT133/TT200, kết nối HĐĐT Hilo/TT78 & sao kê ngân hàng tự động.", IsActive = true
                },
                new()
                {
                    OrgId = orgId, PlanCode = "PLAN-ERP-ENT", PlanName = "Gói Enterprise Đa Chi Nhánh & Hợp Nhất BCTC",
                    BillingCycle = "Monthly", UnitPrice = 35_000_000m, VatRate = 10m, RevenueAccountCode = "511",
                    Description = "Full phân hệ đa công ty, khóa sổ 9 bước, BI dòng tiền 13 tuần & AI Copilot.", IsActive = true
                },
                new()
                {
                    OrgId = orgId, PlanCode = "PLAN-CLOUD-QTR", PlanName = "Gói Hạ tầng Cloud & Sao lưu Dữ liệu Quý",
                    BillingCycle = "Quarterly", UnitPrice = 24_000_000m, VatRate = 10m, RevenueAccountCode = "511",
                    Description = "Cụm Postgres dự phòng đa vùng, sao lưu tự động hàng giờ theo quý.", IsActive = true
                },
                new()
                {
                    OrgId = orgId, PlanCode = "PLAN-TAX-YEAR", PlanName = "Gói Bảo trì & Quyết toán Thuế Trọn năm",
                    BillingCycle = "Yearly", UnitPrice = 96_000_000m, VatRate = 10m, RevenueAccountCode = "511",
                    Description = "Bảo trì 24/7, đối soát 01/GTGT tự động & hỗ trợ quyết toán thuế năm.", IsActive = true
                }
            };
            db.SubscriptionPlans.AddRange(plans);
            await db.SaveChangesAsync();
        }

        if (!await db.RecurringSchedules.IgnoreQueryFilters().AnyAsync(s => s.OrgId == orgId))
        {
            var partners = await db.Partners.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync();
            var plans = await db.SubscriptionPlans.IgnoreQueryFilters().Where(p => p.OrgId == orgId).ToListAsync();
            var ccs = await db.CostCenters.IgnoreQueryFilters().Where(c => c.OrgId == orgId).ToListAsync();

            var pTiktok = partners.FirstOrDefault(p => p.PartnerCode == "KH-TIKTOK") ?? partners.FirstOrDefault();
            var pShopee = partners.FirstOrDefault(p => p.PartnerCode == "KH-SHOPEE") ?? partners.FirstOrDefault();
            var pCreta = partners.FirstOrDefault(p => p.PartnerCode == "KH-AUTO-CRETA") ?? partners.FirstOrDefault();
            var pThanhDat = partners.FirstOrDefault(p => p.PartnerCode == "KH-LE-HN") ?? partners.FirstOrDefault();

            var plStd = plans.FirstOrDefault(p => p.PlanCode == "PLAN-ERP-STD");
            var plEnt = plans.FirstOrDefault(p => p.PlanCode == "PLAN-ERP-ENT");
            var plQtr = plans.FirstOrDefault(p => p.PlanCode == "PLAN-CLOUD-QTR");
            var plYear = plans.FirstOrDefault(p => p.PlanCode == "PLAN-TAX-YEAR");
            var ccHq = ccs.FirstOrDefault(c => c.Code == "HQ");
            var ccTts = ccs.FirstOrDefault(c => c.Code == "TTS");

            if (pTiktok != null)
            {
                var month1 = new DateTime(t.Year, t.Month, 1);
                var schedules = new List<RecurringSchedule>
                {
                    new()
                    {
                        OrgId = orgId, ScheduleCode = "REC-2026-0001",
                        ScheduleName = "Thuê bao ERP Đa chi nhánh — TikTok Shop VN",
                        PartnerId = pTiktok.Id, PartnerCode = pTiktok.PartnerCode, PartnerName = pTiktok.PartnerName,
                        SubscriptionPlanId = plEnt?.Id, PlanCode = plEnt?.PlanCode, PlanName = plEnt?.PlanName,
                        InvoiceKind = "AR", Frequency = "Monthly", IntervalCount = 1, DayOfMonth = 5,
                        Subtotal = 35_000_000m, VatRate = 10m, VatAmount = 3_500_000m, TotalAmount = 38_500_000m,
                        PaymentMethod = "BankTransfer", CostCenterId = ccTts?.Id, CostCenterCode = ccTts?.Code ?? "TTS",
                        AutoIssue = true, StartDate = month1.AddMonths(-3), NextRunDate = month1.AddMonths(1).AddDays(4),
                        LastRunDate = month1.AddDays(4), LastInvoiceNo = "HD-TT-2026-001", RunCount = 3,
                        Status = "Active", Notes = "Tự động xuất HĐĐT TT78 ngày 05 hàng tháng"
                    },
                    new()
                    {
                        OrgId = orgId, ScheduleCode = "REC-2026-0002",
                        ScheduleName = "Phí vận hành đối soát sàn — Shopee Mall VN",
                        PartnerId = (pShopee ?? pTiktok).Id, PartnerCode = (pShopee ?? pTiktok).PartnerCode, PartnerName = (pShopee ?? pTiktok).PartnerName,
                        SubscriptionPlanId = plStd?.Id, PlanCode = plStd?.PlanCode, PlanName = plStd?.PlanName,
                        InvoiceKind = "AR", Frequency = "Monthly", IntervalCount = 1, DayOfMonth = 10,
                        Subtotal = 12_000_000m, VatRate = 8m, VatAmount = 960_000m, TotalAmount = 12_960_000m,
                        PaymentMethod = "BankTransfer", CostCenterId = ccHq?.Id, CostCenterCode = ccHq?.Code ?? "HQ",
                        AutoIssue = true, StartDate = month1.AddMonths(-2), NextRunDate = t.AddDays(2),
                        LastRunDate = month1.AddMonths(-1).AddDays(9), LastInvoiceNo = "HD-SP-2026-002", RunCount = 2,
                        Status = "Active", Notes = "Hợp đồng dịch vụ tích hợp API đối soát COD"
                    },
                    new()
                    {
                        OrgId = orgId, ScheduleCode = "REC-2026-0003",
                        ScheduleName = "Hạ tầng Cloud & Backup Quý — Minh Phát Auto",
                        PartnerId = (pCreta ?? pTiktok).Id, PartnerCode = (pCreta ?? pTiktok).PartnerCode, PartnerName = (pCreta ?? pTiktok).PartnerName,
                        SubscriptionPlanId = plQtr?.Id, PlanCode = plQtr?.PlanCode, PlanName = plQtr?.PlanName,
                        InvoiceKind = "AR", Frequency = "Quarterly", IntervalCount = 1, DayOfMonth = 15,
                        Subtotal = 24_000_000m, VatRate = 10m, VatAmount = 2_400_000m, TotalAmount = 26_400_000m,
                        PaymentMethod = "BankTransfer", CostCenterId = ccHq?.Id, CostCenterCode = ccHq?.Code ?? "HQ",
                        AutoIssue = true, StartDate = month1.AddMonths(-3), NextRunDate = month1.AddMonths(1).AddDays(14),
                        LastRunDate = month1.AddMonths(-2).AddDays(14), RunCount = 1,
                        Status = "Active", Notes = "Thanh toán định kỳ theo quý (8tr/tháng quy đổi)"
                    },
                    new()
                    {
                        OrgId = orgId, ScheduleCode = "REC-2026-0004",
                        ScheduleName = "Bảo trì ERP & Quyết toán Thuế năm — Vận tải Thành Đạt",
                        PartnerId = (pThanhDat ?? pTiktok).Id, PartnerCode = (pThanhDat ?? pTiktok).PartnerCode, PartnerName = (pThanhDat ?? pTiktok).PartnerName,
                        SubscriptionPlanId = plYear?.Id, PlanCode = plYear?.PlanCode, PlanName = plYear?.PlanName,
                        InvoiceKind = "AR", Frequency = "Yearly", IntervalCount = 1, DayOfMonth = 1,
                        Subtotal = 96_000_000m, VatRate = 10m, VatAmount = 9_600_000m, TotalAmount = 105_600_000m,
                        PaymentMethod = "BankTransfer", CostCenterId = ccHq?.Id, CostCenterCode = ccHq?.Code ?? "HQ",
                        AutoIssue = false, StartDate = month1.AddMonths(-6), NextRunDate = month1.AddMonths(5),
                        RunCount = 1, Status = "Paused", PausedAt = t.AddDays(-5),
                        PauseReason = "Tạm dừng gia hạn chờ đối tác tất toán công nợ HD-TD-2026-099",
                        Notes = "Khôi phục tự động sau khi thu hồi công nợ quá hạn"
                    }
                };
                db.RecurringSchedules.AddRange(schedules);
                await db.SaveChangesAsync();

                var firstSch = schedules[0];
                var secondSch = schedules[1];
                db.RecurringRunHistories.AddRange(
                    new RecurringRunHistory
                    {
                        OrgId = orgId, RunNo = $"RRUN-{t:yyMMdd}-0001",
                        RecurringScheduleId = firstSch.Id, ScheduleCode = firstSch.ScheduleCode, PartnerName = firstSch.PartnerName,
                        InvoiceNo = "HD-TT-2026-001", BillingPeriodLabel = $"Tháng {t:MM/yyyy}", BillingDate = month1.AddDays(4),
                        Subtotal = firstSch.Subtotal, VatAmount = firstSch.VatAmount, TotalAmount = firstSch.TotalAmount,
                        RunMode = "Seeded", Status = "Success",
                        Message = $"Đã phát hành hóa đơn định kỳ kỳ tháng {t:MM/yyyy}.",
                        ExecutedBy = "AutoRenewalWorker", ExecutedAt = t.AddDays(-4)
                    },
                    new RecurringRunHistory
                    {
                        OrgId = orgId, RunNo = $"RRUN-{t:yyMMdd}-0002",
                        RecurringScheduleId = secondSch.Id, ScheduleCode = secondSch.ScheduleCode, PartnerName = secondSch.PartnerName,
                        InvoiceNo = "HD-SP-2026-002", BillingPeriodLabel = $"Tháng {t.AddMonths(-1):MM/yyyy}", BillingDate = month1.AddMonths(-1).AddDays(9),
                        Subtotal = secondSch.Subtotal, VatAmount = secondSch.VatAmount, TotalAmount = secondSch.TotalAmount,
                        RunMode = "Seeded", Status = "Success",
                        Message = $"Đã phát hành hóa đơn định kỳ kỳ tháng {t.AddMonths(-1):MM/yyyy}.",
                        ExecutedBy = "AutoRenewalWorker", ExecutedAt = t.AddMonths(-1).AddDays(9)
                    }
                );
                await db.SaveChangesAsync();
            }
        }
    }

    /// <summary>Seed hệ thống tài khoản chuẩn TT133 cho 1 tổ chức (dùng cả org mặc định lẫn org mới đăng ký).</summary>
    public static async Task SeedChartForOrgAsync(AppDbContext db, Guid orgId)
    {
        if (await db.Accounts.IgnoreQueryFilters().AnyAsync(a => a.OrgId == orgId)) return;
        Account AO(string code, string name, AccountType type, string? parent = null, bool reqP = false, bool reqC = false)
            => new()
            {
                Code = code, Name = name, Type = type, ParentCode = parent, OrgId = orgId,
                Nature = code is "131" or "331" or "333" ? "Both" : (type is AccountType.Asset or AccountType.Expense ? "Debit" : "Credit"),
                Level = code.Length <= 3 ? 1 : (code.Length == 4 ? 2 : 3),
                AllowDirectPosting = true, RequirePartner = reqP, RequireCostCenter = reqC, Regime = "TT133", IsActive = true
            };
        db.Accounts.AddRange(
            AO("111", "Tiền mặt", AccountType.Asset),
            AO("112", "Tiền gửi ngân hàng", AccountType.Asset),
            AO("131", "Phải thu của khách hàng", AccountType.Asset, reqP: true),
            AO("133", "Thuế GTGT được khấu trừ", AccountType.Asset),
            AO("152", "Nguyên liệu, vật liệu", AccountType.Asset),
            AO("156", "Hàng hóa", AccountType.Asset),
            AO("211", "Tài sản cố định hữu hình", AccountType.Asset),
            AO("331", "Phải trả cho người bán", AccountType.Liability, reqP: true),
            AO("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability),
            AO("3331", "Thuế GTGT phải nộp", AccountType.Liability, "333"),
            AO("334", "Phải trả người lao động", AccountType.Liability),
            AO("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity),
            AO("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity),
            AO("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue, reqC: true),
            AO("515", "Doanh thu hoạt động tài chính", AccountType.Revenue),
            AO("632", "Giá vốn hàng bán", AccountType.Expense, reqC: true),
            AO("635", "Chi phí tài chính", AccountType.Expense),
            AO("642", "Chi phí quản lý kinh doanh", AccountType.Expense, reqC: true),
            AO("911", "Xác định kết quả kinh doanh", AccountType.Equity)
        );
        await db.SaveChangesAsync();
    }

    private static async Task MigrateSqliteAutoAsync(AppDbContext db)
    {
        if (!db.Database.IsSqlite()) return;
        var conn = db.Database.GetDbConnection();
        var wasOpen = conn.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await conn.OpenAsync();
        try
        {
            var existingTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
                using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) existingTables.Add(r.GetString(0));
            }

            foreach (var et in db.Model.GetEntityTypes())
            {
                var tableName = et.GetTableName();
                if (string.IsNullOrWhiteSpace(tableName)) continue;

                var props = et.GetProperties().ToList();
                var pkCols = et.FindPrimaryKey()?.Properties.Select(p => p.GetColumnName()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                    ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (!existingTables.Contains(tableName))
                {
                    var colDefs = props.Select(p =>
                    {
                        var colName = p.GetColumnName();
                        var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                        var isIntPk = pkCols.Count == 1 && pkCols.Contains(colName) && (t == typeof(int) || t == typeof(long));
                        if (isIntPk) return $"\"{colName}\" INTEGER PRIMARY KEY AUTOINCREMENT";
                        var sqlType = (t == typeof(int) || t == typeof(long) || t == typeof(bool) || t == typeof(AccountType)) ? "INTEGER"
                            : (t == typeof(decimal) || t == typeof(double)) ? "TEXT" : "TEXT";
                        var pkClause = pkCols.Count == 1 && pkCols.Contains(colName) ? " PRIMARY KEY" : "";
                        var def = (t == typeof(int) || t == typeof(long) || t == typeof(bool) || t == typeof(AccountType)) ? "0" : (t == typeof(decimal) ? "'0'" : "''");
                        var nullClause = p.IsNullable ? "" : $" NOT NULL DEFAULT {def}";
                        return $"\"{colName}\" {sqlType}{pkClause}{nullClause}";
                    });
                    using var cCmd = conn.CreateCommand();
                    cCmd.CommandText = $"CREATE TABLE IF NOT EXISTS \"{tableName}\" ({string.Join(", ", colDefs)})";
                    await cCmd.ExecuteNonQueryAsync();
                    existingTables.Add(tableName);
                    continue;
                }

                var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var pCmd = conn.CreateCommand())
                {
                    pCmd.CommandText = $"PRAGMA table_info(\"{tableName}\")";
                    using var pr = await pCmd.ExecuteReaderAsync();
                    while (await pr.ReadAsync()) existingCols.Add(pr.GetString(1));
                }

                foreach (var p in props)
                {
                    var colName = p.GetColumnName();
                    if (existingCols.Contains(colName)) continue;
                    var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                    var sqlType = (t == typeof(int) || t == typeof(long) || t == typeof(bool) || t == typeof(AccountType)) ? "INTEGER" : "TEXT";
                    var def = (t == typeof(int) || t == typeof(long) || t == typeof(bool) || t == typeof(AccountType)) ? "0"
                        : (t == typeof(decimal) || t == typeof(double)) ? "'0'" : "''";
                    var nullPart = p.IsNullable ? "" : $" NOT NULL DEFAULT {def}";
                    using var aCmd = conn.CreateCommand();
                    aCmd.CommandText = $"ALTER TABLE \"{tableName}\" ADD COLUMN \"{colName}\" {sqlType}{nullPart}";
                    await aCmd.ExecuteNonQueryAsync();
                }
            }
        }
        finally
        {
            if (!wasOpen) conn.Close();
        }
    }

    /// <summary>DB Postgres cloud cũ: tạo bảng &amp; thêm cột mới một cách idempotent.</summary>
    private static async Task MigratePostgresAsync(AppDbContext db)
    {
        if (!db.Database.IsNpgsql()) return;
        var conn = db.Database.GetDbConnection();
        var wasOpen = conn.State == System.Data.ConnectionState.Open;
        if (!wasOpen) await conn.OpenAsync();
        try
        {
            using (var schemaCmd = conn.CreateCommand())
            {
                schemaCmd.CommandText = "CREATE SCHEMA IF NOT EXISTS miniaccounting";
                await schemaCmd.ExecuteNonQueryAsync();
            }
            var existingTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_schema = 'miniaccounting'";
                using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) existingTables.Add(r.GetString(0));
            }

            foreach (var et in db.Model.GetEntityTypes())
            {
                var tableName = et.GetTableName();
                if (string.IsNullOrWhiteSpace(tableName)) continue;
                var props = et.GetProperties().ToList();
                var pkCols = et.FindPrimaryKey()?.Properties.Select(p => p.GetColumnName()).ToHashSet(StringComparer.OrdinalIgnoreCase)
                    ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                if (!existingTables.Contains(tableName))
                {
                    var colDefs = props.Select(p =>
                    {
                        var colName = p.GetColumnName();
                        var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                        var isIntPk = pkCols.Count == 1 && pkCols.Contains(colName) && (t == typeof(int) || t == typeof(long));
                        if (isIntPk) return $"\"{colName}\" SERIAL PRIMARY KEY";
                        var sqlType = MapPgType(t);
                        var pkClause = pkCols.Count == 1 && pkCols.Contains(colName) ? " PRIMARY KEY" : "";
                        var nullClause = p.IsNullable ? "" : $" NOT NULL DEFAULT {DefaultPgValue(t)}";
                        return $"\"{colName}\" {sqlType}{pkClause}{nullClause}";
                    });
                    using var cCmd = conn.CreateCommand();
                    cCmd.CommandText = $"CREATE TABLE IF NOT EXISTS miniaccounting.\"{tableName}\" ({string.Join(", ", colDefs)})";
                    await cCmd.ExecuteNonQueryAsync();
                    existingTables.Add(tableName);
                    continue;
                }

                var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var cCmd = conn.CreateCommand())
                {
                    cCmd.CommandText = "SELECT column_name FROM information_schema.columns WHERE table_schema = 'miniaccounting' AND table_name = @t";
                    var tp = cCmd.CreateParameter(); tp.ParameterName = "@t"; tp.Value = tableName; cCmd.Parameters.Add(tp);
                    using var cr = await cCmd.ExecuteReaderAsync();
                    while (await cr.ReadAsync()) existingCols.Add(cr.GetString(0));
                }

                foreach (var p in props)
                {
                    var colName = p.GetColumnName();
                    if (existingCols.Contains(colName)) continue;
                    var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
                    var sqlType = MapPgType(t);
                    var nullPart = p.IsNullable ? "" : $" NOT NULL DEFAULT {DefaultPgValue(t)}";
                    using var aCmd = conn.CreateCommand();
                    aCmd.CommandText = $"ALTER TABLE miniaccounting.\"{tableName}\" ADD COLUMN IF NOT EXISTS \"{colName}\" {sqlType}{nullPart}";
                    await aCmd.ExecuteNonQueryAsync();
                }
            }
        }
        catch (Exception ex) { Serilog.Log.Warning("MigratePostgresAsync skipped step: {Msg}", ex.Message); }
        finally { if (!wasOpen) conn.Close(); }
    }

    private static string MapPgType(Type t)
    {
        if (t == typeof(Guid)) return "uuid";
        if (t == typeof(int) || t == typeof(AccountType)) return "integer";
        if (t == typeof(long)) return "bigint";
        if (t == typeof(bool)) return "boolean";
        if (t == typeof(decimal)) return "numeric(18,2)";
        if (t == typeof(DateTime)) return "timestamp";
        return "text";
    }

    private static string DefaultPgValue(Type t)
    {
        if (t == typeof(Guid)) return $"'{TenantContext.DefaultOrgId}'";
        if (t == typeof(bool)) return "false";
        if (t == typeof(int) || t == typeof(long) || t == typeof(decimal) || t == typeof(AccountType)) return "0";
        if (t == typeof(DateTime)) return "now()";
        return "''";
    }
}
