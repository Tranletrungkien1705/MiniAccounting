using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public class AppDbContext : DbContext
{
    private readonly Guid _orgId;

    public AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenant) : base(options)
        => _orgId = tenant.OrgId;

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
            e.Ignore(x => x.RemainingAmount);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<PaymentAllocation>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.AllocationNo });
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<AuditLog>(e =>
        {
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
    }

    public override int SaveChanges() { StampOrg(); return base.SaveChanges(); }
    public override Task<int> SaveChangesAsync(CancellationToken ct = default) { StampOrg(); return base.SaveChangesAsync(ct); }

    private void StampOrg()
    {
        foreach (var entry in ChangeTracker.Entries<IOrgOwned>())
            if (entry.State == EntityState.Added && entry.Entity.OrgId == Guid.Empty)
                entry.Entity.OrgId = _orgId;
    }
}
