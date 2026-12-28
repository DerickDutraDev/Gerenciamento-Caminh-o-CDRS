using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using TruckYard.Models;
using TruckYard.Security;

namespace TruckYard.Data;

internal static class AuditTrail
{
    public static List<Func<AuditEvent>> Capture(ChangeTracker tracker, ClaimsPrincipal actor)
    {
        var entries = tracker.Entries().ToList();
        var trucks = entries.Select(e => e.Entity).OfType<Truck>().ToDictionary(t => t.Id);
        var trackedTrips = entries.Select(e => e.Entity).OfType<Trip>().ToList();
        var trips = trackedTrips.ToLookup(t => t.TruckId);
        var now = DateTime.UtcNow;
        var actorId = actor.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var actorName = actor.Identity?.Name ?? "";
        var authenticated = actor.Identity?.IsAuthenticated == true;
        var pending = new List<Func<AuditEvent>>();

        foreach (var entry in entries.Where(e => e.State != EntityState.Unchanged))
        {
            var record = Describe(entry, trips, authenticated);
            if (record == null) continue;
            record.OccurredAt = now;
            record.ActorId = actorId;
            record.Actor = actorName;
            if (!authenticated && entry.Entity is YardUser user)
            {
                record.ActorId = user.Id;
                record.Actor = user.UserName!;
            }

            if (record.TruckId == null && record.TripId is int tripId)
                record.TruckId = trackedTrips.SingleOrDefault(t => t.Id == tripId)?.TruckId;

            if (record.TruckId is int id && trucks.TryGetValue(id, out var vehicle))
                record.Plate = vehicle.Plate;

            // O SQLite atribui os identificadores das inclusões durante o primeiro SaveChanges.
            pending.Add(() =>
            {
                if (entry.Entity is Truck t) record.TruckId = t.Id;
                if (entry.Entity is Trip route) record.TripId = route.Id;
                return record;
            });
        }
        return pending;
    }

    private static AuditEvent? Describe(EntityEntry entry, ILookup<int, Trip> trips, bool authenticated) =>
        entry.Entity switch
        {
            Truck truck => Vehicle(entry, truck),
            Driver driver => new AuditEvent
            {
                Action = entry.State == EntityState.Added ? "Motorista cadastrado" : "Motorista alterado",
                TruckId = driver.Truck?.Id, Account = driver.Name,
                Changes = Fields(entry, nameof(Driver.Name), nameof(Driver.LicenseExpiresOn))
            },
            MaintenanceRecord service => new AuditEvent
            {
                TruckId = service.TruckId,
                Action = service.FinishedAt == null ? "Manutenção iniciada" : "Manutenção concluída",
                Changes = Fields(entry, nameof(MaintenanceRecord.Kind), nameof(MaintenanceRecord.Description),
                    nameof(MaintenanceRecord.StartKm), nameof(MaintenanceRecord.EndKm), nameof(MaintenanceRecord.StartedAt),
                    nameof(MaintenanceRecord.FinishedAt), nameof(MaintenanceRecord.NextServiceKm))
            },
            Trip trip => Journey(entry, trip),
            TripExpense expense => Expense(entry, expense),
            Freight freight => new AuditEvent
            {
                TripId = freight.TripId, Action = "Frete registrado",
                Changes = Fields(entry, nameof(Freight.Customer), nameof(Freight.Amount), nameof(Freight.DueDate))
            },
            FreightPayment payment => new AuditEvent
            {
                TripId = payment.TripId, Action = "Recebimento registrado",
                Changes = Fields(entry, nameof(FreightPayment.Reference), nameof(FreightPayment.Amount),
                    nameof(FreightPayment.ReceivedAt))
            },
            Movement movement => new AuditEvent
            {
                TruckId = movement.TruckId, TripId = trips[movement.TruckId].FirstOrDefault()?.Id,
                Action = movement.Type == MovementType.Entry ? "Entrada registrada" : "Saída registrada",
                Changes = Fields(entry, nameof(Movement.Timestamp), nameof(Movement.Notes))
            },
            Cargo cargo => Load(entry, cargo),
            Nfe file => new AuditEvent
            {
                TruckId = file.TruckId, TripId = file.TripId, Action = "Documento anexado",
                Changes = Fields(entry, nameof(Nfe.FileName), nameof(Nfe.CargoId))
            },
            YardSettings => new AuditEvent
            {
                Action = "Unidade alterada", Changes = Fields(entry, nameof(YardSettings.Name))
            },
            YardUser user => Account(entry, user, authenticated),
            _ => null
        };

    private static AuditEvent? Account(EntityEntry entry, YardUser user, bool authenticated)
    {
        var access = Changes(entry, nameof(YardUser.Role), nameof(YardUser.Active));
        var action = entry.State switch
        {
            EntityState.Added => "Conta criada",
            _ when access.Count > 0 => "Acesso alterado",
            _ when !Equals(entry.OriginalValues[nameof(YardUser.PasswordHash)], user.PasswordHash) =>
                authenticated ? "Senha atualizada" : "Senha recuperada",
            _ => null
        };
        if (action == null) return null;
        return new AuditEvent { Account = user.UserName, Action = action, Changes = JsonSerializer.Serialize(access) };
    }

    private static AuditEvent? Vehicle(EntityEntry entry, Truck truck)
    {
        var record = new AuditEvent();
        var truckFields = Changes(entry, nameof(Truck.Plate), nameof(Truck.Model),
            nameof(Truck.DriverName), nameof(Truck.DriverId), nameof(Truck.Status), nameof(Truck.IsInYard),
            nameof(Truck.CapacityKg), nameof(Truck.OdometerKm), nameof(Truck.NextServiceKm));
        if (truckFields.Count == 0) return null;
        record.Action = entry.State switch
        {
            EntityState.Added => "Caminhão cadastrado",
            EntityState.Deleted => "Caminhão removido",
            _ => "Caminhão alterado"
        };
        record.Plate = truck.Plate;
        if (entry.State == EntityState.Modified && truckFields.ContainsKey(nameof(Truck.Plate)))
            record.PreviousPlate = (string?)entry.OriginalValues[nameof(Truck.Plate)];
        record.Changes = JsonSerializer.Serialize(truckFields);
        return record;
    }

    private static AuditEvent? Journey(EntityEntry entry, Trip trip)
    {
        var record = new AuditEvent();
        record.TruckId = trip.TruckId;
        record.Reason = trip.Reason;
        var fields = Changes(entry, nameof(Trip.Origin), nameof(Trip.Destination), nameof(Trip.DepartedAt),
            nameof(Trip.CompletedAt), nameof(Trip.CancelledAt), nameof(Trip.ExpectedReturnAt),
            nameof(Trip.EstimatedFromHistory), nameof(Trip.DriverAtDeparture), nameof(Trip.StartKm), nameof(Trip.EndKm));
        if (fields.Count == 0) return null;
        record.Action = entry.State == EntityState.Added ? "Viagem planejada"
            : fields.ContainsKey(nameof(Trip.CancelledAt)) ? "Viagem cancelada"
            : fields.ContainsKey(nameof(Trip.CompletedAt)) ? "Viagem concluída"
            : fields.ContainsKey(nameof(Trip.DepartedAt)) ? "Viagem iniciada"
            : fields.ContainsKey(nameof(Trip.EndKm)) ? "Quilometragem registrada"
            : "Previsão alterada";
        record.Changes = JsonSerializer.Serialize(fields);
        return record;
    }

    private static AuditEvent Expense(EntityEntry entry, TripExpense expense)
    {
        var record = new AuditEvent();
        record.TripId = expense.TripId;
        record.Action = expense.ReversedAt == null ? "Despesa registrada" : "Despesa estornada";
        record.Reason = expense.ReversalReason;
        var expenseFields = Changes(entry, nameof(TripExpense.Receipt), nameof(TripExpense.Category),
            nameof(TripExpense.Amount), nameof(TripExpense.Liters), nameof(TripExpense.ReversedAt));
        if (expense.ReversedAt.HasValue)
        {
            expenseFields["ExpenseId"] = new { after = expense.Id };
            expenseFields["Receipt"] = new { after = expense.Receipt };
            expenseFields["Amount"] = new { before = expense.Amount, after = 0m };
        }
        record.Changes = JsonSerializer.Serialize(expenseFields);
        return record;
    }

    private static AuditEvent? Load(EntityEntry entry, Cargo cargo)
    {
        var record = new AuditEvent();
        record.TruckId = cargo.TruckId;
        record.TripId = cargo.TripId;
        if (entry.State == EntityState.Modified && entry.Property(nameof(Cargo.ReleasedAt)).IsModified)
            return null;
        record.Action = entry.State == EntityState.Added ? "Carga adicionada" : "Entrega registrada";
        record.Reason = cargo.DeliveryReason;
        var cargoChanges = Changes(entry, nameof(Cargo.Description), nameof(Cargo.Lot), nameof(Cargo.WeightKg),
            nameof(Cargo.Destination), nameof(Cargo.DeliveredKg), nameof(Cargo.Outcome), nameof(Cargo.RecordedAt));
        if (entry.State != EntityState.Added)
            cargoChanges["CargoId"] = new { after = cargo.Id };
        record.Changes = JsonSerializer.Serialize(cargoChanges);
        return record;
    }

    private static string Fields(EntityEntry entry, params string[] names) =>
        JsonSerializer.Serialize(Changes(entry, names));

    private static Dictionary<string, object> Changes(EntityEntry entry, params string[] names)
    {
        var changes = new Dictionary<string, object>();
        foreach (var name in names)
        {
            var before = entry.State == EntityState.Added ? null : entry.OriginalValues[name];
            var after = entry.State == EntityState.Deleted ? null : entry.CurrentValues[name];
            if (!Equals(before, after)) changes[name] = new { before = Format(before), after = Format(after) };
        }
        return changes;
    }

    private static object? Format(object? value) => value is Enum ? value.ToString() : value;
}
