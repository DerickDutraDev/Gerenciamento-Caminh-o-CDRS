using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TruckYard.Services;

namespace TruckYard.Api;

public sealed class ApiProblems : IAlwaysRunResultFilter
{
    public static void Configure(IApplicationBuilder api)
    {
        api.UseExceptionHandler(handler => handler.Run(context => Write(context, 500)));
        api.UseStatusCodePages(page => Write(page.HttpContext, page.HttpContext.Response.StatusCode));
    }

    private static Task Write(HttpContext context, int status) =>
        Results.Problem(Create(context, status)).ExecuteAsync(context);

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not ObjectResult { StatusCode: >= 400 } result) return;

        var problem = Create(context.HttpContext, result.StatusCode.Value, result.Value);
        context.Result = new JsonResult(problem)
        {
            StatusCode = problem.Status,
            ContentType = "application/problem+json"
        };
    }

    public void OnResultExecuted(ResultExecutedContext context) { }

    private static ProblemDetails Create(HttpContext context, int status, object? value = null)
    {
        var (code, title) = status switch
        {
            400 => ("invalid_request", "Confira os dados informados e tente novamente."),
            401 => ("unauthorized", "Entre para continuar."),
            403 => ("forbidden", "Você não tem permissão para esta operação."),
            404 => ("not_found", "Recurso não encontrado."),
            405 => ("method_not_allowed", "Método não permitido."),
            409 => ("conflict", "A operação conflita com o estado atual."),
            413 => ("too_large", "O arquivo excede o tamanho permitido."),
            415 => ("unsupported_media_type", "Formato de envio não aceito."),
            429 => ("rate_limited", "Limite de solicitações atingido. Aguarde até um minuto e tente novamente."),
            >= 500 => ("internal_error", "Não foi possível concluir a operação. Tente novamente."),
            _ => ("request_error", "Não foi possível processar a solicitação.")
        };

        var failure = value as Failure;
        var problem = value as ValidationProblemDetails ?? new ProblemDetails();
        problem.Status = status;
        problem.Title = title;
        problem.Detail = failure?.Message ?? value as string ?? title;
        problem.Extensions["code"] = failure?.Code ?? code;
        problem.Extensions["traceId"] = context.TraceIdentifier;
        return problem;
    }
}
