using Microsoft.EntityFrameworkCore;

namespace MediRoute.Services.Data;

public class MediRouteDbContext(DbContextOptions<MediRouteDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Allocation> Allocations => Set<Allocation>();
    public DbSet<Rider> Riders => Set<Rider>();
    public DbSet<Ambulance> Ambulances => Set<Ambulance>();
    public DbSet<Hospital> Hospitals => Set<Hospital>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<EdgeState> EdgeStates => Set<EdgeState>();
    public DbSet<ActiveRoute> ActiveRoutes => Set<ActiveRoute>();
    public DbSet<StatusHistory> StatusHistory => Set<StatusHistory>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ---- column sizes (nothing can overflow) ----
        b.Entity<User>().Property(u => u.Name).HasMaxLength(80);
        b.Entity<User>().Property(u => u.Phone).HasMaxLength(32);
        b.Entity<User>().Property(u => u.Role).HasMaxLength(20);
        b.Entity<User>().Property(u => u.PasswordHash).HasMaxLength(256);
        b.Entity<Medicine>().Property(m => m.Name).HasMaxLength(100);
        b.Entity<Medicine>().Property(m => m.Category).HasMaxLength(50);
        b.Entity<Medicine>().Property(m => m.Price).HasPrecision(18, 2);
        b.Entity<Batch>().Property(x => x.BatchNo).HasMaxLength(64);
        b.Entity<Order>().Property(o => o.FailureReason).HasMaxLength(100);
        b.Entity<Rider>().Property(r => r.Vehicle).HasMaxLength(30);
        b.Entity<Ambulance>().Property(a => a.Name).HasMaxLength(30);
        b.Entity<Hospital>().Property(h => h.Name).HasMaxLength(150);
        b.Entity<Hospital>().Property(h => h.Specialties).HasMaxLength(200);
        b.Entity<Incident>().Property(i => i.Type).HasMaxLength(30);
        b.Entity<ActiveRoute>().Property(r => r.VehicleType).HasMaxLength(20);
        b.Entity<ActiveRoute>().Property(r => r.WaypointList).HasMaxLength(4000);
        b.Entity<ActiveRoute>().HasIndex(r => new { r.VehicleType, r.VehicleId }).IsUnique();
        b.Entity<Order>().HasIndex(o => o.Status);
        b.Entity<Incident>().HasIndex(i => i.Status);
        b.Entity<StatusHistory>().HasIndex(h => new { h.EntityType, h.EntityId });
        b.Entity<StatusHistory>().Property(h => h.EntityType).HasMaxLength(20);
        b.Entity<StatusHistory>().Property(h => h.OldStatus).HasMaxLength(30);
        b.Entity<StatusHistory>().Property(h => h.NewStatus).HasMaxLength(30);
        b.Entity<AuditEntry>().Property(a => a.UserName).HasMaxLength(80);
        b.Entity<AuditEntry>().Property(a => a.Action).HasMaxLength(100);
        b.Entity<AuditEntry>().Property(a => a.Target).HasMaxLength(200);

        // ---- keys and uniqueness ----
        b.Entity<Hospital>().HasKey(h => h.PoiId);
        b.Entity<Hospital>().Property(h => h.PoiId).ValueGeneratedNever();
        b.Entity<EdgeState>().HasKey(e => e.EdgeId);
        b.Entity<EdgeState>().Property(e => e.EdgeId).ValueGeneratedNever();
        b.Entity<User>().HasIndex(u => u.Phone).IsUnique();
        b.Entity<Medicine>().HasIndex(m => m.Name).IsUnique();
        b.Entity<Batch>().HasIndex(x => new { x.MedicineId, x.BatchNo }).IsUnique();
        b.Entity<Batch>().HasIndex(x => x.BatchNo);
        b.Entity<Allocation>().HasIndex(a => a.BatchId);   // recall tracing (INV-05)

        // ---- rules the database itself enforces ----
        b.Entity<Medicine>().ToTable(t => t.HasCheckConstraint("CK_Medicine_Price", "Price >= 0"));
        b.Entity<Batch>().ToTable(t => t.HasCheckConstraint("CK_Batch_Quantity", "Quantity >= 0"));   // stock never negative
        b.Entity<OrderItem>().ToTable(t => t.HasCheckConstraint("CK_OrderItem_Quantity", "Quantity > 0"));
        b.Entity<Allocation>().ToTable(t => t.HasCheckConstraint("CK_Allocation_Quantity", "Quantity > 0"));
        b.Entity<Rider>().ToTable(t => t.HasCheckConstraint("CK_Rider_Capacity", "Capacity > 0"));
        b.Entity<Hospital>().ToTable(t => t.HasCheckConstraint("CK_Hospital_Beds", "BedsFree >= 0 AND BedsFree <= BedsTotal"));
        b.Entity<Incident>().ToTable(t => t.HasCheckConstraint("CK_Incident_Severity", "Severity >= 1 AND Severity <= 3"));

        // ---- relationships (no cascading deletes; history is never silently removed) ----
        b.Entity<Batch>().HasOne<Medicine>().WithMany().HasForeignKey(x => x.MedicineId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Rider>().HasOne<User>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Order>().HasOne<User>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Order>().HasOne<Rider>().WithMany().HasForeignKey(o => o.RiderId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<OrderItem>().HasOne<Order>().WithMany().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<OrderItem>().HasOne<Medicine>().WithMany().HasForeignKey(i => i.MedicineId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Allocation>().HasOne<Order>().WithMany().HasForeignKey(a => a.OrderId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Allocation>().HasOne<Batch>().WithMany().HasForeignKey(a => a.BatchId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Incident>().HasOne<Ambulance>().WithMany().HasForeignKey(i => i.AmbulanceId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<Incident>().HasOne<Hospital>().WithMany().HasForeignKey(i => i.HospitalId).OnDelete(DeleteBehavior.Restrict);
    }
}
