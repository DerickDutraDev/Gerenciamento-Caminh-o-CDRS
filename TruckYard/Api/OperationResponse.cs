using Microsoft.AspNetCore.Mvc;
using TruckYard.Services;

namespace TruckYard.Api;

public static class OperationResponse
{
    public static async Task<IActionResult> Respond<T>(this Task<Operation<T>> operation, Func<T, IActionResult> success)
        where T : class
    {
        var result = await operation;
        return result.Failure?.Kind switch
        {
            FailureKind.Invalid => new BadRequestObjectResult(result.Failure),
            FailureKind.Conflict => new ConflictObjectResult(result.Failure),
            FailureKind.Missing => new NotFoundObjectResult(result.Failure),
            null => success(result.Value!),
            _ => throw new InvalidOperationException()
        };
    }
}
