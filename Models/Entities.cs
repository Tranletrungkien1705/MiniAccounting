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
    public string EntryType { get; set; } = "Standard"; // Standard | Sale | Closing | Reversal | Adjustment | VatDeduction | Payment | Depreciation | FxRevaluation | Disposal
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

/// <summary>1 dòng định khoản Nợ/Có trên 1 tài khoản kèm đối tượng chi tiết (Partner/CostCenter/Currency).</summary>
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
    public int? BankAccountId { get; set; }
    public string? TaxCode { get; set; }
    public string CurrencyCode { get; set; } = "VND";
    public decimal ExchangeRate { get; set; } = 1m;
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
    public bool IsDunningPaused { get; set; }
    public DateTime? DunningPausedUntil { get; set; }
    public string? DunningPauseReason { get; set; }
    public string? DunningPausedBy { get; set; }
    public decimal LateFeeAccrued { get; set; }
    public int? RecurringScheduleId { get; set; }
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

/// <summary>Nhật ký kiểm toán (Audit Trail) cho phê duyệt, đảo bút toán, khóa sổ, khấu hao, tỷ giá.</summary>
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

/// <summary>Quỹ Tiền mặt (111) &amp; Tài khoản Ngân hàng / Ví (112) theo Sổ S07/S08.</summary>
public class BankAccount : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Code { get; set; } = "";           // TM-VND, VCB-VND, TCB-VND, VCB-USD
    public string AccountKind { get; set; } = "Bank"; // Cash | Bank | EWallet
    public string BankCode { get; set; } = "VCB";
    public string BankName { get; set; } = "";
    public string? BranchName { get; set; }
    public string AccountNumber { get; set; } = "";
    public string AccountHolder { get; set; } = "";
    public string CurrencyCode { get; set; } = "VND";
    public string GlAccountCode { get; set; } = "112";
    public decimal OpeningBalance { get; set; }
    public string? VietQrBin { get; set; }
    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Dòng sao kê ngân hàng (Bank Feed 112) phục vụ đối chiếu tự động S08.</summary>
public class BankStatementLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int BankAccountId { get; set; }
    public string BankAccountCode { get; set; } = "";
    public DateTime TxnDate { get; set; } = DateTime.Today;
    public string RefNo { get; set; } = "";
    public int? PartnerId { get; set; }
    public string? CounterpartyName { get; set; }
    public string Description { get; set; } = "";
    public decimal Inflow { get; set; }
    public decimal Outflow { get; set; }
    public string MatchStatus { get; set; } = "Unmatched"; // Unmatched | AutoMatched | ManualMatched | Suspense3388
    public int? MatchedEntryId { get; set; }
    public int? MatchedInvoiceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Tài sản cố định (211/213) &amp; Công cụ dụng cụ phân bổ (242) theo TT45/2013/TT-BTC.</summary>
public class FixedAsset : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string AssetCode { get; set; } = "";
    public string AssetName { get; set; } = "";
    public string AssetGroup { get; set; } = "Tangible_211"; // Tangible_211 | Intangible_213 | Prepaid_242
    public DateTime AcquireDate { get; set; } = DateTime.Today;
    public DateTime StartDepDate { get; set; } = DateTime.Today;
    public decimal OriginalCost { get; set; }
    public decimal ResidualValue { get; set; }
    public int UsefulLifeMonths { get; set; } = 36;
    public decimal MonthlyDepreciation { get; set; }
    public decimal AccumulatedDep { get; set; }
    public decimal NetBookValue { get; set; }
    public string AssetAccount { get; set; } = "211";
    public string DepAccount { get; set; } = "214";
    public string ExpenseAccount { get; set; } = "642";
    public int? CostCenterId { get; set; }
    public string? CostCenterCode { get; set; }
    public string Status { get; set; } = "InUse"; // InUse | Suspended | FullyDepreciated | Disposed
    public DateTime? DisposedAt { get; set; }
    public decimal DisposalProceeds { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Lịch sử chạy khấu hao TSCĐ &amp; phân bổ 242 hàng tháng (TT45 — Idempotent theo kỳ).</summary>
public class DepreciationRun : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PeriodCode { get; set; } = "";
    public int? FiscalPeriodId { get; set; }
    public DateTime RunDate { get; set; } = DateTime.Today;
    public int AssetCount { get; set; }
    public decimal TotalDepreciation { get; set; }
    public int? JournalEntryId { get; set; }
    public string? EntryNo { get; set; }
    public string RunBy { get; set; } = "chief_acc";
    public string Status { get; set; } = "Posted";
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public List<DepreciationRunLine> Lines { get; set; } = [];
}

public class DepreciationRunLine : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int DepreciationRunId { get; set; }
    public int FixedAssetId { get; set; }
    public string AssetCode { get; set; } = "";
    public string AssetName { get; set; } = "";
    public string CostCenterCode { get; set; } = "HQ";
    public string ExpenseAccount { get; set; } = "642";
    public string DepAccount { get; set; } = "214";
    public decimal DepAmount { get; set; }
    public decimal ClosingNbv { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public DepreciationRun DepreciationRun { get; set; } = null!;
}

/// <summary>Danh mục Tiền tệ &amp; Tỷ giá quy đổi cuối kỳ (VND, USD, CNY, EUR, JPY).</summary>
public class CurrencyRate : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string CurrencyCode { get; set; } = "USD";
    public string CurrencyName { get; set; } = "Đô la Mỹ";
    public int DecimalPlaces { get; set; } = 2;
    public DateTime EffectiveDate { get; set; } = DateTime.Today;
    public decimal BuyRate { get; set; }
    public decimal SellRate { get; set; }
    public decimal BookRate { get; set; }
    public decimal ClosingRate { get; set; }
    public string Source { get; set; } = "VCB";
    public bool IsBaseCurrency { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Số dư gốc ngoại tệ cần đánh giá lại cuối kỳ theo TK 413 (1122, 131, 331).</summary>
public class FxMonetaryBalance : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string AccountCode { get; set; } = "331";
    public string AccountName { get; set; } = "";
    public string? PartnerCode { get; set; }
    public string? PartnerName { get; set; }
    public string CurrencyCode { get; set; } = "USD";
    public bool IsAssetSide { get; set; } // true: 1122/131 (tăng tỷ giá -> lãi 413); false: 331 (tăng tỷ giá -> lỗ 413)
    public decimal ForeignAmount { get; set; }
    public decimal BookRate { get; set; }
    public string LastRevaluedPeriod { get; set; } = "";
    public int? LastRevalEntryId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Danh mục Thuế suất &amp; Chính sách Thuế (VAT 0/5/8/10%, FCT, TNCN, NK).</summary>
public class TaxCodeConfig : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string TaxCode { get; set; } = ""; // VAT10, VAT8, VAT5, VAT0, KCT, FCT55, TNCN10, NK5
    public string TaxName { get; set; } = "";
    public string TaxType { get; set; } = "VAT"; // VAT | CIT | PIT | FCT | Import
    public decimal RatePercent { get; set; }
    public decimal FctCitPercent { get; set; }
    public string InputAccountCode { get; set; } = "1331";
    public string OutputAccountCode { get; set; } = "33311";
    public decimal RequireNonCashOverAmount { get; set; } = 5_000_000m;
    public bool IsActive { get; set; } = true;
}

/// <summary>Tờ khai Thuế 01/GTGT, 01/NTNN, 05/KK-TNCN lưu kỳ kê khai và liên kết XML TT78.</summary>
public class TaxDeclaration : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string DeclarationNo { get; set; } = "";
    public string FormCode { get; set; } = "01/GTGT"; // 01/GTGT | 01/NTNN | 05/KK-TNCN
    public string PeriodCode { get; set; } = "";
    public DateTime FromDate { get; set; }
    public DateTime ToDate { get; set; }
    public decimal CarryForwardPrev22 { get; set; }
    public decimal InputTaxable23 { get; set; }
    public decimal InputVat24 { get; set; }
    public decimal EligibleInputVat25 { get; set; }
    public decimal OutputTaxable34 { get; set; }
    public decimal OutputVat35 { get; set; }
    public decimal TaxPayable40 { get; set; }
    public decimal CarryForwardNext43 { get; set; }
    public int Tt78AcceptedCount { get; set; }
    public string Status { get; set; } = "Draft"; // Draft | Submitted | Accepted
    public DateTime? SubmittedAt { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Số dư Đầu kỳ Tổng hợp &amp; Chi tiết theo Đối tác / Ngân hàng.</summary>
public class OpeningBalance : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int FiscalYear { get; set; } = DateTime.Today.Year;
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public int? PartnerId { get; set; }
    public string? PartnerName { get; set; }
    public string CurrencyCode { get; set; } = "VND";
    public decimal DebitVnd { get; set; }
    public decimal CreditVnd { get; set; }
    public bool IsLocked { get; set; }
}

/// <summary>Hàng hóa, Vật tư &amp; Dịch vụ (156/152/511/632).</summary>
public class AccountingItem : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string Sku { get; set; } = "";
    public string ItemName { get; set; } = "";
    public string ItemType { get; set; } = "Goods"; // Goods | Material | Service | Vehicle
    public string Unit { get; set; } = "Cái";
    public string CostingMethod { get; set; } = "WeightedAvg"; // WeightedAvg | FIFO
    public string InventoryAccount { get; set; } = "156";
    public string RevenueAccount { get; set; } = "511";
    public string CogsAccount { get; set; } = "632";
    public decimal StandardCost { get; set; }
    public decimal StockQty { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Mẫu Định khoản Tự động từ sự kiện liên ứng dụng.</summary>
public class PostingTemplate : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string TemplateCode { get; set; } = "";
    public string TemplateName { get; set; } = "";
    public string SourceApp { get; set; } = "MiniSales";
    public string DebitAccount { get; set; } = "131";
    public string CreditAccount { get; set; } = "511";
    public string? TaxAccount { get; set; }
    public string AutoPostMode { get; set; } = "AutoPost"; // Draft | AutoPost
    public bool IsActive { get; set; } = true;
}

/// <summary>Hàng chờ sự kiện Webhook liên ứng dụng (Idempotent Inbox).</summary>
public class IntegrationInboxEvent : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string EventId { get; set; } = "";
    public string SourceApp { get; set; } = "DropshipOpsVN";
    public string EventType { get; set; } = "ORDER_DELIVERED";
    public string RefNo { get; set; } = "";
    public string Description { get; set; } = "";
    public decimal Amount { get; set; }
    public string Status { get; set; } = "Processed"; // Pending | Processed | Failed
    public int? JournalEntryId { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.Now;
    public DateTime? ProcessedAt { get; set; }
}

/// <summary>Quy tắc trích xuất mã hóa đơn bằng Regex từ biến động số dư VietQR / Ngân hàng để tự động gạch nợ AR 131 (Nợ 112 / Có 131).</summary>
public class BankAutoClearingRule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string RuleCode { get; set; } = "";
    public string RuleName { get; set; } = "";
    public int? BankAccountId { get; set; }
    public string BankCode { get; set; } = "ALL"; // ALL | VCB | TCB | ...
    public string RegexPattern { get; set; } = @"(HD-[A-Z0-9]+-\d{4}-\d{2,5}|HD-\d{4}-\d{2,5})";
    public string MatchField { get; set; } = "Description"; // Description | RefNo | Both
    public string DebitAccountCode { get; set; } = "112";
    public string CreditAccountCode { get; set; } = "131";
    public decimal AmountToleranceVnd { get; set; } = 2000m;
    public int Priority { get; set; } = 1;
    public bool AutoPost { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public int MatchCount { get; set; }
    public DateTime? LastMatchedAt { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Lịch nhắc nợ tự động công nợ phải thu AR 131 theo nhóm tuổi nợ kèm mã VietQR động.</summary>
public class ArDunningSchedule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ScheduleCode { get; set; } = "";
    public int? InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public int? PartnerId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public DateTime DueDate { get; set; } = DateTime.Today;
    public int DaysOverdue { get; set; }
    public string AgingBucket { get; set; } = "1-30 ngày"; // Trong hạn | 1-30 ngày | 31-60 ngày | 61-90 ngày | >90 ngày
    public int StageLevel { get; set; } = 1;
    public string EscalationStage { get; set; } = "Nhắc lần 1 + VietQR";
    public string Channel { get; set; } = "Email Brevo + Zalo ZNS";
    public decimal RemainingAmount { get; set; }
    public string BankBin { get; set; } = "970436";
    public string BankAccountNo { get; set; } = "0011008899123";
    public string BankAccountName { get; set; } = "CTY CP VINACORE ENTERPRISE";
    public string VietQrUrl { get; set; } = "";
    public string VietQrPayload { get; set; } = "";
    public string Status { get; set; } = "Pending"; // Pending | Sent | Escalated | Paid
    public int SentCount { get; set; }
    public DateTime? LastSentAt { get; set; }
    public DateTime? NextRunDate { get; set; }
    public string? LastBatchRef { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Chính sách lịch nhắc nợ tự động (T-3, T+3, T+10, T+30) &amp; cấu hình tính lãi chậm trả.</summary>
public class DunningPolicy : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PolicyCode { get; set; } = "DUN-STD-01";
    public string PolicyName { get; set; } = "Chính sách nhắc nợ B2B Chuẩn (T-3 → T+30)";
    public string? Description { get; set; }
    public bool IsDefault { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public bool AutoRunEnabled { get; set; } = true;
    public int GracePeriodDays { get; set; } = 3;
    public decimal DailyLateFeeRatePct { get; set; } = 0.05m; // 0.05%/ngày (~1.5%/tháng)
    public decimal MaxLateFeeRatePct { get; set; } = 10.0m;   // Trần tối đa 10% giá trị còn nợ
    public decimal LateFeeFlatVnd { get; set; }
    public bool IncludeVietQr { get; set; } = true;
    public string BankBin { get; set; } = "970436";
    public string BankAccountNo { get; set; } = "0011008899123";
    public string BankAccountName { get; set; } = "CTY CP VINACORE ENTERPRISE";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public List<DunningStage> Stages { get; set; } = [];
}

/// <summary>Mốc giai đoạn trong lịch nhắc nợ (T-3 trước hạn, T+3, T+10, T+30 quá hạn).</summary>
public class DunningStage : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int DunningPolicyId { get; set; }
    public int StageOrder { get; set; } = 1;
    public string StageCode { get; set; } = "T_MINUS_3";
    public string StageName { get; set; } = "Nhắc nhẹ trước hạn (T-3)";
    public int OffsetDays { get; set; } = -3; // Âm = trước hạn; Dương = sau hạn
    public string Channel { get; set; } = "Email Brevo";
    public string SubjectTemplate { get; set; } = "";
    public string BodyTemplate { get; set; } = "";
    public bool ApplyLateFee { get; set; }
    public decimal LateFeeRatePct { get; set; } // 0 = dùng tỷ lệ mặc định của Policy
    public bool EscalateToLegal { get; set; }
    public bool IsActive { get; set; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public DunningPolicy DunningPolicy { get; set; } = null!;
}

/// <summary>Đợt chạy / xem trước nhắc nợ tự động (Dry-run hoặc Thực thi).</summary>
public class DunningRun : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string RunNo { get; set; } = "";
    public int DunningPolicyId { get; set; }
    public string PolicyName { get; set; } = "";
    public bool IsDryRun { get; set; }
    public string TriggeredBy { get; set; } = "chief_acc";
    public int TotalEvaluated { get; set; }
    public int EligibleCount { get; set; }
    public int SkippedPausedCount { get; set; }
    public int SentCount { get; set; }
    public decimal TotalOverdueAmount { get; set; }
    public decimal TotalLateFeeAmount { get; set; }
    public string Status { get; set; } = "Completed"; // Preview | Completed | Partial
    public DateTime ExecutedAt { get; set; } = DateTime.Now;
}

/// <summary>Nhật ký gửi nhắc nợ chi tiết từng hóa đơn trong mỗi DunningRun.</summary>
public class DunningExecutionLog : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public int DunningRunId { get; set; }
    public string RunNo { get; set; } = "";
    public int InvoiceId { get; set; }
    public string InvoiceNo { get; set; } = "";
    public int PartnerId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public int? StageId { get; set; }
    public string StageCode { get; set; } = "";
    public string StageName { get; set; } = "";
    public int OffsetDays { get; set; }
    public int DaysOverdue { get; set; }
    public string Channel { get; set; } = "Email Brevo + Zalo ZNS";
    public decimal PrincipalAmount { get; set; }
    public decimal LateFeeAmount { get; set; }
    public decimal TotalPayableAmount { get; set; }
    public string VietQrUrl { get; set; } = "";
    public string ProviderRef { get; set; } = "";
    public string Status { get; set; } = "Sent"; // Preview | Sent | SkippedPaused | SkippedDuplicate | Failed
    public string Message { get; set; } = "";
    public string ExecutedBy { get; set; } = "chief_acc";
    public DateTime ExecutedAt { get; set; } = DateTime.Now;
}

/// <summary>Gói dịch vụ / thuê bao định kỳ (SaaS, bảo trì ERP, hạ tầng Cloud).</summary>
public class SubscriptionPlan : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string PlanCode { get; set; } = "";
    public string PlanName { get; set; } = "";
    public string BillingCycle { get; set; } = "Monthly"; // Monthly | Quarterly | Yearly
    public decimal UnitPrice { get; set; }
    public decimal VatRate { get; set; } = 10m;
    public string CurrencyCode { get; set; } = "VND";
    public string RevenueAccountCode { get; set; } = "511";
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Lịch lập hóa đơn định kỳ &amp; gia hạn thuê bao tự động (Recurring Billing / Subscriptions).</summary>
public class RecurringSchedule : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string ScheduleCode { get; set; } = "";
    public string ScheduleName { get; set; } = "";
    public int PartnerId { get; set; }
    public string PartnerCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public int? SubscriptionPlanId { get; set; }
    public string? PlanCode { get; set; }
    public string? PlanName { get; set; }
    public string InvoiceKind { get; set; } = "AR"; // AR | AP
    public string Frequency { get; set; } = "Monthly"; // Monthly | Quarterly | Yearly
    public int IntervalCount { get; set; } = 1;
    public int DayOfMonth { get; set; } = 1;
    public decimal Subtotal { get; set; }
    public decimal VatRate { get; set; } = 10m;
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string PaymentMethod { get; set; } = "BankTransfer";
    public int? CostCenterId { get; set; }
    public string? CostCenterCode { get; set; }
    public bool AutoIssue { get; set; } = true;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime NextRunDate { get; set; } = DateTime.Today;
    public DateTime? EndDate { get; set; }
    public DateTime? LastRunDate { get; set; }
    public int? LastInvoiceId { get; set; }
    public string? LastInvoiceNo { get; set; }
    public int RunCount { get; set; }
    public string Status { get; set; } = "Active"; // Active | Paused | Completed | Cancelled
    public DateTime? PausedAt { get; set; }
    public string? PauseReason { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>Lịch sử sinh hóa đơn &amp; bút toán tự động từ lịch định kỳ.</summary>
public class RecurringRunHistory : IOrgOwned
{
    public int Id { get; set; }
    public Guid OrgId { get; set; }
    public string RunNo { get; set; } = "";
    public int RecurringScheduleId { get; set; }
    public string ScheduleCode { get; set; } = "";
    public string PartnerName { get; set; } = "";
    public int? InvoiceId { get; set; }
    public string? InvoiceNo { get; set; }
    public int? JournalEntryId { get; set; }
    public string? EntryNo { get; set; }
    public string BillingPeriodLabel { get; set; } = "";
    public DateTime BillingDate { get; set; } = DateTime.Today;
    public decimal Subtotal { get; set; }
    public decimal VatAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string RunMode { get; set; } = "Manual"; // Manual | AutoRenewalWorker | Seeded
    public string Status { get; set; } = "Success"; // Success | Skipped | Failed
    public string Message { get; set; } = "";
    public string ExecutedBy { get; set; } = "system";
    public DateTime ExecutedAt { get; set; } = DateTime.Now;
}
