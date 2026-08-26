using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public static class Seeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        await db.Database.EnsureCreatedAsync();

        if (!await db.Accounts.AnyAsync())
        {
            db.Accounts.AddRange(
                A("111", "Tiền mặt", AccountType.Asset),
                A("112", "Tiền gửi ngân hàng", AccountType.Asset),
                A("131", "Phải thu của khách hàng", AccountType.Asset),
                A("133", "Thuế GTGT được khấu trừ", AccountType.Asset),
                A("152", "Nguyên liệu, vật liệu", AccountType.Asset),
                A("156", "Hàng hóa", AccountType.Asset),
                A("211", "Tài sản cố định hữu hình", AccountType.Asset),
                A("331", "Phải trả cho người bán", AccountType.Liability),
                A("333", "Thuế và các khoản phải nộp Nhà nước", AccountType.Liability),
                A("3331", "Thuế GTGT phải nộp", AccountType.Liability, "333"),
                A("334", "Phải trả người lao động", AccountType.Liability),
                A("411", "Vốn đầu tư của chủ sở hữu", AccountType.Equity),
                A("421", "Lợi nhuận sau thuế chưa phân phối", AccountType.Equity),
                A("511", "Doanh thu bán hàng và cung cấp dịch vụ", AccountType.Revenue),
                A("515", "Doanh thu hoạt động tài chính", AccountType.Revenue),
                A("632", "Giá vốn hàng bán", AccountType.Expense),
                A("635", "Chi phí tài chính", AccountType.Expense),
                A("642", "Chi phí quản lý kinh doanh", AccountType.Expense),
                A("911", "Xác định kết quả kinh doanh", AccountType.Equity)
            );
            await db.SaveChangesAsync();
        }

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
}
