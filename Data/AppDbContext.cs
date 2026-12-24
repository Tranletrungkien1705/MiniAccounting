using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;
    private readonly ITenantContext _tenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options)
        => (_orgId, _tenant) = (tenant.OrgId, tenant);

    public DbSet<Org> Orgs => Set<Org>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<Partner> Partners => Set<Partner>();
    public DbSet<CostCenter> CostCenters => Set<CostCenter>();
    public DbSet<FiscalPeriod> FiscalPeriods => Set<FiscalPeriod>();
    public DbSet<ArApInvoice> ArApInvoices => Set<ArApInvoice>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<BankStatementLine> BankStatementLines => Set<BankStatementLine>();
    public DbSet<FixedAsset> FixedAssets => Set<FixedAsset>();
    public DbSet<DepreciationRun> DepreciationRuns => Set<DepreciationRun>();
    public DbSet<DepreciationRunLine> DepreciationRunLines => Set<DepreciationRunLine>();
    public DbSet<CurrencyRate> CurrencyRates => Set<CurrencyRate>();
    public DbSet<FxMonetaryBalance> FxMonetaryBalances => Set<FxMonetaryBalance>();
    public DbSet<TaxCodeConfig> TaxCodeConfigs => Set<TaxCodeConfig>();
    public DbSet<TaxDeclaration> TaxDeclarations => Set<TaxDeclaration>();
    public DbSet<OpeningBalance> OpeningBalances => Set<OpeningBalance>();
    public DbSet<AccountingItem> AccountingItems => Set<AccountingItem>();
    public DbSet<PostingTemplate> PostingTemplates => Set<PostingTemplate>();
    public DbSet<IntegrationInboxEvent> IntegrationInboxEvents => Set<IntegrationInboxEvent>();
    public DbSet<BankAutoClearingRule> BankAutoClearingRules => Set<BankAutoClearingRule>();
    public DbSet<ArDunningSchedule> ArDunningSchedules => Set<ArDunningSchedule>();
    public DbSet<DunningPolicy> DunningPolicies => Set<DunningPolicy>();
    public DbSet<DunningStage> DunningStages => Set<DunningStage>();
    public DbSet<DunningRun> DunningRuns => Set<DunningRun>();
    public DbSet<DunningExecutionLog> DunningExecutionLogs => Set<DunningExecutionLog>();
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<RecurringSchedule> RecurringSchedules => Set<RecurringSchedule>();
    public DbSet<RecurringRunHistory> RecurringRunHistories => Set<RecurringRunHistory>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("miniaccounting");

        b.Entity<Org>(e =>
        {
            e.HasIndex(x => x.ApiKey).IsUnique();
            e.Property(x => x.NonCashVatThreshold).HasPrecision(18, 2);
        });
        b.Entity<Account>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.EnglishName).HasMaxLength(200);
            e.Property(x => x.Nature).HasMaxLength(16);
            e.Property(x => x.Regime).HasMaxLength(16);
            e.Ignore(x => x.IsDebitNormal);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<JournalEntry>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.EntryNo });
            e.Property(x => x.EntryNo).HasMaxLength(32);
            e.Property(x => x.EntryType).HasMaxLength(24);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Ignore(x => x.TotalDebit);
            e.Ignore(x => x.TotalCredit);
            e.Ignore(x => x.IsBalanced);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<JournalLine>(e =>
        {
            e.Property(x => x.AccountCode).HasMaxLength(20);
            e.Property(x => x.Debit).HasPrecision(18, 2);
            e.Property(x => x.Credit).HasPrecision(18, 2);
            e.Property(x => x.ExchangeRate).HasPrecision(18, 4);
            e.HasOne(x => x.JournalEntry).WithMany(x => x.Lines).HasForeignKey(x => x.JournalEntryId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<Partner>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PartnerCode }).IsUnique();
            e.Property(x => x.PartnerCode).HasMaxLength(32);
            e.Property(x => x.PartnerName).HasMaxLength(200);
            e.Property(x => x.TaxCode).HasMaxLength(24);
            e.Property(x => x.CreditLimit).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CostCenter>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.Code).HasMaxLength(32);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.MonthlyBudget).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FiscalPeriod>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PeriodCode }).IsUnique();
            e.Property(x => x.PeriodCode).HasMaxLength(24);
            e.Property(x => x.PeriodName).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(24);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ArApInvoice>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.InvoiceNo }).IsUnique();
            e.Property(x => x.InvoiceNo).HasMaxLength(40);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(8, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.PaidAmount).HasPrecision(18, 2);
            e.Property(x => x.LateFeeAccrued).HasPrecision(18, 2);
            e.Property(x => x.DunningPauseReason).HasMaxLength(300);
            e.Property(x => x.DunningPausedBy).HasMaxLength(120);
            e.Ignore(x => x.RemainingAmount);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PaymentAllocation>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.AllocationNo });
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AuditLog>(e => e.HasQueryFilter(x => x.OrgId == _orgId));
        b.Entity<BankAccount>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();
            e.Property(x => x.OpeningBalance).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<BankStatementLine>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RefNo });
            e.Property(x => x.Inflow).HasPrecision(18, 2);
            e.Property(x => x.Outflow).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FixedAsset>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.AssetCode }).IsUnique();
            e.Property(x => x.OriginalCost).HasPrecision(18, 2);
            e.Property(x => x.ResidualValue).HasPrecision(18, 2);
            e.Property(x => x.MonthlyDepreciation).HasPrecision(18, 2);
            e.Property(x => x.AccumulatedDep).HasPrecision(18, 2);
            e.Property(x => x.NetBookValue).HasPrecision(18, 2);
            e.Property(x => x.DisposalProceeds).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DepreciationRun>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PeriodCode }).IsUnique();
            e.Property(x => x.TotalDepreciation).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DepreciationRunLine>(e =>
        {
            e.Property(x => x.DepAmount).HasPrecision(18, 2);
            e.Property(x => x.ClosingNbv).HasPrecision(18, 2);
            e.HasOne(x => x.DepreciationRun).WithMany(x => x.Lines).HasForeignKey(x => x.DepreciationRunId);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<CurrencyRate>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.CurrencyCode }).IsUnique();
            e.Property(x => x.BuyRate).HasPrecision(18, 4);
            e.Property(x => x.SellRate).HasPrecision(18, 4);
            e.Property(x => x.BookRate).HasPrecision(18, 4);
            e.Property(x => x.ClosingRate).HasPrecision(18, 4);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<FxMonetaryBalance>(e =>
        {
            e.Property(x => x.ForeignAmount).HasPrecision(18, 4);
            e.Property(x => x.BookRate).HasPrecision(18, 4);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<TaxCodeConfig>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.TaxCode }).IsUnique();
            e.Property(x => x.RatePercent).HasPrecision(8, 2);
            e.Property(x => x.FctCitPercent).HasPrecision(8, 2);
            e.Property(x => x.RequireNonCashOverAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<TaxDeclaration>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.DeclarationNo }).IsUnique();
            e.Property(x => x.CarryForwardPrev22).HasPrecision(18, 2);
            e.Property(x => x.InputTaxable23).HasPrecision(18, 2);
            e.Property(x => x.InputVat24).HasPrecision(18, 2);
            e.Property(x => x.EligibleInputVat25).HasPrecision(18, 2);
            e.Property(x => x.OutputTaxable34).HasPrecision(18, 2);
            e.Property(x => x.OutputVat35).HasPrecision(18, 2);
            e.Property(x => x.TaxPayable40).HasPrecision(18, 2);
            e.Property(x => x.CarryForwardNext43).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<OpeningBalance>(e =>
        {
            e.Property(x => x.DebitVnd).HasPrecision(18, 2);
            e.Property(x => x.CreditVnd).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AccountingItem>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Sku }).IsUnique();
            e.Property(x => x.StandardCost).HasPrecision(18, 2);
            e.Property(x => x.StockQty).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PostingTemplate>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.TemplateCode }).IsUnique();
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<IntegrationInboxEvent>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.EventId }).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<BankAutoClearingRule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RuleCode }).IsUnique();
            e.Property(x => x.RuleCode).HasMaxLength(40);
            e.Property(x => x.RuleName).HasMaxLength(200);
            e.Property(x => x.BankCode).HasMaxLength(20);
            e.Property(x => x.DebitAccountCode).HasMaxLength(20);
            e.Property(x => x.CreditAccountCode).HasMaxLength(20);
            e.Property(x => x.AmountToleranceVnd).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<ArDunningSchedule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ScheduleCode }).IsUnique();
            e.HasIndex(x => new { x.OrgId, x.InvoiceNo });
            e.Property(x => x.ScheduleCode).HasMaxLength(40);
            e.Property(x => x.InvoiceNo).HasMaxLength(40);
            e.Property(x => x.AgingBucket).HasMaxLength(32);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Property(x => x.RemainingAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DunningPolicy>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PolicyCode }).IsUnique();
            e.Property(x => x.PolicyCode).HasMaxLength(40);
            e.Property(x => x.PolicyName).HasMaxLength(200);
            e.Property(x => x.DailyLateFeeRatePct).HasPrecision(8, 4);
            e.Property(x => x.MaxLateFeeRatePct).HasPrecision(8, 2);
            e.Property(x => x.LateFeeFlatVnd).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DunningStage>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.DunningPolicyId, x.StageOrder });
            e.Property(x => x.StageCode).HasMaxLength(40);
            e.Property(x => x.StageName).HasMaxLength(160);
            e.Property(x => x.Channel).HasMaxLength(80);
            e.Property(x => x.LateFeeRatePct).HasPrecision(8, 4);
            e.HasOne(x => x.DunningPolicy).WithMany(p => p.Stages).HasForeignKey(x => x.DunningPolicyId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DunningRun>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RunNo }).IsUnique();
            e.Property(x => x.RunNo).HasMaxLength(40);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Property(x => x.TotalOverdueAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalLateFeeAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<DunningExecutionLog>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RunNo });
            e.HasIndex(x => new { x.OrgId, x.InvoiceId });
            e.Property(x => x.RunNo).HasMaxLength(40);
            e.Property(x => x.InvoiceNo).HasMaxLength(40);
            e.Property(x => x.StageCode).HasMaxLength(40);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Property(x => x.PrincipalAmount).HasPrecision(18, 2);
            e.Property(x => x.LateFeeAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalPayableAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<SubscriptionPlan>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.PlanCode }).IsUnique();
            e.Property(x => x.PlanCode).HasMaxLength(40);
            e.Property(x => x.PlanName).HasMaxLength(200);
            e.Property(x => x.BillingCycle).HasMaxLength(24);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(8, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<RecurringSchedule>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.ScheduleCode }).IsUnique();
            e.HasIndex(x => new { x.OrgId, x.Status, x.NextRunDate });
            e.Property(x => x.ScheduleCode).HasMaxLength(40);
            e.Property(x => x.ScheduleName).HasMaxLength(200);
            e.Property(x => x.Frequency).HasMaxLength(24);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.VatRate).HasPrecision(8, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<RecurringRunHistory>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.RunNo }).IsUnique();
            e.HasIndex(x => new { x.OrgId, x.RecurringScheduleId, x.BillingDate });
            e.Property(x => x.RunNo).HasMaxLength(40);
            e.Property(x => x.ScheduleCode).HasMaxLength(40);
            e.Property(x => x.Status).HasMaxLength(24);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.VatAmount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }

    private void StampOrg()
    {
        // Nhật ký luôn kèm tài khoản đăng nhập thật bên cạnh vai người dùng tự chọn trên màn hình.
        if (_tenant.UserName is { } who)
            foreach (var log in ChangeTracker.Entries<AuditLog>())
                if (log.State == EntityState.Added && !log.Entity.Actor.Contains(who))
                    log.Entity.Actor = string.IsNullOrWhiteSpace(log.Entity.Actor) ? who : $"{log.Entity.Actor} ({who})";
        foreach (var e in ChangeTracker.Entries<IOrgOwned>())
            if (e.State == EntityState.Added) e.Entity.OrgId = _orgId;   // không nhận mã tổ chức từ thân yêu cầu
            else if (e.State == EntityState.Modified && e.Property(x => x.OrgId).IsModified) e.Entity.OrgId = e.Property(x => x.OrgId).OriginalValue;
    }
}
