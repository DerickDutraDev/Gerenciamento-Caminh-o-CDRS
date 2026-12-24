namespace TruckYard.Dtos;

public record Plan(string Origin, string Destination, DateTimeOffset? ExpectedReturnAt = null);
public record Forecast(DateTimeOffset ExpectedReturnAt, string? DelayReason = null);
public record Cancellation(string Reason);
public record Mileage(int? OdometerKm, int? NextServiceKm);
public record WorkOrder(string Kind, string Description, int? OdometerKm);
public record Registration(string Name, DateOnly LicenseExpiresOn);
