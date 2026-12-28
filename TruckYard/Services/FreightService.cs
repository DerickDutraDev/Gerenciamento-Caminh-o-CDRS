using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed record FreightRequest(int TruckId, string Customer, decimal Amount, DateOnly DueDate);
public sealed record PaymentRequest(int TruckId, Guid OperationId, string Reference, decimal Amount);

public sealed class FreightService(AppDbContext db)
{
    private static Failure InvalidAmount() =>
        Invalid("Informe um valor de R$ 0,01 a R$ 1.000.000,00 com até duas casas decimais.");

    private async Task<Operation<Trip>> Departure(int tripId, int truckId)
    {
        var trip = await db.Trips.FindAsync(tripId);
        if (trip == null) return Missing("Viagem não encontrada.");
        if (trip.TruckId != truckId || trip.DepartedAt == null || trip.CancelledAt.HasValue)
            return Conflict("Confira o veículo e a viagem. O frete exige uma saída registrada.");
        await db.Trucks.FindAsync(truckId);
        return trip;
    }

    public Task<Operation<Freight>> Register(int tripId, FreightRequest request) =>
        db.ExecuteAsync<Freight>(async () =>
        {
            if (!FinancialInput.ValidAmount(request.Amount)) return InvalidAmount();
            var customer = FinancialInput.Normalize(request.Customer);
            if (customer.Length is < 1 or > 120) return Invalid("Informe o cliente em até 120 caracteres.");
            var state = await Departure(tripId, request.TruckId);
            if (state.Failure != null) return state.Failure;
            var departure = YardCalendar.Date(state.Value!.DepartedAt!.Value);
            if (request.DueDate < departure)
                return Invalid("O vencimento deve ser igual ou posterior à data da saída.");

            var previous = await db.Freights.FindAsync(tripId);
            if (previous != null)
            {
                if (previous.Amount == request.Amount && previous.Customer == customer && previous.DueDate == request.DueDate)
                    return previous;
                return Conflict("Já existe um frete para esta viagem. Confira os dados registrados.");
            }

            var freight = new Freight
            {
                TripId = tripId, Customer = customer, Amount = request.Amount,
                DueDate = request.DueDate, RecordedAt = DateTime.UtcNow
            };
            db.Freights.Add(freight);
            return freight;
        });

    public Task<Operation<FreightPayment>> Receive(int tripId, PaymentRequest request) =>
        db.ExecuteAsync<FreightPayment>(async () =>
        {
            if (!FinancialInput.ValidAmount(request.Amount)) return InvalidAmount();
            if (request.OperationId == Guid.Empty) return Invalid("Informe o identificador da operação.");
            var reference = FinancialInput.Normalize(request.Reference).ToUpperInvariant();
            if (reference.Length is < 1 or > 100)
                return Invalid("Informe uma referência de pagamento em até 100 caracteres.");
            var state = await Departure(tripId, request.TruckId);
            if (state.Failure != null) return state.Failure;

            var previous = await db.FreightPayments.SingleOrDefaultAsync(p => p.OperationId == request.OperationId);
            if (previous != null)
            {
                if (previous.TripId != tripId || previous.Amount != request.Amount || previous.Reference != reference)
                    return OperationRequest.Reused();
                return previous;
            }
            var freight = await db.Freights.FindAsync(tripId);
            if (freight == null) return Conflict("Registre o frete antes do recebimento.");
            if (await db.FreightPayments.AnyAsync(p => p.Reference == reference))
                return Conflict("Referência já utilizada em outro recebimento.");
            var paid = await db.FreightPayments.Where(p => p.TripId == tripId).SumAsync(p => p.Amount);
            if (request.Amount > freight.Amount - paid)
                return Conflict("Valor acima do saldo disponível. Atualize a viagem e confira os recebimentos.");

            var payment = new FreightPayment
            {
                TripId = tripId, OperationId = request.OperationId, Reference = reference,
                Amount = request.Amount, ReceivedAt = DateTime.UtcNow
            };
            db.FreightPayments.Add(payment);
            return payment;
        });
}
