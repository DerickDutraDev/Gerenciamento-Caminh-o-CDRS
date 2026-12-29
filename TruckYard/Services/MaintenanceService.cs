using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class MaintenanceService(AppDbContext db)
{
    public Task<Operation<Truck>> SetMileage(int truckId, Mileage data) => db.ExecuteAsync<Truck>(async () =>
    {
        var truck = await db.Trucks.FindAsync(truckId);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(data.ExpectedVersion, truck.Version) is Failure failure) return failure;
        if (data.OdometerKm == null) return Invalid("Informe o hodômetro.");
        if (truck.Status == TruckStatus.Maintenance)
            return Conflict("Atualize a quilometragem ao concluir a manutenção.");
        var error = FleetService.UpdateMileage(truck, data.OdometerKm.Value, data.NextServiceKm);
        if (error != null) return Invalid(error);
        return truck;
    });

    public Task<Operation<MaintenanceRecord>> Start(int truckId, WorkOrder data) => db.ExecuteAsync<MaintenanceRecord>(async () =>
    {
        if (data.Kind is not ("Preventiva" or "Corretiva") || data.Description.Trim().Length is < 1 or > 500)
            return Invalid("Informe o tipo e a descrição do serviço.");

        var truck = await db.TruckForOperationAsync(truckId);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(data.ExpectedVersion, truck.Version) is Failure failure) return failure;
        if (truck.Status == TruckStatus.Maintenance) return Conflict("Já há uma manutenção aberta.");
        if (truck.Status == TruckStatus.InTransit || await db.OpenTripsFor(truckId).AnyAsync(t => t.DepartedAt != null))
            return Conflict("Registre o retorno antes de iniciar uma manutenção.");
        if (data.OdometerKm is not int km || km < 0 || km < truck.OdometerKm)
            return Invalid("Informe a quilometragem atual, sem reduzir o hodômetro.");

        var record = FleetService.Start(truck, data.Kind, data.Description, km, DateTime.UtcNow);
        db.Maintenance.Add(record);
        return record;
    });

    public Task<Operation<MaintenanceRecord>> Finish(int truckId, int id, Mileage data) => db.ExecuteAsync<MaintenanceRecord>(async () =>
    {
        var truck = await db.TruckForOperationAsync(truckId);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(data.ExpectedVersion, truck.Version) is Failure failure) return failure;
        var record = await db.Maintenance.SingleOrDefaultAsync(r => r.Id == id && r.TruckId == truckId);
        if (record == null) return Missing("Manutenção não encontrada.");
        if (record.FinishedAt != null) return Conflict("Esta manutenção já foi concluída.");
        if (data.OdometerKm == null) return Invalid("Informe o hodômetro.");
        var error = FleetService.Finish(truck, record, data.OdometerKm.Value, data.NextServiceKm, DateTime.UtcNow);
        if (error != null) return Invalid(error);
        return record;
    });
}
