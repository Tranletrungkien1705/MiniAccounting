using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();
        await MigrateSqliteAutoAsync(db);
        await MigratePostgresAsync(db);

        if (!await db.Orgs.AnyAsync(o => o.Id == TenantContext.DefaultOrgId))
        {
            db.Orgs.Add(new Org
            {
                Id = TenantContext.DefaultOrgId,
                Name = "VinaCore Enterprise Accounting",
                ApiKey = TenantContext.DefaultApiKey,
                TaxCode = "0101234567",
                Address = "Tầng 6, Tòa nhà AC, Duy Tân, Cầu Giấy, Hà Nội",
                AccountingRegime = "TT133",
                NonCashVatThreshold = 5_000_000m
            });
            await db.SaveChangesAsync();
        }

        await SeedChartForOrgAsync(db, TenantContext.DefaultOrgId);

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
            ("112", "Tiền gửi ngân hàng", AccountType.Asset, null, false, false, "TT133"),
            ("131", "Phải thu của khách hàng", AccountType.Asset, null, true, false, "TT133"),
            ("133", "Thuế GTGT được khấu trừ", AccountType.Asset, null, false, false, "TT133"),
            ("1331", "Thuế GTGT được khấu trừ của hàng hóa, dịch vụ", AccountType.Asset, "133", false, false, "TT133"),
            ("152", "Nguyên liệu, vật liệu", AccountType.Asset, null, false, false, "TT133"),
            ("156", "Hàng hóa", AccountType.Asset, null, false, false, "TT133"),
            ("211", "Tài sản cố định hữu hình", AccountType.Asset, null, false, false, "TT133"),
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
            ("352", "Dự phòng phải trả (Bảo hành RO)", AccountType.Liability, null, false, false, "TT133"),
            ("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity, null, false, false, "TT133"),
            ("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity, null, false, false, "TT133"),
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
            await db.Database.ExecuteSqlRawAsync("CREATE SCHEMA IF NOT EXISTS miniaccounting");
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
