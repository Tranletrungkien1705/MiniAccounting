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
