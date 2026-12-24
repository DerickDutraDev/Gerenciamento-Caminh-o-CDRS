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

    public IQueryable<Trip> OpenTripsFor(int truckId) =>
        Trips.Where(trip => trip.TruckId == truckId && trip.CompletedAt == null && trip.CancelledAt == null);

    public Task<int?> OpenTripIdAsync(int truckId) =>
        OpenTripsFor(truckId).Select(trip => (int?)trip.Id).SingleOrDefaultAsync();

    public async Task RecordMovementAsync(Movement movement, Trip? trip)
    {
        Movements.Add(movement);
        if (movement.Type != MovementType.Exit || trip == null || trip.ExpectedReturnAt.HasValue) return;

        var previous = await Trips
            .Where(t => t.Origin == trip.Origin && t.Destination == trip.Destination &&
                t.CompletedAt > t.DepartedAt && Movements.Any(m => m.TruckId == t.TruckId &&
                    m.Type == MovementType.Exit && m.Timestamp == t.DepartedAt))
            .OrderByDescending(t => t.CompletedAt).Take(10)
            .Select(t => new { t.DepartedAt, t.CompletedAt })
            .ToListAsync();
        trip.EstimateReturn(previous.Select(t => t.CompletedAt!.Value - t.DepartedAt!.Value));
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<YardInterval>().HasIndex(i => new { i.TruckId, i.Kind })
            .IsUnique().HasFilter("EndedAt IS NULL");
        modelBuilder.Entity<YardInterval>().HasIndex(i => i.EndedAt);
        modelBuilder.Entity<Truck>().HasOne(t => t.Driver).WithOne(d => d.Truck)
            .HasForeignKey<Truck>(t => t.DriverId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MaintenanceRecord>().HasOne<Truck>().WithMany()
            .HasForeignKey(r => r.TruckId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<MaintenanceRecord>().HasIndex(r => r.TruckId).IsUnique()
            .HasFilter("FinishedAt IS NULL");
        modelBuilder.Entity<YardSettings>().HasData(new YardSettings());
        modelBuilder.Entity<Trip>().HasOne<Truck>().WithMany().HasForeignKey(t => t.TruckId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Trip>().HasIndex(t => t.TruckId).IsUnique()
            .HasFilter("CompletedAt IS NULL AND CancelledAt IS NULL");
        modelBuilder.Entity<AuditEvent>().HasIndex(e => e.OccurredAt);
        modelBuilder.Entity<AuditEvent>().HasIndex(e => e.TruckId);
        modelBuilder.Entity<AuditEvent>().HasIndex(e => e.TripId);
        modelBuilder.Entity<Truck>()
            .HasIndex(t => t.Plate)
            .IsUnique();
    }
}
