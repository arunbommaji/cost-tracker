using CostTracker.Domain;
using Microsoft.EntityFrameworkCore;

namespace CostTracker.Api.Data;

public class CostTrackerDb : DbContext
{
    public const string ReportIndexName = "IX_TimeEntries_Project_CostCode";

    public CostTrackerDb(DbContextOptions<CostTrackerDb> options) : base(options) { }

    public DbSet<Project> Projects => Set<Project>();
    public DbSet<CostCode> CostCodes => Set<CostCode>();
    public DbSet<Worker> Workers => Set<Worker>();
    public DbSet<PayPeriod> PayPeriods => Set<PayPeriod>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Project>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(200).IsRequired();
            e.Property(p => p.Budget).HasPrecision(18, 2);
        });

        b.Entity<CostCode>(e =>
        {
            e.Property(c => c.Code).HasMaxLength(50).IsRequired();
            e.Property(c => c.Description).HasMaxLength(200);
            e.Property(c => c.Budget).HasPrecision(18, 2);
            e.HasIndex(c => new { c.ProjectId, c.Code }).IsUnique();
            e.HasOne(c => c.Project).WithMany(p => p.CostCodes).HasForeignKey(c => c.ProjectId);
        });

        b.Entity<Worker>(e =>
        {
            e.Property(w => w.Name).HasMaxLength(200).IsRequired();
            e.Property(w => w.HourlyRate).HasPrecision(18, 2);
        });

        b.Entity<TimeEntry>(e =>
        {
            e.Property(t => t.Hours).HasPrecision(5, 2);
            e.Property(t => t.RowVersion).IsRowVersion();
            e.HasIndex(t => new { t.WorkerId, t.Date }).HasDatabaseName("IX_TimeEntries_Worker_Date");
            // Covering index for the budget-vs-actual report (see README benchmark).
            e.HasIndex(t => new { t.ProjectId, t.CostCodeId })
                .IncludeProperties(t => new { t.WorkerId, t.Hours })
                .HasDatabaseName(ReportIndexName);
            e.HasOne(t => t.Worker).WithMany().HasForeignKey(t => t.WorkerId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Project>().WithMany().HasForeignKey(t => t.ProjectId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<CostCode>().WithMany().HasForeignKey(t => t.CostCodeId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<Expense>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => new { x.ProjectId, x.CostCodeId }).IncludeProperties(x => x.Amount);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<CostCode>().WithMany().HasForeignKey(x => x.CostCodeId).OnDelete(DeleteBehavior.NoAction);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(a => a.Entity).HasMaxLength(50).IsRequired();
            e.Property(a => a.EntityId).HasMaxLength(50).IsRequired();
            e.Property(a => a.Action).HasMaxLength(50).IsRequired();
            e.Property(a => a.Details).HasMaxLength(2000);
            e.HasIndex(a => new { a.Entity, a.EntityId });
        });
    }

    /// <summary>Adds an audit row to the current unit of work (saved with the caller's SaveChanges).</summary>
    public void Audit(string entity, object id, string action, string details = "") =>
        AuditLogs.Add(new AuditLog { Entity = entity, EntityId = id.ToString() ?? "", Action = action, Details = details });
}
