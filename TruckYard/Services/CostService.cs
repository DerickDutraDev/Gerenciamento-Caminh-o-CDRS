using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed record ExpenseRequest(int TruckId, Guid OperationId, string Category, string Receipt,
    decimal Amount, decimal? Liters);
public sealed record DistanceRequest(int TruckId, int? StartKm, int? EndKm);

public sealed class CostService(AppDbContext db)
{
    public Task<Operation<TripExpense>> Add(int tripId, ExpenseRequest request) =>
        db.ExecuteAsync<TripExpense>(async () =>
        {
            if (request.OperationId == Guid.Empty) return Invalid("Informe o identificador da operação.");
            var error = TripExpense.Validate(request.Category, request.Amount, request.Liters);
            if (error != null) return Invalid(error);
            var receipt = FinancialInput.Normalize(request.Receipt).ToUpperInvariant();
            if (receipt.Length is < 1 or > 100)
                return Invalid("Identifique o emissor e o comprovante em até 100 caracteres.");

            var trip = await db.Trips.FindAsync(tripId);
            if (trip == null) return Missing("Viagem não encontrada.");
            if (trip.TruckId != request.TruckId || trip.DepartedAt == null || trip.CancelledAt != null)
                return Conflict("Confira o veículo e a viagem. A despesa exige uma saída registrada.");

            var previous = await db.TripExpenses.SingleOrDefaultAsync(e => e.OperationId == request.OperationId);
            if (previous != null)
            {
                if (previous.TripId != tripId || previous.Amount != request.Amount || previous.Receipt != receipt ||
                    previous.Liters != request.Liters || previous.Category != request.Category)
                    return OperationRequest.Reused();
                if (previous.ReversedAt != null) return Conflict("Esta despesa foi estornada.");
                return previous;
            }
            if (await db.TripExpenses.AnyAsync(e => e.Receipt == receipt && e.ReversedAt == null))
                return Conflict("Comprovante já lançado. Confira o emissor e o número do documento.");

            await db.Trucks.FindAsync(trip.TruckId);
            var expense = new TripExpense
            {
                TripId = tripId, OperationId = request.OperationId, Category = request.Category,
                Receipt = receipt, Amount = request.Amount, Liters = request.Liters, RecordedAt = DateTime.UtcNow
            };
            db.TripExpenses.Add(expense);
            return expense;
        });

    public Task<Operation<TripExpense>> Reverse(int tripId, int expenseId, string reason) =>
        db.ExecuteAsync<TripExpense>(async () =>
        {
            reason = reason.Trim();
            if (reason.Length is < 1 or > 500) return Invalid("Informe o motivo do estorno em até 500 caracteres.");
            var expense = await db.TripExpenses.SingleOrDefaultAsync(e => e.Id == expenseId && e.TripId == tripId);
            if (expense == null) return Missing("Despesa não encontrada nesta viagem.");
            if (expense.ReversedAt.HasValue)
            {
                if (expense.ReversalReason == reason) return expense;
                return Conflict("A despesa já foi estornada com outro motivo.");
            }

            var trip = await db.Trips.SingleAsync(t => t.Id == tripId);
            await db.Trucks.FindAsync(trip.TruckId);
            expense.ReversedAt = DateTime.UtcNow;
            expense.ReversalReason = reason;
            return expense;
        });

    public Task<Operation<Trip>> RecordDistance(int tripId, DistanceRequest request) =>
        db.ExecuteAsync<Trip>(async () =>
        {
            if (request.StartKm is not int start || request.EndKm is not int end || start < 0 || end <= start)
                return Invalid("Informe a leitura inicial a partir de zero e a final maior que a inicial.");
            var trip = await db.Trips.FindAsync(tripId);
            if (trip == null) return Missing("Viagem não encontrada.");
            if (trip.TruckId != request.TruckId || trip.DepartedAt == null || trip.CompletedAt == null || trip.CancelledAt != null)
                return Conflict("Confira o veículo e registre o retorno antes de informar a distância.");
            if (trip.EndKm.HasValue)
            {
                if (trip.StartKm == start && trip.EndKm == end) return trip;
                return Conflict("Esta viagem já possui quilometragem registrada.");
            }

            var others = db.Trips.Where(t => t.TruckId == trip.TruckId && t.Id != tripId);
            if (start < trip.DepartureOdometerKm ||
                await others.AnyAsync(t => t.CompletedAt <= trip.DepartedAt && t.EndKm > start ||
                    t.DepartedAt >= trip.CompletedAt && t.StartKm < end) ||
                await db.Maintenance.AnyAsync(m => m.TruckId == trip.TruckId &&
                    (m.FinishedAt <= trip.DepartedAt && m.EndKm > start ||
                     m.StartedAt >= trip.CompletedAt && m.StartKm < end)))
                return Conflict("As leituras conflitam com o hodômetro ou com o histórico deste veículo.");

            var truck = await db.Trucks.SingleAsync(t => t.Id == trip.TruckId);
            trip.StartKm = start;
            trip.EndKm = end;
            if (truck.OdometerKm == null || truck.OdometerKm < end) truck.OdometerKm = end;
            return trip;
        });
}
