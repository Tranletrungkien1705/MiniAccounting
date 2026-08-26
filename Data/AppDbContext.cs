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

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("miniaccounting");
        b.Entity<Org>().HasIndex(x => x.ApiKey).IsUnique();
        b.Entity<Account>(e =>
        {
            e.HasIndex(x => new { x.OrgId, x.Code }).IsUnique();   // mã TK duy nhất TRONG 1 tổ chức
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Ignore(x => x.IsDebitNormal);   // tính toán
            e.HasQueryFilter(x => x.OrgId == _orgId);
        });
        b.Entity<JournalEntry>(e =>
        {
            e.Property(x => x.EntryNo).HasMaxLength(30);
            e.Ignore(x => x.TotalDebit);       // tính toán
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
