namespace TruckYard.Dtos;

public record Plan(string Origin, string Destination, DateTimeOffset? ExpectedReturnAt = null,
    Guid? OperationId = null, Guid? ExpectedVersion = null);
public record Forecast(DateTimeOffset ExpectedReturnAt, string? DelayReason = null, Guid? ExpectedVersion = null);
public record Cancellation(string Reason, Guid? ExpectedVersion = null);
public record Mileage(int? OdometerKm, int? NextServiceKm, Guid? ExpectedVersion = null);
public record WorkOrder(string Kind, string Description, int? OdometerKm, Guid? ExpectedVersion = null);
public record Registration(string Name, DateOnly LicenseExpiresOn, Guid? ExpectedVersion = null);
