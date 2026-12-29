using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using TruckYard.Security;
using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public class AppDbContext : IdentityUserContext<YardUser>
{
    private readonly IHttpContextAccessor? http;

    public AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor? http = null) : base(options)
    {
        this.http = http;
    }

    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    public DbSet<YardSettings> Settings => Set<YardSettings>();
    public DbSet<YardInterval> Intervals => Set<YardInterval>();
    public DbSet<Freight> Freights => Set<Freight>();
    public DbSet<FreightPayment> FreightPayments => Set<FreightPayment>();
    public DbSet<TripExpense> TripExpenses => Set<TripExpense>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<MaintenanceRecord> Maintenance => Set<MaintenanceRecord>();
    public DbSet<Truck> Trucks => Set<Truck>();
    public DbSet<Cargo> Cargos => Set<Cargo>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<Nfe> Nfes => Set<Nfe>();

    public Task<Truck?> TruckForOperationAsync(int id) => Trucks
        .Include(t => t.Driver)
        .Include(t => t.Intervals.Where(i => i.EndedAt == null))
        .SingleOrDefaultAsync(t => t.Id == id);

    public IQueryable<Trip> OpenTrips => Trips.Where(t => t.CompletedAt == null && t.CancelledAt == null);
    public IQueryable<TripExpense> ActiveExpenses => TripExpenses.Where(e => e.ReversedAt == null);

    public IQueryable<Trip> OpenTripsFor(int truckId) => OpenTrips.Where(t => t.TruckId == truckId);

    public IQueryable<Cargo> CurrentLoads(int truckId, int? tripId) =>
        Cargos.Where(c => c.TruckId == truckId && c.ReleasedAt == null &&
            (c.TripId == null || c.TripId == tripId));

    public Task<List<decimal>> LoadWeights(int truckId, int? tripId) =>
        CurrentLoads(truckId, tripId).Select(c => c.WeightKg).ToListAsync();

    public Task<int?> OpenTripIdAsync(int truckId) =>
        OpenTripsFor(truckId).Select(trip => (int?)trip.Id).SingleOrDefaultAsync();

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            if (entry.Entity is Driver driver) driver.Version = Guid.NewGuid();
            if (entry.Entity is Truck truck) truck.Version = Guid.NewGuid();
            if (entry.Entity is Trip trip) trip.Version = Guid.NewGuid();
        }

        var actor = http?.HttpContext?.User;
        if (actor == null) return await base.SaveChangesAsync(cancellationToken);
        var events = AuditTrail.Capture(ChangeTracker, actor);
        if (events.Count == 0) return await base.SaveChangesAsync(cancellationToken);

        await using var transaction = Database.CurrentTransaction == null
            ? await Database.BeginTransactionAsync(cancellationToken) : null;
        var count = await base.SaveChangesAsync(cancellationToken);
        AuditEvents.AddRange(events.Select(create => create()));
        await base.SaveChangesAsync(cancellationToken);
        if (transaction != null) await transaction.CommitAsync(cancellationToken);
        return count;
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<Movement>().HasIndex(m => m.OperationId).IsUnique();
        builder.Entity<Trip>().HasIndex(t => t.OperationId).IsUnique();
        builder.Entity<Movement>().HasIndex(m => m.Timestamp);
        builder.Entity<Movement>().HasIndex(m => m.TripId)
            .IsUnique().HasFilter("Type = 1 AND TripId IS NOT NULL");
        builder.Entity<Movement>().HasOne<Trip>().WithMany().HasForeignKey(m => m.TripId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<YardInterval>().HasIndex(i => new { i.TruckId, i.Kind })
            .IsUnique().HasFilter("EndedAt IS NULL");
        builder.Entity<YardInterval>().HasIndex(i => i.EndedAt);
        builder.Entity<Truck>().HasOne(t => t.Driver).WithOne(d => d.Truck)
            .HasForeignKey<Truck>(t => t.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<MaintenanceRecord>().HasOne<Truck>().WithMany()
            .HasForeignKey(r => r.TruckId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<MaintenanceRecord>().HasIndex(r => r.TruckId).IsUnique()
            .HasFilter("FinishedAt IS NULL");
        builder.Entity<TripExpense>().HasIndex(e => e.OperationId).IsUnique();
        builder.Entity<TripExpense>().HasIndex(e => e.Receipt).IsUnique().HasFilter("ReversedAt IS NULL");
        builder.Entity<Freight>().HasKey(f => f.TripId);
        builder.Entity<Freight>().Property(f => f.TripId).ValueGeneratedNever();
        builder.Entity<Freight>().HasOne<Trip>().WithOne().HasForeignKey<Freight>(f => f.TripId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Freight>().HasIndex(f => f.DueDate);
        builder.Entity<FreightPayment>().HasOne<Freight>().WithMany().HasForeignKey(p => p.TripId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<FreightPayment>().HasIndex(p => p.OperationId).IsUnique();
        builder.Entity<FreightPayment>().HasIndex(p => p.Reference).IsUnique();
        builder.Entity<TripExpense>().HasOne<Trip>().WithMany().HasForeignKey(e => e.TripId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Trip>().HasIndex(t => t.DepartedAt);
        builder.Entity<Cargo>().HasIndex(c => c.OperationId).IsUnique();
        builder.Entity<Nfe>().HasIndex(n => n.OperationId).IsUnique();
        builder.Entity<Nfe>().HasIndex(n => n.AccessKey).IsUnique();
        builder.Entity<Nfe>().HasOne<Cargo>().WithMany().HasForeignKey(n => n.CargoId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Nfe>().HasIndex(n => n.ContentHash).IsUnique();
        builder.Entity<YardSettings>().HasData(new YardSettings());
        builder.Entity<Trip>().HasOne<Truck>().WithMany().HasForeignKey(t => t.TruckId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Trip>().HasIndex(t => t.TruckId).IsUnique()
            .HasFilter("CompletedAt IS NULL AND CancelledAt IS NULL");
        builder.Entity<AuditEvent>().HasIndex(e => e.OccurredAt);
        builder.Entity<AuditEvent>().HasIndex(e => e.TruckId);
        builder.Entity<AuditEvent>().HasIndex(e => e.TripId);
        builder.Entity<Truck>().Property<string>("PlateKey")
            .HasComputedColumnSql("upper(replace(replace(Plate, '-', ''), ' ', ''))", stored: false);
        builder.Entity<Truck>().HasIndex("PlateKey").IsUnique();
        builder.Entity<Truck>().HasIndex(t => new { t.LastUpdate, t.Id });
        builder.Entity<Truck>().HasIndex(t => new { t.IsInYard, t.LastUpdate, t.Id });
        builder.Entity<Truck>().HasIndex(t => new { t.Status, t.LastUpdate, t.Id });
    }
}
