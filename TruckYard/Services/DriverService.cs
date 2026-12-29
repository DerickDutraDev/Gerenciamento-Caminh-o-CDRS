using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class DriverService(AppDbContext db)
{
    public Task<Operation<Driver>> Save(int? id, Registration data) => db.ExecuteAsync<Driver>(async () =>
    {
        var name = data.Name.Trim();
        if (name.Length is < 1 or > 100 || data.LicenseExpiresOn == default)
            return Invalid("Informe o nome e a validade da CNH.");

        var driver = id == null ? new Driver() : await db.Drivers.Include(d => d.Truck)
            .SingleOrDefaultAsync(d => d.Id == id);
        if (driver == null) return Missing("Motorista não encontrado.");
        if (id != null && OperationRequest.CheckVersion(data.ExpectedVersion, driver.Version) is Failure failure)
            return failure;
        if (driver.Truck?.Status == TruckStatus.InTransit && name != driver.Name)
            return Conflict("Aguarde o retorno para alterar o nome do motorista.");

        driver.Name = name;
        driver.LicenseExpiresOn = data.LicenseExpiresOn;
        if (driver.Truck != null) driver.Truck.DriverName = name;
        if (id == null) db.Drivers.Add(driver);
        return driver;
    });
}
