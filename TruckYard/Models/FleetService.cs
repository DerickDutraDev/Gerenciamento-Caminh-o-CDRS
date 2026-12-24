namespace TruckYard.Models;

public static class FleetService
{
    public static string ServiceState(int? reading, int? next)
    {
        if (reading == null || next == null) return "Missing";
        if (reading >= next) return "Due";
        return next - reading <= 500 ? "Soon" : "Current";
    }

    public static string? UpdateMileage(Truck truck, int reading, int? next)
    {
        if (reading < 0 || reading < truck.OdometerKm)
            return "A quilometragem não pode diminuir.";
        if (next is <= 0) return "Informe uma quilometragem positiva para a revisão.";
        if (next.HasValue && next != truck.NextServiceKm && reading >= truck.NextServiceKm)
            return "Conclua a preventiva vencida para definir a próxima revisão.";
        truck.OdometerKm = reading;
        if (next.HasValue) truck.NextServiceKm = next;
        return null;
    }

    public static MaintenanceRecord Start(Truck truck, string kind, string description, int reading, DateTime now)
    {
        truck.OdometerKm = reading;
        truck.ChangeStatus(TruckStatus.Maintenance, null, now, null);
        return new MaintenanceRecord
        {
            TruckId = truck.Id, Kind = kind, Description = description.Trim(), StartedAt = now, StartKm = reading
        };
    }

    public static string? Finish(Truck truck, MaintenanceRecord record, int reading, int? next, DateTime now)
    {
        if (record.TruckId != truck.Id || record.FinishedAt != null || truck.Status != TruckStatus.Maintenance)
            return "A manutenção já não está aberta para este caminhão.";
        if (reading < 0 || reading < truck.OdometerKm) return "A quilometragem não pode diminuir.";
        if (record.Kind == "Preventiva")
        {
            if (!next.HasValue || next <= reading)
                return "A próxima preventiva deve ser posterior ao hodômetro atual.";
            truck.NextServiceKm = next;
        }
        truck.OdometerKm = reading;
        record.EndKm = reading;
        record.NextServiceKm = truck.NextServiceKm;
        record.FinishedAt = now;
        truck.ChangeStatus(truck.IsInYard ? TruckStatus.InYard : TruckStatus.Available, null, now, null);
        return null;
    }
}
