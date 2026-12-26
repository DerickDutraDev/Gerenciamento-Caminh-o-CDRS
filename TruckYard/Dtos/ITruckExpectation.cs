namespace TruckYard.Dtos;

public interface ITruckExpectation
{
    Guid? ExpectedVersion { get; }
    int? ExpectedDriverId { get; }
    string? ExpectedStatus { get; }
    int? ExpectedTripId { get; }
}
