using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using TruckYard.Security;
using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public class AppDbContext : IdentityUserContext<YardUser>
{
    public AppDbContext (DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<YardSettings> Settings => Set<YardSettings>();
    public DbSet<YardInterval> Intervals => Set<YardInterval>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Truck> Trucks => Set<Truck>();
    public DbSet<Cargo> Cargos => Set<Cargo>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<Nfe> Nfes => Set<Nfe>();

    public Task<Truck?> TruckForOperationAsync(int id) => Trucks
        .Include(t => t.Intervals.Where(i => i.EndedAt == null))
        .SingleOrDefaultAsync(t => t.Id == id);

    public IQueryable<Trip> OpenTripsFor(int truckId) =>
        Trips.Where(trip => trip.TruckId == truckId && trip.CompletedAt == null);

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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<YardInterval>().HasIndex(i => new { i.TruckId, i.Kind })
            .IsUnique().HasFilter("EndedAt IS NULL");
        modelBuilder.Entity<YardInterval>().HasIndex(i => i.EndedAt);
        modelBuilder.Entity<YardSettings>().HasData(new YardSettings());
        modelBuilder.Entity<Trip>().HasOne<Truck>().WithMany().HasForeignKey(t => t.TruckId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Trip>().HasIndex(t => t.TruckId).IsUnique()
            .HasFilter("CompletedAt IS NULL");
        modelBuilder.Entity<Truck>()
            .HasIndex(t => t.Plate)
            .IsUnique();
    }
}
