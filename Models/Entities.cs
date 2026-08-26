namespace MiniAccounting.Models;

/// <summary>Loại tài khoản kế toán (quyết định số dư Nợ/Có tăng bên nào).</summary>
public enum AccountType
{
    Asset = 1,      // Tài sản (dư Nợ)
    Liability = 2,  // Nợ phải trả (dư Có)
    Equity = 3,     // Vốn chủ sở hữu (dư Có)
    Revenue = 4,    // Doanh thu (dư Có)
    Expense = 5     // Chi phí (dư Nợ)
}

/// <summary>Tài khoản trong hệ thống tài khoản (chart of accounts) — theo TT133.</summary>
public class Account : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";       // 111, 131, 511, 3331...
    public string Name { get; set; } = "";
    public AccountType Type { get; set; }
    public string? ParentCode { get; set; }       // tài khoản cha (VD 3331 thuộc 333)
    public bool IsActive { get; set; } = true;

    /// <summary>Bên làm tăng số dư: Nợ (Asset/Expense) hay Có (còn lại).</summary>
    public bool IsDebitNormal => Type is AccountType.Asset or AccountType.Expense;
}

/// <summary>Chứng từ ghi sổ — 1 bút toán kép (tổng Nợ = tổng Có).</summary>
public class JournalEntry : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string EntryNo { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.Today;
    public string Description { get; set; } = "";
    public string? RefNo { get; set; }            // số HĐ / đơn liên quan
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public List<JournalLine> Lines { get; set; } = [];

    public decimal TotalDebit => Lines.Sum(l => l.Debit);
    public decimal TotalCredit => Lines.Sum(l => l.Credit);
    public bool IsBalanced => TotalDebit == TotalCredit && TotalDebit > 0;
}

/// <summary>1 dòng định khoản Nợ/Có trên 1 tài khoản.</summary>
public class JournalLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int JournalEntryId { get; set; }
    public string AccountCode { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Note { get; set; }

    public JournalEntry JournalEntry { get; set; } = null!;
}
