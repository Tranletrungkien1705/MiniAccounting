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

/// <summary>Tài khoản trong hệ thống tài khoản (chart of accounts) — TT133 / TT200 / TT88.</summary>
public class Account : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";       // 111, 131, 511, 3331...
    public string Name { get; set; } = "";
    public string? EnglishName { get; set; }
    public AccountType Type { get; set; }
    public string Nature { get; set; } = "Debit"; // Debit | Credit | Both
    public string? ParentCode { get; set; }       // tài khoản cha (VD 3331 thuộc 333)
    public int Level { get; set; } = 1;
    public bool AllowDirectPosting { get; set; } = true;
    public bool RequirePartner { get; set; }
    public bool RequireCostCenter { get; set; }
    public string Regime { get; set; } = "TT133"; // TT133 | TT200 | TT88
    public bool IsActive { get; set; } = true;

    /// <summary>Bên làm tăng số dư: Nợ (Asset/Expense) hay Có (còn lại).</summary>
    public bool IsDebitNormal => Type is AccountType.Asset or AccountType.Expense;
}

/// <summary>Chứng từ ghi sổ — 1 bút toán kép (tổng Nợ = tổng Có) kèm vòng đời Draft -> Posted -> Reversed.</summary>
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

    public int? FiscalPeriodId { get; set; }
    public string EntryType { get; set; } = "Standard"; // Standard | Sale | Closing | Reversal | Adjustment | VatDeduction | Payment
    public string Status { get; set; } = "Posted";      // Draft | PendingApproval | Posted | Reversed
    public int? ReversalOfEntryId { get; set; }
    public int? ReversedByEntryId { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? PostedAt { get; set; }
    public string? RejectReason { get; set; }

    public List<JournalLine> Lines { get; set; } = [];

    public decimal TotalDebit => Lines.Sum(l => l.Debit);
    public decimal TotalCredit => Lines.Sum(l => l.Credit);
    public bool IsBalanced => TotalDebit == TotalCredit && TotalDebit > 0;
}

/// <summary>1 dòng định khoản Nợ/Có trên 1 tài khoản kèm đối tượng chi tiết (Partner/CostCenter).</summary>
public class JournalLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int JournalEntryId { get; set; }
    public string AccountCode { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public string? Note { get; set; }
    public int? PartnerId { get; set; }
    public int? CostCenterId { get; set; }
    public string? TaxCode { get; set; }
    public DateTime? DueDate { get; set; }

    public JournalEntry JournalEntry { get; set; } = null!;
}

/// <summary>Đối tượng công nợ (Khách hàng 131 / Nhà cung cấp 331 / KOC / Nhân viên).</summary>
public class Partner : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string? TaxCode { get; set; }
    public string PartnerGroup { get; set; } = "Customer"; // Customer | Supplier | Both | KOC | Employee
    public string ChannelTag { get; set; } = "Local";      // TikTok | Shopee | Showroom | Import | Local
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public decimal CreditLimit { get; set; }
    public int PaymentTermDays { get; set; } = 30;
    public string DefaultAccountCode { get; set; } = "131";
    public string? BankAccountNo { get; set; }
    public string? BankName { get; set; }
    public bool IsForeignContractor { get; set; }
    public string TaxRiskStatus { get; set; } = "Safe";    // Safe | Warning | Suspended
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Trung tâm chi phí & kênh bán hàng (Cost Center).</summary>
public class CostCenter : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "Channel"; // Channel | Branch | Department | Project
    public string? ParentCode { get; set; }
    public string? ManagerName { get; set; }
    public decimal MonthlyBudget { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Kỳ kế toán & kiểm soát khóa sổ (Open -> SoftLocked -> HardLocked).</summary>
public class FiscalPeriod : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int FiscalYear { get; set; } = DateTime.Today.Year;
    public string PeriodCode { get; set; } = "";  // 2026-12
    public string PeriodName { get; set; } = "";  // Tháng 12/2026
    public string PeriodType { get; set; } = "Month"; // Month | Quarter | Year
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Status { get; set; } = "Open"; // Open | SoftLocked | HardLocked
    public bool GlLocked { get; set; }
    public bool TaxLocked { get; set; }
    public string? ClosedBy { get; set; }
    public DateTime? ClosedAt { get; set; }
    public string? UnlockReason { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Hóa đơn phải thu (AR 131) hoặc hóa đơn mua vào phải trả (AP 331).</summary>
public class ArApInvoice : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public string InvoiceKind { get; set; } = "AR"; // AR | AP
    public int PartnerId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string? PartnerTaxCode { get; set; }
    public DateTime InvoiceDate { get; set; } = DateTime.Today;
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);
    public decimal Subtotal { get; set; }
    public decimal VatRate { get; set; } = 10m;
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public string PaymentMethod { get; set; } = "BankTransfer"; // BankTransfer | Cash | EWallet
    public bool VatEligible { get; set; } = true;               // Luật 48/2024: AP >= 5tr TM -> false
    public int? CostCenterId { get; set; }
    public string? CostCenterCode { get; set; }
    public string Status { get; set; } = "Draft";               // Draft | Issued | PartiallyPaid | Paid | Cancelled
    public int? JournalEntryId { get; set; }
    public string? CqtCode { get; set; }
    public string HiloSyncStatus { get; set; } = "NOT_SENT";    // NOT_SENT | SIGNED | CQT_ACCEPTED
    public DateTime? HiloSyncedAt { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public decimal RemainingAmount => Math.Max(0m, TotalAmount - PaidAmount);
}

/// <summary>Phiếu thu / chi / đối trừ công nợ gắn với hóa đơn AR/AP.</summary>
public class PaymentAllocation : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string AllocationNo { get; set; } = "";
    public DateTime PaymentDate { get; set; } = DateTime.Today;
    public int InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public int PartnerId { get; set; }
    public string PaymentKind { get; set; } = "Receipt"; // Receipt | Payment
    public decimal Amount { get; set; }
    public string PaymentMethod { get; set; } = "BankTransfer";
    public string? BankRef { get; set; }
    public int? JournalEntryId { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Nhật ký kiểm toán (Audit Trail) cho phê duyệt, đảo bút toán, khóa sổ.</summary>
public class AuditLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Action { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
