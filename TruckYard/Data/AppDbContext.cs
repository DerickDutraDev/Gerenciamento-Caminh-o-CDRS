using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public class AppDbContext : DbContext
{
    public AppDbContext (DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<Truck> Trucks => Set<Truck>();
    public DbSet<Cargo> Cargos => Set<Cargo>();
    public DbSet<Movement> Movements => Set<Movement>();
    public DbSet<Nfe> Nfes => Set<Nfe>();

    public IQueryable<Trip> OpenTripsFor(int truckId) =>
        Trips.Where(trip => trip.TruckId == truckId && trip.CompletedAt == null);

    public Task<int?> OpenTripIdAsync(int truckId) =>
        OpenTripsFor(truckId).Select(trip => (int?)trip.Id).SingleOrDefaultAsync();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Trip>().HasOne<Truck>().WithMany().HasForeignKey(t => t.TruckId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Trip>().HasIndex(t => t.TruckId).IsUnique()
            .HasFilter("CompletedAt IS NULL");
        modelBuilder.Entity<Truck>()
            .HasIndex(t => t.Plate)
            .IsUnique();
    }
}
