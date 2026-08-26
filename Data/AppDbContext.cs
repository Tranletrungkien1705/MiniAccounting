using Microsoft.EntityFrameworkCore;
using MiniAccounting.Models;

namespace MiniAccounting.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        if (Database.IsNpgsql()) b.HasDefaultSchema("miniaccounting");
        b.Entity<Account>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(200);
            e.Ignore(x => x.IsDebitNormal);   // tính toán
        });
        b.Entity<JournalEntry>(e =>
        {
            e.Property(x => x.EntryNo).HasMaxLength(30);
            e.Ignore(x => x.TotalDebit);       // tính toán
            e.Ignore(x => x.TotalCredit);
            e.Ignore(x => x.IsBalanced);
        });
        b.Entity<JournalLine>(e =>
        {
            e.Property(x => x.AccountCode).HasMaxLength(20);
            e.Property(x => x.Debit).HasPrecision(18, 2);
            e.Property(x => x.Credit).HasPrecision(18, 2);
            e.HasOne(x => x.JournalEntry).WithMany(x => x.Lines).HasForeignKey(x => x.JournalEntryId);
        });
    }
}
