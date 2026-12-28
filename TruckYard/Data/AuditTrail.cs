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
        var pending = new List<Func<AuditEvent>>();

        foreach (var entry in entries.Where(e => e.State != EntityState.Unchanged))
        {
            var record = new AuditEvent
            {
                ActorId = actor.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                Actor = actor.Identity?.Name ?? "",
                OccurredAt = now
            };
            switch (entry.Entity)
            {
                case Truck truck:
                    var truckFields = Changes(entry, nameof(Truck.Plate), nameof(Truck.Model),
                        nameof(Truck.DriverName), nameof(Truck.DriverId), nameof(Truck.Status), nameof(Truck.IsInYard),
                        nameof(Truck.CapacityKg), nameof(Truck.OdometerKm), nameof(Truck.NextServiceKm));
                    if (truckFields.Count == 0) continue;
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
                    break;

                case Driver driver:
                    record.Action = entry.State == EntityState.Added ? "Motorista cadastrado" : "Motorista alterado";
                    record.TruckId = driver.Truck?.Id;
                    record.Account = driver.Name;
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(Driver.Name), nameof(Driver.LicenseExpiresOn)));
                    break;

                case MaintenanceRecord service:
                    record.TruckId = service.TruckId;
                    record.Action = service.FinishedAt == null ? "Manutenção iniciada" : "Manutenção concluída";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(MaintenanceRecord.Kind),
                        nameof(MaintenanceRecord.Description), nameof(MaintenanceRecord.StartKm),
                        nameof(MaintenanceRecord.EndKm), nameof(MaintenanceRecord.StartedAt),
                        nameof(MaintenanceRecord.FinishedAt), nameof(MaintenanceRecord.NextServiceKm)));
                    break;

                case Trip trip:
                    record.TruckId = trip.TruckId;
                    record.Reason = trip.Reason;
                    var fields = Changes(entry, nameof(Trip.Origin), nameof(Trip.Destination), nameof(Trip.DepartedAt),
                        nameof(Trip.CompletedAt), nameof(Trip.CancelledAt), nameof(Trip.ExpectedReturnAt),
                        nameof(Trip.EstimatedFromHistory), nameof(Trip.DriverAtDeparture), nameof(Trip.StartKm), nameof(Trip.EndKm));
                    if (fields.Count == 0) continue;
                    record.Action = entry.State == EntityState.Added ? "Viagem planejada"
                        : fields.ContainsKey(nameof(Trip.CancelledAt)) ? "Viagem cancelada"
                        : fields.ContainsKey(nameof(Trip.CompletedAt)) ? "Viagem concluída"
                        : fields.ContainsKey(nameof(Trip.DepartedAt)) ? "Viagem iniciada"
                        : fields.ContainsKey(nameof(Trip.EndKm)) ? "Quilometragem registrada"
                        : "Previsão alterada";
                    record.Changes = JsonSerializer.Serialize(fields);
                    break;

                case TripExpense expense:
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
                    break;

                case Freight freight:
                    record.TripId = freight.TripId;
                    record.Action = "Frete registrado";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(Freight.Customer),
                        nameof(Freight.Amount), nameof(Freight.DueDate)));
                    break;

                case FreightPayment payment:
                    record.TripId = payment.TripId;
                    record.Action = "Recebimento registrado";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(FreightPayment.Reference),
                        nameof(FreightPayment.Amount), nameof(FreightPayment.ReceivedAt)));
                    break;

                case Movement movement:
                    record.TruckId = movement.TruckId;
                    record.TripId = trips[movement.TruckId].FirstOrDefault()?.Id;
                    record.Action = movement.Type == MovementType.Entry ? "Entrada registrada" : "Saída registrada";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(Movement.Timestamp), nameof(Movement.Notes)));
                    break;

                case Cargo cargo:
                    record.TruckId = cargo.TruckId;
                    record.TripId = cargo.TripId;
                    if (entry.State == EntityState.Modified && entry.Property(nameof(Cargo.ReleasedAt)).IsModified)
                        continue;
                    record.Action = entry.State == EntityState.Added ? "Carga adicionada" : "Entrega registrada";
                    record.Reason = cargo.DeliveryReason;
                    var cargoChanges = Changes(entry, nameof(Cargo.Description), nameof(Cargo.Lot), nameof(Cargo.WeightKg),
                        nameof(Cargo.Destination), nameof(Cargo.DeliveredKg), nameof(Cargo.Outcome), nameof(Cargo.RecordedAt));
                    if (entry.State != EntityState.Added)
                        cargoChanges["CargoId"] = new { after = cargo.Id };
                    record.Changes = JsonSerializer.Serialize(cargoChanges);
                    break;

                case Nfe file:
                    record.TruckId = file.TruckId;
                    record.TripId = file.TripId;
                    record.Action = "Documento anexado";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(Nfe.FileName), nameof(Nfe.CargoId)));
                    break;

                case YardSettings:
                    record.Action = "Unidade alterada";
                    record.Changes = JsonSerializer.Serialize(Changes(entry, nameof(YardSettings.Name)));
                    break;

                case YardUser user:
                    var access = Changes(entry, nameof(YardUser.Role), nameof(YardUser.Active));
                    record.Account = user.UserName;
                    if (entry.State == EntityState.Added)
                    {
                        record.Action = "Conta criada";
                        if (actor.Identity?.IsAuthenticated != true)
                        {
                            record.ActorId = user.Id;
                            record.Actor = user.UserName!;
                        }
                    }
                    else if (access.Count > 0) record.Action = "Acesso alterado";
                    else if (!Equals(entry.OriginalValues[nameof(YardUser.PasswordHash)], user.PasswordHash))
                    {
                        record.Action = "Senha atualizada";
                        if (actor.Identity?.IsAuthenticated != true)
                        {
                            record.ActorId = user.Id;
                            record.Actor = user.UserName!;
                            record.Action = "Senha recuperada";
                        }
                    }
                    else continue;
                    record.Changes = JsonSerializer.Serialize(access);
                    break;

                default:
                    continue;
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
